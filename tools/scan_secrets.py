#!/usr/bin/env python3
"""
Scans repository files for leaked API keys, tokens, and Photon credentials.
"""

import re
import sys
from pathlib import Path

ROOT_DIR = Path(__file__).resolve().parent.parent

PATTERNS = [
    (re.compile(r"AIza[0-9A-Za-z-_]{35}"), "Google API Key"),
    (re.compile(r"sk-[a-zA-Z0-9]{32,}"), "OpenAI Secret Key"),
    (re.compile(r"AKIA[0-9A-Z]{16}"), "AWS Access Key"),
    (re.compile(r"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", re.IGNORECASE), "GUID / Possible Photon AppId in config"),
]

IGNORED_DIRS = {".git", ".vs", "Library", "Temp", "Obj", "Build", "Builds", ".venv", "__pycache__", "ThirdParty"}
IGNORED_FILES = {"package-lock.json", "packages-lock.json", "ProjectVersion.txt"}

def main():
    print("Scanning repository for secrets...")
    leaks = []

    for path in ROOT_DIR.rglob("*"):
        if path.is_dir() or any(part in IGNORED_DIRS for part in path.parts):
            continue
        SCAN_EXTENSIONS = {".cs", ".py", ".json", ".md", ".txt", ".env", ".yaml", ".yml", ".xml", ".ini", ".cfg"}
        if path.suffix.lower() not in SCAN_EXTENSIONS:
            continue

        try:
            with open(path, "r", encoding="utf-8", errors="ignore") as f:
                content = f.read()
                for pattern, name in PATTERNS:
                    # Allow guid patterns in code files, only warn if in sensitive files or labeled AppId
                    if "Photon AppId" in name and not any(k in content.lower() for k in ["appid", "photon"]):
                        continue
                    matches = pattern.findall(content)
                    if matches:
                        leaks.append(f"Possible {name} in {path.relative_to(ROOT_DIR)}")
        except Exception:
            pass

    if leaks:
        print(f"\nFAILED with {len(leaks)} secret warning(s):", file=sys.stderr)
        for leak in leaks:
            print(f"  - {leak}", file=sys.stderr)
        sys.exit(1)

    print("\nSUCCESS: No secrets or credentials detected!")
    sys.exit(0)

if __name__ == "__main__":
    main()
