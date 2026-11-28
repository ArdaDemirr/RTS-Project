"""Turkish display names of units, buildings and techs, read from the game UI table (UiNames.cs), so the KB, the
search and the AI's answers use exactly the names the player sees ("Ahır", "Demirci", "Ok Tüyleme").

Generated, not hand-kept: the Units / Buildings / Techs dictionaries of UiNames.cs are parsed (read only). ALIASES are
the few everyday or older names a player may type that the UI does not show ("Demirhane", "Okçu Ocağı", "Kapı");
they are understood in questions and searches but never written by the AI. FALLBACK keeps the module usable when the
Unity project is not next to ai/ (tests in a bare checkout).
"""
from __future__ import annotations

import re
from functools import lru_cache
from pathlib import Path

UI_NAMES_CS = (Path(__file__).resolve().parents[2] / "Assets" / "_Project" / "Scripts" / "UI" / "TacticalHUD"
               / "UiNames.cs")
_ENTRY = re.compile(r'\{\s*"([^"]+)"\s*,\s*"([^"]+)"\s*\}')
_BLOCK = re.compile(r"Dictionary<string,\s*string>\s+(Units|Buildings|Techs)\s*=\s*new[^{]*\{(.*?)\n\s*\};", re.S)

# Names a player may type that the UI does not use (id -> names). Understood, never written by the AI.
ALIASES: dict[str, tuple[str, ...]] = {
    "spearman": ("Mızrakçı",), "horse_rifleman": ("Atlı Tüfekçi",), "worker": ("Köylü",),
    "archery_range": ("Okçu Ocağı", "Okçu Poligonu", "Atış Alanı"), "blacksmith": ("Demirhane",),
    "windmill": ("Yel Değirmeni",), "church": ("Kilise", "Mescit"), "wall_door": ("Kapı",),
    "wall": ("Duvar",), "watch_tower": ("Kule",), "market": ("Çarşı",),
    "castle": ("Hisar",),
}

FALLBACK = {  # the UiNames.cs values at the time of writing (used only when the file cannot be read)
    "worker": "İşçi", "spearman": "Mızraklı", "archer": "Okçu", "cavalry": "Süvari", "swordsman": "Kılıçlı",
    "knight": "Şövalye", "rifleman": "Tüfekçi", "horse_archer": "Atlı Okçu", "horse_rifleman": "Ejderha Süvarisi",
    "town_center": "Şehir Merkezi", "house": "Ev", "barracks": "Kışla", "archery_range": "Okçuluk Alanı",
    "stable": "Ahır", "farm": "Çiftlik", "lumber_camp": "Kereste Kampı", "mining_camp": "Maden Kampı",
    "blacksmith": "Demirci", "market": "Pazar", "windmill": "Değirmen", "church": "Cami", "castle": "Kale",
    "wonder": "Harika", "watch_tower": "Gözetleme Kulesi", "wall_door": "Sur Kapısı", "wall": "Sur",
}


@lru_cache(maxsize=1)
def ui_names() -> dict[str, str]:
    """id -> Turkish UI name for every unit, building and tech in UiNames.cs (first entry wins per id)."""
    out: dict[str, str] = {}
    try:
        src = UI_NAMES_CS.read_text(encoding="utf-8-sig")
    except OSError:
        return dict(FALLBACK)
    for _kind, body in _BLOCK.findall(src):
        for i, name in _ENTRY.findall(body):
            out.setdefault(i.strip().lower().replace(" ", "_"), name)
    return out or dict(FALLBACK)


def tr_lower(text: str) -> str:
    """Turkish lower case ("İşçi" -> "işçi", "IŞIK" -> "ışık")."""
    return text.replace("İ", "i").replace("I", "ı").lower()


def name(i: str, default: str | None = None) -> str | None:
    return ui_names().get(i, default)


def aliases(i: str) -> tuple[str, ...]:
    return ALIASES.get(i, ())


