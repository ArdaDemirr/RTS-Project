"""Turkish -> game-term query expansion for the BM25 side of the search (the KB is English).

The BM25 tokenizer only keeps [a-z0-9], so a Turkish query has almost no tokens in common with the KB. Each Turkish word is
folded (ç->c, ş->s, ğ->g, ı->i, ö->o, ü->u), matched to the longest stem in STEMS by prefix (Turkish adds suffixes:
okçuları, kışlada), and the English terms of that stem are appended to the query. Terms come from the GameData names
(units, buildings, techs, resources) and the KB rule docs; nothing is downloaded. English queries pass through unchanged.
"""
from __future__ import annotations

import re

_FOLD = str.maketrans("çşğıöüâîû", "csgioueiu")
_WORD = re.compile(r"[^\W\d_]+", re.UNICODE)

# folded Turkish stem -> English game terms
STEMS: dict[str, str] = {
    # units
    "okcu": "archer", "mizrakci": "spearman", "mizrak": "spearman", "kilic": "swordsman", "kilicli": "swordsman",
    "atli": "cavalry", "suvari": "cavalry", "binici": "cavalry", "sovalye": "knight", "tufek": "rifleman",
    "tufekci": "rifleman", "isci": "worker", "koylu": "worker", "asker": "soldier unit", "birlik": "unit",
    "atlar": "horse cavalry",  # not "at": that is an English word too
    # buildings
    "bina": "building", "yapi": "building", "kisla": "barracks", "ahir": "stable", "ciftlik": "farm",
    "kereste": "lumber camp wood", "odun": "wood lumber camp", "tahta": "wood lumber camp",
    "maden": "mining camp gold stone", "kule": "watch tower", "gozetleme": "watch tower", "demirci": "blacksmith",
    "degirmen": "windmill food", "kilise": "church", "cami": "church", "pazar": "market", "kale": "castle", "harika": "wonder",
    "sur": "wall", "duvar": "wall", "kapi": "door gate wall", "ev": "house population", "konut": "house",
    "sehir": "town center", "merkez": "center", "ana": "main", "okculuk": "archery range archer",
    "menzil": "range", "alan": "area range", "ussu": "base town center",
    # resources
    "yiyecek": "food", "yemek": "food", "gida": "food", "av": "food", "altin": "gold", "tas": "stone", "kaynak": "resource economy",
    "toplam": "gather economy", "topla": "gather economy", "ekonomi": "economy", "uret": "train", "egit": "train",
    "insa": "build", "yap": "build", "kur": "build", "maliyet": "cost", "fiyat": "cost price", "ucret": "cost",
    # rules / techs
    "cag": "age", "atla": "advance age 2 up", "ilerle": "advance age", "yukselt": "upgrade age", "cagi": "age",
    "nufus": "population house", "sinir": "cap limit", "limit": "cap limit", "artir": "increase more",
    "kapasite": "capacity carry", "tasima": "carry capacity wheelbarrow worker", "tasi": "carry capacity wheelbarrow",
    "el": "hand", "araba": "cart wheelbarrow", "geli": "upgrade tech", "gelistir": "upgrade tech",
    "arastir": "research tech", "teknoloji": "tech", "demir": "iron weapons", "silah": "weapons",
    "zirh": "armor", "ok": "arrow fletching", "kazan": "win victory", "zafer": "victory", "yen": "win victory",
    "kaybet": "lose victory", "kaybed": "lose victory defeat", "yenil": "lose defeat victory",
    "teslim": "surrender victory", "berabere": "draw victory", "oyun": "game", "mac": "match game", "harita": "map", "karanlik": "fog war",
    "sis": "fog war", "gorun": "visible fog vision", "gorus": "vision fog", "gormek": "vision fog", "kesif": "vision fog scout",
    "uzak": "ranged distance", "uzaktan": "ranged distance", "menzilli": "ranged archer",
    "vur": "shoot attack", "ates": "shoot attack", "saldir": "attack stance", "savun": "defend defence",
    "savunma": "defence tower", "dusman": "enemy", "rakip": "enemy", "karsi": "counter", "durdur": "counter stop",
    "guclu": "strong", "hizli": "fast speed", "hiz": "speed", "pahali": "expensive",
    "ucuz": "cheap cost", "takip": "chase stance", "mevzi": "stance", "durus": "stance", "tutum": "stance", "kendiligin": "stance aggressive attack",
    "garnizon": "garrison shelter building", "sigin": "garrison shelter inside building", "sigina": "garrison shelter",
    "tahliye": "ungarrison eject evacuate garrison", "iceri": "garrison inside building", "icine": "garrison inside building",
    "sok": "garrison put inside building", "gir": "garrison enter building", "girsin": "garrison enter building",
    "don": "back to work return ungarrison", "cikar": "train",
    "uzag": "ranged distance vision", "goren": "vision sight", "gorur": "vision sight", "birim": "unit",
    "ilk": "start starting", "baslangic": "start starting", "baslang": "start starting",
    "ikinci": "age 2 ii second", "ucuncu": "age 3 iii third", "dorduncu": "age 4 iv fourth",
    "feodal": "age 2 ii feudal", "imparatorluk": "age 4 iv imperial", "sifa": "heal mosque church area",
    "iyiles": "heal mosque church garrison", "testere": "saw lumber wood","laya": "laya ai commander", "ogren": "taught examples learn laya",
    "ogret": "taught examples teach laya", "acil": "unlock open", "hile": "cheat rules", "ticari": "trade market",
    "takas": "trade market exchange", "ticaret": "trade market", "satin": "buy trade market",
    "satis": "sell trade market", "sat": "sell trade market", "alim": "buy trade market",
    "yerlestir": "garrison inside building", "sakla": "garrison shelter hide", "mimari": "architecture gateway",
    "otomatik": "automatic auto", "ekim": "reseed farm", "ekil": "reseed farm", "tarla": "farm field",
    "tuken": "exhausted farm field", "oldur": "kill delete population", "pasif": "passive stance", "agresif": "aggressive stance",
    # the AI Commander itself (rule_ai_commander)
    "karar": "decision decide laya", "model": "model llm laya", "yapay": "ai commander", "zeka": "ai commander",
    "komutan": "ai commander", "kimsin": "ai commander laya", "danisman": "ai commander advisor",
}
# A short stem would swallow unrelated words by prefix ("at" -> "atla"); those only match the whole word or
# the word plus a plural/case suffix ("taslar", "taslari", "evde").
_SUFFIX = {"lar", "ler", "i", "si", "lari", "leri", "in", "un", "da", "de", "dan", "den", "a", "e", "ni", "ini", "u"}
_EXACT_ONLY = {"ev", "el", "ok", "av", "tas", "sur", "ana", "kur", "yap", "yen", "geli", "alan", "uret", "sok", "gir", "don", "alim"}
# Common words that are also one word of a game name ("Düzenli Ordu", "Yüksek Fırın"): never expanded on their own
# (the KB doc titles still hold the full Turkish name, so the exact name is found by BM25 anyway).
_NAME_STOP = {"ordu", "piyade", "yuksek", "kalin", "cift", "kollu", "deri", "duzenli", "celik", "kaya", "part", "yaban",
              "korkunc", "ikmal", "hatlari", "altin", "demir", "ates", "ucuz", "buyuk", "kucuk", "agir", "safkan",
              "ejderha"}  # "ejderha" alone is a dragon, not the Dragoon (entities._NOT_ALONE)


