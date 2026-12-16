import tempfile
import unittest
from pathlib import Path
import audit

class DocumentationAuditTests(unittest.TestCase):
    def test_missing_pages_refused(self):
        with tempfile.TemporaryDirectory() as directory:
            self.assertEqual(len(audit.audit(directory)), len(audit.PAGES))

    def test_current_pages_and_broken_link(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name in audit.PAGES:
                page = root / name
                page.parent.mkdir(parents=True, exist_ok=True)
                page.write_text("# Current\n", encoding="utf-8")
            self.assertEqual(audit.audit(root), [])
            (root / audit.PAGES[0]).write_text("[missing](missing.md)", encoding="utf-8")
            self.assertEqual(len(audit.audit(root)), 1)

if __name__ == "__main__":
    unittest.main()