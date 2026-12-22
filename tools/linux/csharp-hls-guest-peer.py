"""Linux guest peer guard for a protected parent-owned producer transaction.

The caller must hold a protected launch plan, launch the producer itself, and
accept the producer's connection on a dedicated, access-controlled Unix socket.
A pre-created socketpair or the outer WSL process is not a producer observation.
This module is deliberately not a deployment issuer or a wire transport.
"""
import hashlib
import hmac
import json
import os
import pathlib
import select
import secrets
from contextlib import contextmanager
import socket
import struct
import stat
import ssl
import subprocess
import uuid
import time
import math
from threading import Lock


class GuestPeerLease:
    def __init__(self, process: subprocess.Popen, *, executable_sha256: str,
                 uid: int, gid: int, cgroup: str):
        if (len(executable_sha256) != 64 or
                any(c not in "0123456789abcdef" for c in executable_sha256) or
                not cgroup.startswith("/") or uid < 0 or gid < 0):
            raise ValueError("Invalid independent guest launch pins")
        self._process = process
        self._uid, self._gid, self._cgroup = uid, gid, cgroup
        self._sha = executable_sha256
        self._peer = None
        self._pidfd = os.pidfd_open(process.pid)
        try:
            self._start = self._start_time()
            self._check_process()
        except BaseException:
            self.close()
            raise

    def _start_time(self):
        stat = pathlib.Path(f"/proc/{self._process.pid}/stat").read_text()
        # comm can contain spaces and parentheses; field 22 follows the last ')'.
        return stat.rsplit(")", 1)[1].split()[19]

    def _check_process(self):
        if self._pidfd is None or self._process.poll() is not None:
            raise PermissionError("Original producer is unavailable")
        poll = select.poll()
        poll.register(self._pidfd, select.POLLIN)
        if poll.poll(0) or self._start_time() != self._start:
            raise PermissionError("Original producer lifetime changed")
        proc = pathlib.Path(f"/proc/{self._process.pid}")
        groups = (proc / "cgroup").read_text().splitlines()
        if groups != ["0::" + self._cgroup]:
            raise PermissionError("Producer containment differs from the launch plan")
        # SO_PEERCRED describes the connection. Recheck the process's real,
        # effective, saved and filesystem IDs at each lease boundary.
        status = (proc / "status").read_text().splitlines()
        for field, pinned in (("Uid:", self._uid), ("Gid:", self._gid)):
            rows = [line.split()[1:] for line in status if line.startswith(field)]
            if rows != [[str(pinned)] * 4]:
                raise PermissionError("Producer credentials differ from the launch plan")
        with (proc / "exe").open("rb") as image:
            if hashlib.file_digest(image, "sha256").hexdigest() != self._sha:
                raise PermissionError("Producer executable differs from the launch pin")
        if poll.poll(0) or self._start_time() != self._start:
            raise PermissionError("Producer exited during observation")

    def bind_accepted_peer(self, connection: socket.socket):
        """Bind once, on the supervisor-owned accepted producer connection."""
        if self._peer is not None or connection.family != socket.AF_UNIX:
            raise PermissionError("Expected one dedicated Unix producer connection")
        self._check_process()
        credentials = connection.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED,
                                             struct.calcsize("3i"))
        if struct.unpack("3i", credentials) != (self._process.pid, self._uid, self._gid):
            raise PermissionError("IPC peer differs from the original guest producer")
        self._peer = connection
        self.check_live()

    def check_live(self):
        """Recheck before pre-move, recovery, and delivery; never grants G3 itself."""
        if self._peer is None or self._peer.fileno() < 0:
            raise PermissionError("Producer endpoint is unavailable")
        poll = select.poll()
        poll.register(self._peer, select.POLLHUP | select.POLLRDHUP | select.POLLERR)
        if poll.poll(0):
            raise PermissionError("Producer endpoint has disconnected")
        self._check_process()
        if poll.poll(0):
            raise PermissionError("Producer endpoint disconnected during observation")
        credentials = self._peer.getsockopt(socket.SOL_SOCKET, socket.SO_PEERCRED,
                                            struct.calcsize("3i"))
        if struct.unpack("3i", credentials) != (self._process.pid, self._uid, self._gid):
            raise PermissionError("Producer peer identity changed")

    def close(self):
        if self._peer is not None:
            self._peer.close()
            self._peer = None
        if self._pidfd is not None:
            os.close(self._pidfd)
            self._pidfd = None