def _name_stems() -> dict[str, str]:
    """Folded word of a Turkish game name (UiNames.cs + aliases, rag.names_tr) -> the English name and id of that
    unit / building / tech, for every word (4+ letters) that belongs to exactly one name ("demirhane" -> blacksmith,
    "ocagi" -> archery range, "tuyleme" -> fletching). Generated, so a renamed UI entry needs no edit here."""
    from rag.names_tr import ALIASES, game_names, ui_names
    english = game_names()
    owners: dict[str, set[str]] = {}
    names = ui_names()
    for i in english:
        for n in (names.get(i, ""), *ALIASES.get(i, ())):
            for w in re.findall(r"[a-z]+", fold(n)):
                owners.setdefault(w, set()).add(i)
    out = {}
    for w, ids in owners.items():
        if len(ids) != 1 or len(w) < 4 or w in STEMS or w in _NAME_STOP:
            continue
        # an inflected form of another name's word ("süvarisi" of "Ejderha Süvarisi" vs the unit "Süvari") would
        # map that other thing's questions here: skip it
        if any(o != w and owners[o] != ids and (w.startswith(o) or o.startswith(w)) and abs(len(w) - len(o)) <= 3
               for o in owners if len(o) >= 4):
            continue
        out[w] = english[next(iter(ids))].lower()  # the English name only: "dragoon", not "horse rifleman"
    return out




def fold(word: str) -> str:
    return word.replace("İ", "i").replace("I", "ı").lower().translate(_FOLD)


STEMS.update(_name_stems())
_BY_LEN = sorted(STEMS, key=len, reverse=True)

# everyday words that a short stem would swallow ("yeni" = new, not "yen" = beat; "ana" = main only as an adjective)
_NOT_TERMS = {"kararsiz", "kararsizim", "yeni", "yeniden", "yenilik", "yenisi", "anaya", "kuran", "toplam", "toplamda",
             "sistem", "sistemi", "sistemde", "sisteme", "sistemin", "sistemler"}  # system, not "sis" (fog)


def _lookup(word: str) -> str:
    if word in _NOT_TERMS:
        return ""
    for stem in _BY_LEN:
        if word == stem or (word.startswith(stem) and (word[len(stem):] in _SUFFIX if stem in _EXACT_ONLY
                                                       else len(stem) >= 3)):
            return STEMS[stem]
    return ""


def expand(query: str) -> str:
    """English game terms for the Turkish words in `query` ("" when none match, e.g. an English question)."""
    out = [t for w in _WORD.findall(query) if (t := _lookup(fold(w)))]
    return " ".join(out)