_SOFT = "fstkçşhp"  # voiceless consonants: the locative suffix hardens (Kalıp'ta)
_BACK = "aıou"


def locative(n: str) -> str:
    """Turkish locative of a name: "Demirci" -> "Demirci'de", "Pazar" -> "Pazar'da", "Şehir Merkezi" ->
    "Şehir Merkezi'nde" (compound noun: buffer n), "Kışla" -> "Kışla'da"."""
    vowels = [c for c in tr_lower(n) if c in "aeıioöuü"]
    back = bool(vowels) and vowels[-1] in _BACK
    last = tr_lower(n)[-1:]
    if " " in n and last in "ıiuü":
        suffix = "nda" if back else "nde"
    elif last in _SOFT:
        suffix = "ta" if back else "te"
    else:
        suffix = "da" if back else "de"
    return f"{n}'{suffix}"


# ---------------------------------------------------------------- entity linking: which game things a text names

GAMEDATA = Path(__file__).resolve().parents[2] / "Assets" / "_Project" / "Resources" / "GameData"


@lru_cache(maxsize=1)
def game_names() -> dict[str, str]:
    """id -> English GameData name of every unit, building and tech ({} without GameData)."""
    import json
    out: dict[str, str] = {}
    try:
        for f, k in (("units.json", "units"), ("buildings.json", "buildings"), ("techs.json", "techs")):
            for row in json.loads((GAMEDATA / f).read_text(encoding="utf-8-sig"))[k]:
                out[row["id"]] = row["name"]
    except (OSError, ValueError, KeyError):
        return {}
    return out


_SHORT_SUFFIX = {"", "i", "in", "e", "de", "den", "ler", "lar", "leri", "lari", "ine", "inde", "a", "da", "dan", "si",
                 "ye", "ya", "yi", "nin", "s", "es", "u", "un", "ni", "nu", "yu", "nun", "e", "te", "ta"}


@lru_cache(maxsize=1)
def _name_patterns() -> tuple[tuple[re.Pattern, str], ...]:
    """(pattern on folded text, id) for every unit / building / tech name: Turkish UI name, aliases, English name and
    id, longest first, each allowing a Turkish suffix ("Ahır'da", "okçuları") or an English plural."""
    from rag.turkish import fold
    tr = ui_names()
    names: dict[str, str] = {}
    for i, english in game_names().items():
        for n in (tr.get(i, ""), *ALIASES.get(i, ()), english, i.replace("_", " ")):
            f = " ".join(re.findall(r"[a-z0-9]+", fold(n)))
            if len(f) >= 2:
                names.setdefault(f, i)
    out = []
    for f in sorted(names, key=len, reverse=True):
        head = r"(?<![a-z0-9])" + r"[\s'-]+".join(re.escape(w) for w in f.split())
        if len(f.split()[-1]) >= 4:
            rx = head + r"(?:'?[a-z]{0,7})(?![a-z0-9])"
        else:
            rx = head + r"(?:'?(?:" + "|".join(sorted(_SHORT_SUFFIX - {""}, key=len, reverse=True)) + r"))?(?![a-z0-9])"
        out.append((re.compile(rx), names[f]))
    return tuple(out)


def folded_same_length(text: str) -> str:
    """fold() of text with the same length (positions stay valid in the original text)."""
    from rag.turkish import fold
    f = fold(text or "")
    if len(f) != len(text or ""):  # an unusual character changed the length: fold one character at a time
        f = "".join((fold(c) or " ")[:1] for c in text)
    return f


def mentions(text: str) -> list[tuple[int, int, str]]:
    """[(start, end, id)] of the game things named in `text` (positions in the original text), longest name first,
    no overlaps."""
    f = folded_same_length(text)
    taken = [False] * len(f)
    out = []
    for rx, i in _name_patterns():
        for m in rx.finditer(f):
            if any(taken[m.start():m.end()]):
                continue
            for k in range(m.start(), m.end()):
                taken[k] = True
            out.append((m.start(), m.end(), i))
    return sorted(out)


