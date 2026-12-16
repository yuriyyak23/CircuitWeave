"""Repository-local audit of the current documentation entry points."""
import argparse
import re
from pathlib import Path

PAGES = (
    "docs/README.md", "docs/current/INVENTORY.md", "docs/current/STATUS.md",
    "docs/TODO.md", "docs/TEST_TODO.md", "docs/roadmap/README.md",
    "docs/roadmap/unified-refactoring/README.md",
    "docs/roadmap/unified-refactoring/STRATEGY_V4.md",
    "docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md",
)

def audit(root):
    root = Path(root).resolve()
    errors = []
    for name in PAGES:
        page = root / name
        if not page.is_file():
            errors.append(f"Missing current page: {name}")
            continue
        text = page.read_text(encoding="utf-8-sig")
        for target in re.findall(r"\[[^\]]*\]\(([^)]+)\)", text):
            target = target.strip("<>").split("#", 1)[0]
            if not target or re.match(r"^[a-zA-Z][a-zA-Z0-9+.-]*:", target):
                continue
            if not (page.parent / target).exists():
                errors.append(f"{name}: missing link {target}")
    return errors

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--root", default=".")
    parser.add_argument("--live", action="store_true", help="Compatibility flag; checks local files.")
    args = parser.parse_args()
    errors = audit(args.root)
    for error in errors:
        print(error)
    if not errors:
        print("Current documentation links PASS")
    return bool(errors)

if __name__ == "__main__":
    raise SystemExit(main())