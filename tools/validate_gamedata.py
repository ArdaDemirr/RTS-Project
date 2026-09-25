#!/usr/bin/env python3
"""
GameData validation script for Emberfront RTS.
Verifies consistency, uniqueness of IDs, and validity of references across all JSON data files.
"""

import json
import sys
from pathlib import Path

GAME_DATA_DIR = Path(__file__).resolve().parent.parent / "Assets" / "_Project" / "Resources" / "GameData"

REQUIRED_FILES = [
    "config.json",
    "resources.json",
    "units.json",
    "buildings.json",
    "techs.json",
    "combat.json",
    "map.json",
    "zones.json"
]

def load_json(name: str) -> dict:
    path = GAME_DATA_DIR / name
    if not path.exists():
        print(f"ERROR: Missing required data file: {path}", file=sys.stderr)
        sys.exit(1)
    with open(path, "r", encoding="utf-8") as f:
        return json.load(f)

def main():
    print(f"Validating GameData files in {GAME_DATA_DIR}...")
    errors = []

    # Check all files exist
    for f in REQUIRED_FILES:
        if not (GAME_DATA_DIR / f).exists():
            errors.append(f"Missing file: {f}")

    if errors:
        for e in errors:
            print(f"[-] {e}", file=sys.stderr)
        sys.exit(1)

    # Load data
    config = load_json("config.json")
    units_data = load_json("units.json")
    buildings_data = load_json("buildings.json")
    techs_data = load_json("techs.json")
    combat_data = load_json("combat.json")
    zones_data = load_json("zones.json")

    units = {u["id"]: u for u in units_data.get("units", [])}
    buildings = {b["id"]: b for b in buildings_data.get("buildings", [])}
    techs = {t["id"]: t for t in techs_data.get("techs", [])}

    print(f"[+] Found {len(units)} units, {len(buildings)} buildings, {len(techs)} techs.")

    # 1. Uniqueness
    if len(units) != len(units_data.get("units", [])):
        errors.append("Duplicate unit IDs detected!")
    if len(buildings) != len(buildings_data.get("buildings", [])):
        errors.append("Duplicate building IDs detected!")
    if len(techs) != len(techs_data.get("techs", [])):
        errors.append("Duplicate tech IDs detected!")

    # 2. Unit references
    for uid, u in units.items():
        trained_at = u.get("trained_at")
        if trained_at and trained_at not in buildings:
            errors.append(f"Unit '{uid}' trained_at building '{trained_at}' does not exist!")
        for res, amt in u.get("cost", {}).items():
            if amt < 0:
                errors.append(f"Unit '{uid}' has negative cost for {res}: {amt}")

    # 3. Building references
    for bid, b in buildings.items():
        for req in b.get("requires", []):
            if req not in buildings:
                errors.append(f"Building '{bid}' requires building '{req}' which does not exist!")
        for train_uid in b.get("trains", []):
            if train_uid not in units:
                errors.append(f"Building '{bid}' trains unknown unit '{train_uid}'!")
        for res_id in b.get("researches", []):
            if res_id not in techs:
                errors.append(f"Building '{bid}' researches unknown tech '{res_id}'!")

    # 4. Tech references
    for tid, t in techs.items():
        researched_at = t.get("researched_at")
        if researched_at and researched_at not in buildings:
            errors.append(f"Tech '{tid}' researched_at building '{researched_at}' does not exist!")

    # 5. Combat multipliers
    classes = set(combat_data.get("armor_classes", []))
    for uid in ["spearman", "archer", "cavalry", "swordsman", "knight"]:
        if uid in combat_data.get("multipliers", {}):
            mults = combat_data["multipliers"][uid]
            for target_class in classes:
                if target_class not in mults:
                    errors.append(f"Unit '{uid}' missing multiplier against class '{target_class}'")

    if errors:
        print(f"\nFAILED with {len(errors)} error(s):", file=sys.stderr)
        for err in errors:
            print(f"  - {err}", file=sys.stderr)
        sys.exit(1)

    print("\nSUCCESS: All GameData files validated successfully!")
    sys.exit(0)

if __name__ == "__main__":
    main()