# This boundary is called only by a deployment-owned parent. No CLI, environment
# switches, or producer-controlled pins can construct publication authority.
class GuestSupervisor:
    def __init__(self, process, listener, *, executable_sha256, uid, gid,
                 cgroup, timeout, invocation, challenge, deadline):
        if (listener.family != socket.AF_UNIX or
                listener.type != socket.SOCK_SEQPACKET or
                not listener.getsockopt(socket.SOL_SOCKET, socket.SO_ACCEPTCONN) or
                not 0 < timeout <= 30 or not math.isfinite(deadline) or deadline <= time.monotonic()):
            raise ValueError("Expected bounded dedicated producer listener")
        self._lease = None
        _require_guid(invocation)
        _require_digest(challenge)
        self._invocation = invocation
        self._challenge = challenge
        self._delivery_gate = Lock()
        self._delivered = False
        self._proposal = None
        self._authorized_payload = None
        self._deadline = deadline
        listener.settimeout(min(timeout, max(0, deadline - time.monotonic())))
        connection, _ = listener.accept()
        try:
            self._lease = GuestPeerLease(process, executable_sha256=executable_sha256,
                                         uid=uid, gid=gid, cgroup=cgroup)
            self._lease.bind_accepted_peer(connection)
        except BaseException:
            connection.close()
            self.close()
            raise
        self._executable_sha256 = executable_sha256
        try:
            self.check_live()
        except BaseException:
            self.close()
            raise

    def check_live(self):
        if self._lease is None or time.monotonic() >= self._deadline:
            raise PermissionError("Producer supervision ended")
        self._lease.check_live()
        if time.monotonic() >= self._deadline:
            raise PermissionError("Producer supervision expired during observation")

    def authorize_proposal(self, proposal, read_independent_pins):
        """Record the exact proposal and authority observed before publication."""
        invocation, attempt, manifest = proposal
        if invocation != self._invocation:
            raise PermissionError("Publication differs from the original producer invocation")
        _require_guid(attempt)
        _require_digest(manifest)
        self.check_live()
        pins = read_independent_pins(proposal)
        if pins is None or pins.get("challenge") != self._challenge:
            raise PermissionError("Original publication pins are unavailable")
        payload = _encode_committed_pins(pins, invocation, attempt, manifest,
                                         self._executable_sha256)
        with self._delivery_gate:
            self.check_live()
            if self._proposal is not None or self._delivered:
                raise PermissionError("Publication proposal already authorized")
            self._proposal = (invocation, attempt, manifest)
            self._authorized_payload = payload
    def committed_pin_frame(self, key: bytes, *, proposal, confirm_original_attempt,
                            read_independent_pins) -> bytes:
        """Return one authenticated frame after independent commit confirmation.

        The trusted parent owns both callbacks, the session key and the original
        proposal. Neither callback may take its pins from the producer socket.
        The caller delivers the complete frame via the protected Studio session.
        """
        with self._delivery_gate:
            if self._delivered or len(key) != 32 or proposal != self._proposal:
                raise PermissionError("Invalid or consumed Studio handoff session")
            self._delivered = True
            authorized_payload = self._authorized_payload
        self.check_live()
        invocation, attempt, manifest = proposal
        if invocation != self._invocation:
            raise PermissionError("Publication differs from the original producer invocation")
        _require_guid(attempt)
        _require_digest(manifest)
        first = read_independent_pins(proposal)
        if first is None or first.get("challenge") != self._challenge:
            raise PermissionError("Original publication pins are unavailable")
        payload = _encode_committed_pins(first, invocation, attempt, manifest,
                                         self._executable_sha256)
        if payload != authorized_payload:
            raise PermissionError("Publication pins differ from pre-move authority")
        if not confirm_original_attempt(proposal):
            raise PermissionError("Original publication is not confirmed")
        self.check_live()
        final = read_independent_pins(proposal)
        if final is None or _encode_committed_pins(final, invocation, attempt, manifest,
                                                   self._executable_sha256) != payload:
            raise PermissionError("Original publication pins changed")
        self.check_live()
        prefix = b"CW-G3-PINS/1\n" + struct.pack(">I", len(payload)) + payload
        return prefix + hmac.digest(key, prefix, "sha256")

    def deliver_committed_pins(self, *, proposal, confirm_original_attempt,
                               read_independent_pins, provision_studio_session):
        """Provision and use a session on the deployment-owned Studio channel.

        Provisioning must authenticate Studio, copy the key and expected context,
        and return a context manager whose exit revokes that Studio session.
        The returned deliver function must complete consumption before it returns.
        """
        key = bytearray(secrets.token_bytes(32))
        try:
            frame = self.committed_pin_frame(
                key, proposal=proposal, confirm_original_attempt=confirm_original_attempt,
                read_independent_pins=read_independent_pins)
            # Use frozen pre-move authority, never the received frame, as
            # independent expectations. Do not pass guest-supplied values here.
            expected = json.loads(self._authorized_payload)
            context = {field: expected[field] for field in (
                "challenge", "invocation", "attempt", "manifestSha256",
                "runtimeLockSha256", "supervisorApprovalSha256",
                "producerExecutableSha256", "producerImageSha256",
                "producerSourceSnapshotSha256", "requestPins")}
            self.check_live()
            with provision_studio_session(memoryview(key).toreadonly(), context) as deliver:
                self.check_live()
                deliver(frame)
        finally:
            key[:] = b"\0" * len(key)

    def close(self):
        if self._lease is not None:
            self._lease.close()
            self._lease = None


