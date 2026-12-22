"""Linux guest peer guard for a protected parent-owned producer transaction.

The caller must hold a protected launch plan, launch the producer itself, and
accept the producer's connection on a dedicated, access-controlled Unix socket.
A pre-created socketpair or the outer WSL process is not a producer observation.
This module is deliberately not a deployment issuer or a wire transport.
"""
import hashlib
import os
import pathlib
import select
import socket
import struct
import subprocess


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
        self._check_process()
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
