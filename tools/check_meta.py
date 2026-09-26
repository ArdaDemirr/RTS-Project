#!/usr/bin/env python3
"""
Checks that every file/directory in Assets has a corresponding .meta file,
and that no orphaned .meta files exist.
"""

import sys
from pathlib import Path

ASSETS_DIR = Path(__file__).resolve().parent.parent / "Assets"

def main():
    print(f"Checking meta files in {ASSETS_DIR}...")
    errors = []

    # Check for missing .meta
    for path in ASSETS_DIR.rglob("*"):
        if path.name.endswith(".meta"):
            continue
        meta_file = path.parent / f"{path.name}.meta"
        if not meta_file.exists():
            errors.append(f"Missing .meta for: {path.relative_to(ASSETS_DIR)}")

    # Check for orphan .meta
    for meta_path in ASSETS_DIR.rglob("*.meta"):
        target_name = meta_path.name[:-5]
        target_path = meta_path.parent / target_name
        if not target_path.exists():
            errors.append(f"Orphaned .meta without asset: {meta_path.relative_to(ASSETS_DIR)}")

    if errors:
        print(f"\nFAILED with {len(errors)} meta error(s):", file=sys.stderr)
        for err in errors[:20]:
            print(f"  - {err}", file=sys.stderr)
        if len(errors) > 20:
            print(f"  ... and {len(errors) - 20} more.", file=sys.stderr)
        sys.exit(1)

    print("\nSUCCESS: All .meta files are consistent!")
    sys.exit(0)

if __name__ == "__main__":
    main()