@contextmanager
def supervise_producer(listener, launch, *, executable_sha256, uid, gid,
                       cgroup, timeout, invocation, challenge, deadline):
    """Protected parent entry point, with no command-line or ambient activation.

    The deployment supplies an exclusive listener and a context manager
    launching and reaping the original producer in approved containment.
    The child receives only the endpoint address; listener/key stay private.
    """
    with listener:
        if (listener.family != socket.AF_UNIX or
                listener.type != socket.SOCK_SEQPACKET or
                not listener.getsockopt(socket.SOL_SOCKET, socket.SO_ACCEPTCONN)):
            raise PermissionError("Expected a deployment-owned producer listener")
        _require_guid(invocation)
        _require_digest(challenge)
        if not math.isfinite(deadline) or deadline <= time.monotonic() or not 0 < timeout <= 30:
            raise PermissionError("Protected launch session expired or has an invalid timeout")
        with launch(listener.getsockname()) as process:
            supervisor = GuestSupervisor(
                process, listener, executable_sha256=executable_sha256, uid=uid, gid=gid,
                cgroup=cgroup, timeout=timeout, invocation=invocation,
                challenge=challenge, deadline=deadline)
            try:
                listener.close()
                yield supervisor
            finally:
                supervisor.close()


def studio_client_tls_context(*, ca_bundle: pathlib.Path, client_certificate: pathlib.Path,
                              client_key: pathlib.Path) -> ssl.SSLContext:
    """Load credentials from the authenticated deployment's protected paths."""
    for path in (ca_bundle, client_certificate, client_key):
        if not path.is_absolute() or path.resolve(strict=True) != path:
            raise PermissionError("Expected an absolute non-linked TLS credential path")
        for parent in path.parents:
            info = parent.stat()
            if info.st_uid not in (0, os.geteuid()) or info.st_mode & 0o022:
                raise PermissionError("TLS credential directory is writable by other principals")
        info = path.stat()
        if (not stat.S_ISREG(info.st_mode) or info.st_uid not in (0, os.geteuid()) or
                info.st_mode & 0o022):
            raise PermissionError("TLS credential is not a protected regular file")
        if path == client_key and info.st_mode & 0o077:
            raise PermissionError("TLS client key must be private")

    context = ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    context.minimum_version = context.maximum_version = ssl.TLSVersion.TLSv1_3
    context.load_verify_locations(cafile=str(ca_bundle))
    context.load_cert_chain(certfile=str(client_certificate), keyfile=str(client_key))
    context.set_alpn_protocols(["cw-g3-provision/1"])
    return context


