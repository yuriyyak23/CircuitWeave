import json
import unittest
from reader import Refusal, parse_session, parse_result

SESSION = dict(schemaVersion="circuitweave.csharp-hls-run-policy/v1", runId="run-1",
 requestedMode="Prototype", snapshotSha256="a"*64, producerId="core-dev",
 semanticProfile="pure-scalar-v1")

def encode(value): return json.dumps(value, separators=(",", ":")).encode()

class ReaderTests(unittest.TestCase):
 def test_valid_session_and_result(self):
  session=parse_session(encode(SESSION), "Prototype")
  result=dict(SESSION, effectiveMode="Prototype", disposition="CandidateOnly", checks=[], stageResults=[])
  self.assertEqual("CandidateOnly", parse_result(encode(result), session).disposition)
 def refused(self, payload, mode="Prototype"):
  with self.assertRaises(Refusal): parse_session(payload, mode)
 def test_unknown_version_unknown_field_duplicate_and_truncated_refuse(self):
  for payload in (encode(dict(SESSION, schemaVersion="v2")),
   encode(dict(SESSION, extra="x")),
   b'{"schemaVersion":"circuitweave.csharp-hls-run-policy/v1","runId":"x","runId":"y"}',
   encode(SESSION)[:-1]):
   with self.subTest(payload=payload): self.refused(payload)
 def test_unknown_or_mismatched_requested_mode_refuses(self):
  self.refused(encode(dict(SESSION, requestedMode="Prototype;Qualification")))
  with self.assertRaises(Refusal): parse_session(encode(SESSION), "Qualification")
 def test_bad_digest_refuses(self): self.refused(encode(dict(SESSION, snapshotSha256="0"*63+"G")))
 def test_result_mismatch_and_promotion_refuse(self):
  session=parse_session(encode(SESSION), "Prototype")
  for change in ({"effectiveMode":"Qualification"},{"runId":"other"},{"disposition":"Verified"}):
   result=dict(SESSION,effectiveMode="Prototype",disposition="CandidateOnly",checks=[],stageResults=[]); result.update(change)
   with self.subTest(change=change), self.assertRaises(Refusal): parse_result(encode(result),session)

 def test_checks_and_stage_outcomes(self):
  session=parse_session(encode(SESSION), "Prototype")
  result=dict(SESSION, effectiveMode="Prototype", disposition="CandidateOnly",
   checks=[dict(id="sdk-origin", reason="Provenance", outcome="Warning")],
   stageResults=[dict(id="rtl", outcome="NotRun")])
  self.assertEqual("NotRun", parse_result(encode(result), session).stage_results[0]["outcome"])
  for field, value in (("checks", [dict(id="x", reason="Integrity", outcome="Warning")]),
                       ("checks", [dict(id="x", reason="Unknown", outcome="Passed")]),
                       ("stageResults", [dict(id="rtl", outcome="Passed"), dict(id="rtl", outcome="NotRun")])):
   invalid=dict(result, **{field:value})
   with self.subTest(field=field, value=value), self.assertRaises(Refusal):
    parse_result(encode(invalid), session)

if __name__ == "__main__": unittest.main(verbosity=2)