def studio_tls_provisioner(connect, tls_context, *, hostname, certificate_sha256, deadline):
    """Build the caller's provisioning callback for an approved Studio endpoint.

    Deployment owns connect (a bounded TCP connector) and the dedicated TLS
    context, including its client certificate. Studio must require that client
    identity and independently match the original transaction before disclosure.
    """
    _require_digest(certificate_sha256)
    if (not hostname or tls_context.protocol != ssl.PROTOCOL_TLS_CLIENT or
            not tls_context.check_hostname or tls_context.verify_mode != ssl.CERT_REQUIRED or
            not math.isfinite(deadline) or deadline <= time.monotonic()):
        raise PermissionError("Invalid protected Studio endpoint configuration")

    def remaining():
        seconds = deadline - time.monotonic()
        if seconds <= 0:
            raise TimeoutError("Protected Studio session expired")
        return seconds

    @contextmanager
    def provision(key, expected_context):
        if len(key) != 32:
            raise ValueError("Invalid protected Studio session key")
        context = json.dumps(expected_context, ensure_ascii=True, separators=(",", ":"),
                             sort_keys=True, allow_nan=False).encode("ascii")
        if not 1 <= len(context) <= 16384:
            raise ValueError("Studio expected context exceeds its byte bound")

        with connect(remaining()) as connection:
            connection.settimeout(remaining())
            with tls_context.wrap_socket(connection, server_hostname=hostname) as channel:
                certificate = channel.getpeercert(binary_form=True)
                if (channel.version() != "TLSv1.3" or
                        channel.selected_alpn_protocol() != "cw-g3-provision/1" or not certificate or
                        hashlib.sha256(certificate).hexdigest() != certificate_sha256):
                    raise PermissionError("Studio receiver differs from the approved endpoint")

                def send(data):
                    channel.settimeout(remaining())
                    channel.sendall(data)

                send(b"CW-G3-SESSION/1\n" + struct.pack(">I", len(context)))
                send(key)
                send(context)
                delivered = False

                def deliver(frame):
                    nonlocal delivered
                    if delivered or not 1 <= len(frame) <= 16433:
                        raise PermissionError("Invalid or consumed Studio handoff frame")
                    delivered = True
                    send(frame)
                    channel.settimeout(remaining())
                    if channel.recv(1) != b"\x01":
                        raise PermissionError("Studio did not acknowledge the original pins")
                    remaining()

                yield deliver
                channel.settimeout(remaining())
                # Signal the authenticated end of this one-use session.
                # unwrap returns the TCP socket after both close_notify alerts.
                with channel.unwrap():
                    pass

    return provision


def _require_digest(value):
    if (not isinstance(value, str) or len(value) != 64 or
            any(c not in "0123456789abcdef" for c in value)):
        raise ValueError("Invalid authenticated SHA-256 pin")


def _require_guid(value):
    parsed = uuid.UUID(value)
    if not parsed.int or str(parsed) != value:
        raise ValueError("Invalid original publication identity")


def _encode_committed_pins(pins, invocation, attempt, manifest, executable):
    def exact_fields(value, fields):
        if not isinstance(value, dict) or set(value) != set(fields.split()):
            raise ValueError("Unexpected authenticated pin fields")

    _require_guid(invocation)
    _require_guid(attempt)
    _require_digest(manifest)
    exact_fields(pins, "challenge runtimeLockSha256 supervisorApprovalSha256 "
                      "producerImageSha256 producerSourceSnapshotSha256 envelopeSha256 "
                      "requestPins appliedPins")
    for field in ("challenge", "runtimeLockSha256", "supervisorApprovalSha256",
                  "producerImageSha256", "producerSourceSnapshotSha256", "envelopeSha256"):
        _require_digest(pins[field])
    request, applied = pins["requestPins"], pins["appliedPins"]
    exact_fields(request, "requestSha256 snapshotSha256 producerImageSha256 "
                          "producerSourceSnapshotSha256 semanticProfile sessionBytesSha256")
    exact_fields(applied, "runId producerId semanticProfile mode requestSha256 snapshotSha256 "
                          "sessionSha256 isolationReceiptSha256 compilationSha256 inventorySha256 "
                          "designSetSha256 sessionLockSha256 independentDecisionSha256 policySha256 resultSha256")
    for group in (request, applied):
        for field, value in group.items():
            if field.endswith("Sha256") and (value is not None or
                    field not in ("sessionLockSha256", "independentDecisionSha256")):
                _require_digest(value)
    mode = applied["mode"]
    if (mode not in ("Prototype", "Engineering", "Qualification") or
            mode != "Prototype" and applied["sessionLockSha256"] is None or
            mode == "Qualification" and applied["independentDecisionSha256"] is None):
        raise ValueError("Missing validation mode or policy authority")
    for field in ("runId", "producerId", "semanticProfile"):
        if not isinstance(applied[field], str) or not 1 <= len(applied[field]) <= 256:
            raise ValueError("Invalid applied policy identity")
    for field in ("requestSha256", "snapshotSha256", "semanticProfile"):
        if request[field] != applied[field]:
            raise ValueError("Request and applied pins differ")
    if (request["sessionBytesSha256"] != applied["sessionSha256"] or
            request["producerImageSha256"] != pins["producerImageSha256"] or
            request["producerSourceSnapshotSha256"] != pins["producerSourceSnapshotSha256"]):
        raise ValueError("Request and producer binding differ")
    payload = json.dumps({
        "schema": "circuitweave.g3-applied-pin-handoff/v1",
        "invocation": invocation, "attempt": attempt, "manifestSha256": manifest,
        "producerExecutableSha256": executable, **pins,
    }, ensure_ascii=True, separators=(",", ":"), sort_keys=True, allow_nan=False).encode("ascii")
    if not 1 <= len(payload) <= 16384:
        raise ValueError("Authenticated pin frame exceeds its bound")
    return payload
