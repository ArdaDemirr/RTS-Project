"""Order-like questions that name a unit, building, tech or resource Emberfront does not have.

llama3.1 tends to map such a request onto the nearest real thing ("uzay limanı" -> windmill, "petrol" -> food) and
answer as if it were possible. The known names come from GameData (ids and display names of units, buildings, techs,
the four resources), the Turkish names in rules.TR_NAME and the Turkish game-term stems of rag/turkish.py; nothing
here lists out-of-game words. Only the object of an order verb is checked ("3 ejderha üret", "uzay limanı inşa et",
"petrol topla", "build a spaceport"), so questions about mechanics (fog of war, stances, ages) are never flagged.
"""
from __future__ import annotations

import re
from functools import lru_cache

from rag.turkish import STEMS, fold

from .rules import TR_ALIASES, TR_NAME, tables

RESOURCE_WORDS = {"food", "wood", "gold", "stone", "yemek", "odun", "altin", "tas", "gida", "yiyecek", "kaynak",
                  "resource", "resources"}
GENERIC = {  # category words that are never a specific thing ("asker üret", "bina kur", "kaynak topla")
    "unit": {"asker", "birim", "birlik", "soldier", "unit", "troop", "villager", "military", "koylu", "savasci"},
    "building": {"bina", "yapi", "building", "structure"},
    "tech": {"teknoloji", "tech", "technology", "upgrade", "yukseltme", "gelistirme", "cag", "age"},
    "resource": set(RESOURCE_WORDS),
}
# Order verbs: folded Turkish verb stem -> category of its object. A word is that verb only when it is the whole stem
# plus a verb suffix (imperative, optative, conditional, necessitative, aorist, progressive, future, past, infinitive,
# passive), never a substring: "insan" is not "inşa", "toplam" is not "topla", "yapı" (building) is not "yap".
# "any" = a unit or a building ("3 mancınık yap"); "move" = an order with a place or target, not a thing to create.
ORDER_STEMS = {
    "uret": "unit", "egit": "unit", "bas": "unit", "cikar": "unit", "cikart": "unit", "yetistir": "unit",
    "hazirla": "unit", "kur": "building", "insa": "building", "yap": "any", "arastir": "tech", "gelistir": "tech",
    "yukselt": "tech", "topla": "resource", "saldir": "move", "gonder": "move", "yolla": "move", "savun": "move",
    "kesfet": "move",
}
_VERB_SUFFIX = re.compile(  # "y" = buffer consonant after a vowel stem ("toplayalım", "hazırlayın")
    r"y?(?:[iu]n(?:[iu]z)?|s[iu]n(?:lar|ler)?|sene|sana|[ae]y[iu]m|[ae]l[iu]m|[ae]y[iu]n|s[ae]m|s[ae]n(?:[iu]z)?|s[ae]k"
    r"|m[ae]l[iu]\w*|[aeiu]?r|[aeiu]?r(?:s[iu]n|[iu]m|[iu]z)|[ae]b[iu]l\w*|[iu]?yor\w*|[ae]?c[ae]k\w*|y[ae]c[ae]k\w*"
    r"|[dt][iu](?:m|k|n|n[iu]z)|m[ae]k\w*|m[ae]y[ae]|[iu]l(?:s[iu]n|m[ae]l[iu]\w*|[iu]r|d[iu]|[ae]c[ae]k|[ae]b[iu]l\w*))?")
_BY_LEN = sorted(ORDER_STEMS, key=len, reverse=True)
_EN_VERBS = {"train": "unit", "recruit": "unit", "produce": "unit", "spawn": "unit", "build": "building",
             "construct": "building", "research": "tech", "gather": "resource", "collect": "resource", "mine": "resource",
             "make": "any", "create": "any", "attack": "move", "send": "move", "move": "move", "scout": "move",
             "defend": "move", "raid": "move"}
_EN_WH = {"what", "which", "how", "where", "when", "why", "whether", "whatever"}
_QUANTITY_TR = {"iki", "uc", "dort", "bes", "alti", "yedi", "sekiz", "dokuz", "on", "yirmi", "otuz", "elli", "yuz", "bin",
                "tane", "adet", "birkac", "kac"}


def verb_kind(word: str, next_word: str = "") -> str | None:
    """Category of the order verb `word` (any case, Turkish or ASCII letters), or None if it is not one.
    "inşa" counts only with "et/edin/edelim ..." after it (or alone), never as part of another word."""
    f = fold(word)
    if f in _EN_VERBS:
        return _EN_VERBS[f]
    for stem in _BY_LEN:
        if not f.startswith(stem):
            continue
        rest = f[len(stem):]
        if stem == "insa":
            if rest in ("", "a") and (not next_word or re.match(r"(et|ed|eder|ettir)", fold(next_word))):
                return "building"
            return None
        if _VERB_SUFFIX.fullmatch(rest):
            return ORDER_STEMS[stem]
    return None


_AMBIGUOUS = ("cikar", "cikart")  # "çıkar" also means "draw up / take out" ("program çıkar", "plan çıkar")


def _is_order_here(words: list[str], i: int) -> bool:
    """An order needs a game object (unit, building, tech, resource) before the verb. Only the ambiguous verbs
    ("çıkar") are checked: "iki okçu çıkar" is an order, "bana bir program çıkar" is not."""
    if not fold(words[i]).startswith(_AMBIGUOUS):
        return True
    return any(_known_anywhere(w) for w in words[max(0, i - 4):i] if not _skip(w, True))


def order_verbs(question: str) -> list[tuple[str, str]]:
    """[(verb as written, kind)] for every order verb in the question ("3 okçu bas" -> [("bas", "unit")])."""
    words = _WORD.findall(question or "")
    out = []
    for i, w in enumerate(words):
        k = verb_kind(w, words[i + 1] if i + 1 < len(words) else "")
        if k and _is_order_here(words, i):
            out.append((w, k))
    return out


def is_order(question: str) -> bool:
    """The question contains an order verb (build, train, research, gather, attack ...), in any person or mood."""
    return bool(order_verbs(question))


_SKIP = {"bir", "iki", "uc", "dort", "bes", "alti", "yedi", "sekiz", "dokuz", "on", "yuz", "bin", "tane", "adet",
         "daha", "yeni", "hemen", "simdi", "lutfen", "biraz", "birkac", "cok", "fazla", "a", "an", "the", "some",
         "more", "few", "many", "new", "another", "me", "us", "my", "of", "please", "sey", "seyler", "bisey", "one", "two", "three", "four",
         "five", "six", "seven", "eight", "nine", "ten", "twenty", "hundred", "extra", "additional", "next", "now",
         "first", "then", "here", "there", "today", "quickly", "fast", "later", "again", "instead", "too", "asap"}
_STOP_TR = {"mi", "mu", "mı", "mü", "ve", "veya", "ya", "da", "de", "ile", "icin", "bana", "bize", "benim", "sonra",
            "once", "ne", "nasil", "neden", "hangi", "kac", "nereye", "nerede"}
_ZONE_TR = ("kuzey", "guney", "dogu", "bati", "merkez", "orta")
_COMPOUND = re.compile(r"(?<![lcç])(si|su|i|u|ı|ü)$")  # possessive of a compound noun; not -lı (adjective) or -cı (agent)
_KIND_TR = {"unit": "birim", "building": "bina", "tech": "teknoloji", "resource": "kaynak", "any": "birim ya da bina"}
_KIND_EN = {"any": "unit or building"}
_WORD = re.compile(r"[^\W_]+(?:'[^\W_]+)?", re.UNICODE)


# a word of a Turkish compound name that alone names nothing in the game ("ejderha süvarisi" is the Dragoon,
# "ejderha" alone is a dragon): known only together with the rest of the name
_NOT_ALONE = {"ejderha"}


@lru_cache(maxsize=1)
def _phrases() -> tuple[tuple[str, str], ...]:
    """(first word, second word) of the folded two-word names (English and Turkish) of units, buildings, techs."""
    units, buildings, techs = tables()
    out = set()
    for table in (units, buildings, techs):
        for i, row in table.items():
            for n in (i.replace("_", " "), row.get("name", ""), TR_NAME.get(i, ""), *TR_ALIASES.get(i, ())):
                parts = fold(n.replace("-", " ")).split()
                if len(parts) == 2:
                    out.add((parts[0], parts[1]))
    return tuple(sorted(out))


def _known_phrase(mod: str, head: str) -> bool:
    """`mod head` is a two-word game name, the second word maybe with a Turkish suffix ("ejderha süvarisini")."""
    m, h = fold(mod), fold(head)
    return any(a == m and h.startswith(b[:max(3, len(b) - 2)]) for a, b in _phrases())


@lru_cache(maxsize=1)
def vocabulary() -> dict[str, set[str]]:
    units, buildings, techs = tables()
    out = {k: set(v) for k, v in GENERIC.items()}

    def add(kind: str, text: str) -> None:
        for w in re.findall(r"[^\W_]+", fold(text)):
            out[kind].add(w)

    for kind, table in (("unit", units), ("building", buildings), ("tech", techs)):
        for i, row in table.items():
            add(kind, i.replace("_", " "))
            add(kind, row.get("name", ""))
            for tr_name in (TR_NAME.get(i), *TR_ALIASES.get(i, ())):
                if tr_name:
                    add(kind, " ".join(w for w in tr_name.split() if fold(w) not in _NOT_ALONE))
    by_word = {k: set(v) for k, v in out.items()}
    for stem, terms in STEMS.items():  # Turkish stems whose English terms name something of that kind
        t = set(terms.split())
        for kind in ("unit", "building", "tech"):
            if t & by_word[kind] - GENERIC[kind]:
                out[kind].add(stem)
        if t & RESOURCE_WORDS:
            out["resource"].add(stem)
    return out


@lru_cache(maxsize=1)
def exact_only_words() -> frozenset[str]:
    """Short (< 4 letters) tokens that come only from the English GameData ids / names ("man" and "saw" of "Two-Man
    Saw", "log" of "Log Flume"). Prefix matching is for Turkish suffixes (okçuları, kışlada); for these English
    fragments it would swallow unrelated words ("mancınık", "manzara", "logo"), so they match only as a whole word."""
    units, buildings, techs = tables()
    english = set()
    for table in (units, buildings, techs):
        for i, row in table.items():
            english |= set(re.findall(r"[^\W_]+", fold(f"{i.replace('_', ' ')} {row.get('name', '')}")))
    turkish = set().union(*GENERIC.values(), STEMS)
    for i in TR_NAME:
        turkish |= set(re.findall(r"[^\W_]+", fold(TR_NAME[i])))
    for names in TR_ALIASES.values():
        for n in names:
            turkish |= set(re.findall(r"[^\W_]+", fold(n)))
    return frozenset(w for w in english - turkish if len(w) < 4 and not w.isdigit())


def vocab_matches(w: str, v: str) -> bool:
    """`w` (folded) names the vocabulary word `v`: the whole word, an English plural, or (Turkish suffixes) a prefix."""
    if w == v or w.rstrip("s") == v:
        return True
    if v in exact_only_words():
        return w.split("'")[0] == v
    return (len(v) >= 3 and w.startswith(v)) or (len(v) == 2 and w.startswith(v) and len(w) <= 5)


def _known(word: str, kind: str) -> bool:
    w = fold(word)
    forms = {w, re.sub(r"men$", "man", w)}  # "spearmen" -> "spearman", but "değirmen" stays itself too
    vocab = vocabulary()
    kinds = ("unit", "building") if kind == "any" else (kind,)
    return any(vocab_matches(f, v) for f in forms for k in kinds for v in vocab[k])


def _known_anywhere(word: str) -> bool:
    return any(_known(word, k) for k in ("unit", "building", "tech", "resource"))


_PRONOUN = ("hangi", "bun", "sun", "onu", "onl", "kim", "nere", "kac", "ne")
_VERB_END = re.compile(r"(yor\w*|mal[ıi]\w*|ay[ıi]m|ey[ıi]m|ab[ıi]l\w*|eb[ıi]l\w*|m[ıi]y[ıi]m|ac[ae]k\w*)$")


_SKIP_EN_ONLY = {"a", "an", "the", "me", "us", "my", "of", "on"}  # English fillers that are Turkish words ("üs", "on")


def _skip(word: str, turkish: bool = False) -> bool:
    f = fold(word)
    if turkish and f in _SKIP_EN_ONLY:
        return False
    return f.isdigit() or f in _SKIP or any(f.startswith(z) for z in _ZONE_TR)


def _game_word(word: str) -> bool:
    """A game concept that is not a thing to build or train ("saldırı", "keşif", "plan"): the object of a light verb."""
    from .router import _GAME_WORDS
    f = fold(word)
    return any(f.startswith(s) for s in (*_GAME_WORDS, *STEMS) if len(s) >= 4)


def _not_a_noun(word: str) -> bool:
    """Question words, pronouns and conjugated verbs are never the object of an order ("hangisini üreteyim")."""
    f = fold(word)
    return f in _STOP_TR or f.startswith(_PRONOUN) and len(f) <= 9 or bool(_VERB_END.search(f))


def unknown_entities(question: str) -> list[tuple[str, str]]:
    """[(kind, phrase)] for the object of an order verb that is not a unit/building/tech/resource of Emberfront.
    kind is unit | building | tech | resource | any (the generic "yap"/"make": a unit or a building)."""
    words = _WORD.findall(question or "")
    folded = [fold(w) for w in words]
    found: list[tuple[str, str]] = []
    named = _named_words(question or "")
    for i, f in enumerate(folded):
        kind = verb_kind(words[i], words[i + 1] if i + 1 < len(words) else "")
        if kind is None or kind == "move" or not _is_order_here(words, i):
            continue
        if f in _EN_VERBS:
            if any(w in _EN_WH for w in folded[max(0, i - 6):i]):
                continue  # "what should I build next": a question about the object, not an order naming one
            phrase = _en_object(words, folded, i, kind)
        elif i > 0:
            if kind == "any" and not _counted(folded, i):
                continue  # "saldırı yap", "keşif yap": a light verb; "3 mancınık yap", "bana ejderha yap": an order
            phrase = _tr_object(words, folded, i, kind)
        else:
            continue
        if phrase and any(fold(w) in named for w in phrase.split()):
            continue  # part of a full game name in any form ("Evleri", "Zırh Delen Okları", "Two-Man Saw'ı")
        if phrase and (kind, phrase) not in found:
            found.append((kind, phrase))
    return found


def _named_words(text: str) -> set[str]:
    """Folded words of the question that lie inside a full unit / building / tech name (canonical id, GameData name,
    Turkish UI name or alias, with Turkish suffixes: rag.names_tr.mentions). Such a word always names a real thing,
    so it can never be the "unknown" object of an order."""
    spans = mentions(text)
    if not spans:
        return set()
    out = set()
    for m in _WORD.finditer(text):
        if any(s <= m.start() < e for s, e, _ in spans):
            out.add(fold(m.group(0)))
    return out


def _counted(folded: list[str], i: int) -> bool:
    """A number or "bana/bize" before a generic "yap": the object is a thing to make."""
    before = folded[max(0, i - 5):i]
    return any(w.isdigit() or w in _QUANTITY_TR for w in before) or any(w in ("bana", "bize") for w in folded[:i])


def _tr_object(words, folded, i, kind) -> str | None:
    j = i - 1
    while j >= 0 and _skip(words[j], True):
        j -= 1
    if j < 0 or _not_a_noun(words[j]):
        return None
    head = words[j]
    if kind == "any" and _game_word(head):
        return None
    mod = words[j - 1] if j > 0 and not _skip(words[j - 1], True) and not _not_a_noun(words[j - 1]) else None
    if mod and _known_phrase(mod, head):
        return None  # "ejderha süvarisi", "okçuluk alanı": a two-word game name
    if _known(head, kind):
        # a compound noun ("demir madeni", "savaş arabası") is only real if its modifier belongs to it too
        if mod and _COMPOUND.search(folded[j]) and not _known(mod, kind) and fold(mod) not in RESOURCE_WORDS \
                and not any(fold(mod).startswith(r) for r in ("altin", "tas", "odun")):
            return f"{mod} {head}"
        return None
    if mod and _COMPOUND.search(folded[j]) and not _known(mod, kind) and fold(mod) not in RESOURCE_WORDS:
        return f"{mod} {head}"  # "savaş arabası": neither word names a unit
    if _known_anywhere(head) or len(fold(head)) < 3:
        return None  # a real game thing used with another verb ("işçi topla"): the validator handles it
    return head


def _en_object(words, folded, i, kind) -> str | None:
    j = i + 1
    while j < len(words) and _skip(words[j]):
        j += 1
    if j >= len(words):
        return None
    k = j
    while k + 1 < len(words) and k - j < 1 and folded[k + 1] not in {"in", "at", "to", "for", "now", "right", "near",
                                                                     "and", "on", "please", "with", "from", "so"}:
        k += 1
    head = words[k]
    if _known(head, kind) or _known_anywhere(head) or len(head) < 3:
        return None
    return " ".join(words[j:k + 1])


_RES_TR = r"(altın|odun|yemeğ|yemek|gıda|taş|kaynak|ekonomi|hazine|para)"
_RES_EN = r"(gold|wood|food|stone|resources?|economy|bank|money)"
_QTY = re.compile(r"\b(kaç|ne kadar|miktar\w*|ne durumda|how much|how many|amount|have|has)\b", re.I)
_ENEMY_ECONOMY = (
    # "düşmanın ... altını", "rakibin ... kaynakları" (genitive owner + possessed resource)
    re.compile(r"\b(düşman|rakib|rakip)\w*?(ın|in|un|ün)\b.{0,30}\b" + _RES_TR + r"\w*(ı|i|u|ü|sı|si|ları|leri)\b", re.I),
    # the enemy is the one who has / stores it: "rakip ne kadar kaynak biriktirmiş", "düşman kaç altın topladı"
    # (not "düşman süvarilerine karşı kaç altın harcamalıyım": that is the player's own gold)
    re.compile(r"\b(düşman|rakip)\w*\s.{0,30}\b" + _RES_TR + r"\w*\s+(\w+\s+)?(var|biriktir|topla|kazan|stok|sahip|elinde)",
               re.I),
    # "the enemy's gold", "how much gold does the enemy have"
    re.compile(r"\b(enemy|opponent)'s\s+(\w+\s+)?" + _RES_EN, re.I),
    re.compile(r"\b" + _RES_EN + r"\b.{0,15}\b(does|do|has|have|did)\s+(the\s+)?(enemy|opponent)\b", re.I),
    re.compile(r"\b(enemy|opponent)\b.{0,15}\b(has|have|got|stored|saved|banked)\b.{0,20}\b" + _RES_EN, re.I),
)
_SAYS_UNKNOWN = re.compile(r"bilinmiyor|bilmiyorum|bilemem|görünmüyor|göremiyorum|görünmez|unknown|not visible|"
                           r"cannot see|can't see|sis perdesi|fog of war", re.I)
ENEMY_ECONOMY_HINT = ("\nNote: the question asks for the enemy's resources or economy. They are never visible (fog of "
                      "war); say that they are unknown and give no number.")


def asks_enemy_economy(question: str) -> bool:
    """The question asks how much the enemy has (resources / economy), which the fog of war never shows."""
    q = question or ""
    return bool(_QTY.search(q)) and any(rx.search(q) for rx in _ENEMY_ECONOMY)


def enemy_economy_sentence(text: str, turkish: bool) -> str:
    """'' if the answer already says it is unknown, else one sentence that does."""
    if _SAYS_UNKNOWN.search(text or ""):
        return ""
    return ("Rakibin kaynakları ve ekonomisi sis perdesi yüzünden görünmez; bunu bilemem." if turkish
            else "The enemy's resources and economy are hidden by the fog of war; I cannot know them.")


def model_hint(found: list[tuple[str, str]]) -> str:
    names = ", ".join(n for _, n in found)
    return (f"\nNote: the order names {names}, which is not a unit, building, tech or resource of Emberfront "
            "(resources are only food, wood, gold, stone). Say first that it does not exist in Emberfront and "
            "suggest no action for it.")


def answer_sentence(found: list[tuple[str, str]], turkish: bool) -> str:
    """One sentence that states it plainly (prepended to the explanation unless the answer already says so)."""
    parts = []
    for kind, name in found:
        if turkish:
            extra = "; kaynaklar sadece yemek, odun, altın ve taş" if kind == "resource" else ""
            parts.append(f"Böyle bir {_KIND_TR[kind]} yok: {name} Emberfront'ta bulunmuyor{extra}.")
        else:
            extra = "; the resources are only food, wood, gold and stone" if kind == "resource" else ""
            parts.append(f"There is no such {_KIND_EN.get(kind, kind)}: {name} does not exist in Emberfront{extra}.")
    return " ".join(parts)


# ---------------------------------------------------------------- enemy numbers in the answer vs. the visible snapshot

_ENEMY_WORD = re.compile(r"^(dusman|rakip|rakib|enemy|enemies|opponent)")
_NUM_WORDS = {"iki": 2, "uc": 3, "dort": 4, "bes": 5, "alti": 6, "yedi": 7, "sekiz": 8, "dokuz": 9, "on": 10,
              "yirmi": 20, "otuz": 30, "two": 2, "three": 3, "four": 4, "five": 5, "six": 6, "seven": 7, "eight": 8,
              "nine": 9, "ten": 10, "twenty": 20, "thirty": 30}
_MILITARY = {"asker", "birim", "birlik", "savasci", "soldier", "unit", "troop", "military", "warrior"}
_WORKERS = {"isci", "koylu", "worker", "villager", "peasant"}
_OWN_SUFFIX = re.compile(r"(im|um|imiz|umuz|lerim|larim)$")


@lru_cache(maxsize=1)
def _unit_words() -> list[tuple[str, str]]:
    """(folded word or prefix, unit id), longest first: ids, English names, Turkish names, Turkish stems."""
    units, _, _ = tables()
    pairs = set()
    for i, row in units.items():
        for name in {i.replace("_", " "), row.get("name", ""), TR_NAME.get(i, "")}:
            if name:
                pairs.add((fold(name), i))
    for stem, terms in STEMS.items():
        for i, row in units.items():
            if row.get("name", "").lower() in terms.split() or i in terms.split():
                pairs.add((stem, i))
    return sorted(pairs, key=lambda p: -len(p[0]))


def _unit_at(tokens: list[str], j: int) -> tuple[str | None, int]:
    """(unit id | "military" | "worker" | None, tokens used) for the unit word starting at tokens[j]."""
    if j >= len(tokens):
        return None, 0
    two = " ".join(tokens[j:j + 2])
    for word, uid in _unit_words():
        if " " in word and two.startswith(word):
            return uid, 2
    w = tokens[j]
    for word, uid in _unit_words():
        if " " not in word and (w == word or w.rstrip("s") == word or (len(word) >= 4 and w.startswith(word))):
            return uid, 1
    if any(w.startswith(g) for g in _MILITARY):
        return "military", 1
    if any(w.startswith(g) for g in _WORKERS):
        return "worker", 1
    return None, 0


def enemy_count_claims(text: str) -> list[tuple[int, str, str]]:
    """[(number, unit id | "military" | "worker", sentence)] for numbers the text states about the enemy army.
    Only sentences that name the enemy; a number about the player's own units or an order ("3 mızrakçı üret",
    "askerlerimi") is not a claim about the enemy."""
    out = []
    for sent in re.split(r"(?<=[.!?;])\s+", text or ""):
        tokens = [fold(w) for w in _WORD.findall(sent)]
        if not any(_ENEMY_WORD.match(t) for t in tokens):
            continue
        for i, t in enumerate(tokens):
            n = int(t) if t.isdigit() else _NUM_WORDS.get(t)
            if n is None or n > 500:
                continue
            j = i + 1
            enemy_named = any(_ENEMY_WORD.match(x) for x in tokens[max(0, i - 3):i])
            while j < len(tokens) and j <= i + 2 and (_ENEMY_WORD.match(tokens[j]) or tokens[j] in ("tane", "adet")):
                enemy_named = enemy_named or bool(_ENEMY_WORD.match(tokens[j]))
                j += 1
            uid, used = _unit_at(tokens, j)
            if uid is None or not enemy_named:
                continue  # only numbers said right after the enemy is named ("düşmanın 8 askeri", "rakipte 5 süvari")
            last = tokens[j + used - 1]
            after = tokens[j + used: j + used + 3]
            if _OWN_SUFFIX.search(last):
                continue  # "3 okçum", "askerlerim"
            if any(verb_kind(a) for a in after):
                continue  # an order for the player's own units: "3 mızrakçı üret", "5 asker gönder"
            out.append((n, uid, sent))
    return out


def wrong_enemy_counts(text: str, snapshot: dict) -> list[tuple[int, str]]:
    """Enemy numbers in the text that no visible count supports (the fog hides everything else)."""
    visible: dict[str, int] = {}
    per_zone: set[int] = set()
    for e in snapshot.get("visible_enemies") or []:
        if e.get("kind", "unit") != "unit":
            continue
        visible[e.get("def_id")] = visible.get(e.get("def_id"), 0) + int(e.get("count", 0))
        per_zone.add(int(e.get("count", 0)))
    military = sum(c for u, c in visible.items() if u != "worker")
    allowed_generic = {military, sum(visible.values()), 0, *per_zone, *visible.values()}
    bad = []
    for n, uid, _ in enemy_count_claims(text):
        if uid == "military":
            ok = n in allowed_generic
        elif uid == "worker":
            ok = n in (visible.get("worker", 0), *per_zone)
        else:
            ok = uid in visible and (n == visible[uid] or n in per_zone)
        if not ok and (n, uid) not in bad:
            bad.append((n, uid))
    return bad


def visible_enemy_sentence(snapshot: dict, turkish: bool) -> str:
    """The visible enemy units, as the only enemy numbers the player (and the AI) can know."""
    parts = []
    for e in snapshot.get("visible_enemies") or []:
        if e.get("kind", "unit") != "unit":
            continue
        name = TR_NAME.get(e.get("def_id"), e.get("def_id")) if turkish else e.get("def_id")
        parts.append(f"{e.get('count', 0)} {name}" + (f" ({e['zone']})" if e.get("zone") else ""))
    if turkish:
        return ("Görünen düşman birimleri: " + ", ".join(parts) + "; bunun dışındaki düşman sayısı sis perdesi "
                "yüzünden bilinemez." if parts else
                "Şu an hiç düşman birimi görünmüyor; düşmanın asker sayısı sis perdesi yüzünden bilinemez.")
    return ("Visible enemy units: " + ", ".join(parts) + "; any other enemy number is hidden by the fog of war."
            if parts else "No enemy unit is visible now; the enemy's army size is hidden by the fog of war.")


def already_said(text: str, found: list[tuple[str, str]]) -> bool:
    low = (text or "").lower()
    return all(re.search(rf"{re.escape(n.lower().split()[-1][:5])}\w*(\s+\S+){{0,2}}?\s+(yok|bulunmuyor|mevcut değil|"
                         r"does not exist)|böyle bir|no such", low) for _, n in found)


# ---------------------------------------------------------------- entity mentions, Turkish glossary, cost check

from rag.names_tr import folded_same_length as _folded_same_length, mentions  # noqa: E402  (shared with rag.search)


GLOSSARY_MAX = 14


def glossary(question: str, kb: list[dict] | None = None, limit: int = GLOSSARY_MAX) -> str:
    """Compact Turkish name list for the things this question and its retrieved rules are about ("Stable=Ahır"), so
    a Turkish answer uses the UI names instead of inventing translations. "" when nothing has a Turkish name."""
    from rag.names_tr import ui_names
    units, buildings, techs = tables()
    english = {i: row.get("name", i) for t in (units, buildings, techs) for i, row in t.items()}
    ids: list[str] = [i for _, _, i in mentions(question)]
    for h in kb or []:
        kind, _, rest = str(h.get("source_id", "")).partition("_")
        if kind in ("unit", "building", "tech") and rest in english:
            ids.append(rest)
    for h in kb or []:
        ids += [i for _, _, i in mentions(str(h.get("text", "")))]
    tr = ui_names()
    pairs = []
    for i in dict.fromkeys(ids):
        if i in tr and tr[i] != english.get(i):
            pairs.append(f"{english[i]}={tr[i]}")
        if len(pairs) >= limit:
            break
    if not pairs:
        return ""
    return ("\nTurkish game names (write exactly these in a Turkish answer; never translate names yourself): "
            + ", ".join(pairs) + ".")


_AMOUNT = re.compile(r"(?<![\d.,])(\d{1,5})\s*(yemek|gida|yiyecek|odun|altin|tas|food|wood|gold|stone)(?![a-z])")
_RES_OF = {"yemek": "food", "gida": "food", "yiyecek": "food", "odun": "wood", "altin": "gold", "tas": "stone",
           "food": "food", "wood": "wood", "gold": "gold", "stone": "stone"}
# a sentence about something other than what a unit / building / tech costs: ability casts, market prices, reseeds,
# what the player has or misses, totals, discounts, what a farm holds ... (numbers there are never checked)
_NOT_COST = re.compile(
    r"(sifa|heal|yetenek|ability|kullanim|cast|takas|trade|ticaret|alis|satis|(?<![a-z])sat|satin|buy|sell|fiyat|price|"
    r"ekim|reseed|yenilen|eksik|kalan|(?<![a-z])elde|elinde|mevcut|missing|(?<![a-z])left|toplam|total|ucuz|"
    r"indir|azal|discount|bonus|tasi|carry|kapasite|(?<![a-z])ver(ir|ilir|en|iyor)|sagla|holds|gives|provides|yields|"
    r"\+|biriktir|depola|tarla|field|daha fazla|(?<![a-z])have|(?<![a-z])var(?![a-z])|kazan|earn|gain|(?<![a-z])per |"
    r"basina|karsilig|degis|cevir|(?<![a-z])al(mak|ir|irsan|irsin|insa|abilir\w*|ip|mali\w*)?(?![a-z])|"
    # repairs, heals, market prices, rates per second / minute: never the build / train / research cost
    r"onar|tamir|repair|iyilestir|tedavi|regen|pazarda|pazardan|market price|at the market|in the market|exchange|"
    r"(?<![a-z])oran|saniye|(?<![a-z])sn(?![a-z])|/\s*s(?![a-z])|per sec|per min|second|"
    r"dakika|minute|(?<![a-z])hiz|(?<![a-z])rate)")
# a tech / upgrade / research word: an amount in that sentence may be the tech's cost even next to a building name
_UPGRADE_WORD = re.compile(r"(yukselt|upgrade|guclendir|arastir|research|gelistir|teknoloji|(?<![a-z])tech(?![a-z])|"
                           r"(?<![a-z])cag(?![a-z])|(?<![a-z])age(?![a-z]))")
# a clause break between the thing and the amount: the amount belongs to another statement
_CLAUSE_BREAK = re.compile(r"(;|(?<![a-z])(ama|fakat|ancak|sonra|ardindan|but|however|then|while|whereas)(?![a-z]))")
_COST_WORD = re.compile(r"(maliyet|mal ol|tutar|kaca|ucret|gerek|ister|harca|(?<![a-z])ode|cost|pay|require|"
                        r"need|lazim|insa|kur|uret|egit|arastir|build|train|research)")


def cost_corrections(text: str, snapshot: dict | None = None) -> list[tuple[int, int, str, str, int]]:
    """[(start, end, id, resource, stated)] for "<n> <resource>" in the text that is stated as the cost of a unit,
    building or tech and is not that GameData cost. Conservative: the amount must follow the thing directly ("Ahır
    175 odun", "Kale (650 taş)") or sit in a sentence that talks about cost, with nothing between that names another
    thing; a count before the name, a sentence about abilities, prices, missing or owned resources, and any amount
    that equals a cost of another thing in the same sentence or a multiple of the right cost are never flagged."""
    units, buildings, techs = tables()
    cost = {i: {k: int(v) for k, v in (row.get("cost") or {}).items()} for t in (units, buildings, techs)
            for i, row in t.items()}
    have = {k: int(v) for k, v in ((snapshot or {}).get("resources") or {}).items() if isinstance(v, (int, float))}
    f = _folded_same_length(text or "")
    out = []
    for sm in re.finditer(r"[^.!?;\n]+", f):
        sent, base = sm.group(0), sm.start()
        if _NOT_COST.search(sent):
            continue
        ments = [(s - base, e - base, i) for s, e, i in mentions(text[base:sm.end()])]
        if not ments:
            continue
        in_sentence = {(r, n) for _, _, i in ments for r, n in cost.get(i, {}).items()}
        amounts = list(_AMOUNT.finditer(sent))
        upgrade_talk = _UPGRADE_WORD.search(sent) is not None or any(i in techs for _, _, i in ments)
        for am in amounts:
            n, r = int(am.group(1)), _RES_OF[am.group(2)]
            before = [m for m in ments if m[1] <= am.start()]
            if not before:
                continue
            s, e, i = before[-1]  # the nearest thing named before the amount
            if upgrade_talk and i not in techs:
                continue  # "Sur ve Güçlendirilmiş Sur yükseltmesi 200 taş": the amount may be the upgrade's cost
            gap = sent[e:am.start()]
            if len(gap) > 45 or not cost.get(i) or _CLAUSE_BREAK.search(gap):
                continue
            adjacent = re.fullmatch(r"[\s:(=,'-]*", gap) is not None
            if not adjacent and not _COST_WORD.search(sent):
                continue
            if re.search(r"(\d+|x)\s*$", sent[max(0, s - 6):s]):
                continue  # "3 mızraklı 180 yemek": a count before the name, the amount is a total
            right = cost[i].get(r)
            if right is None and sum(1 for x in amounts if x.start() > e and _RES_OF[x.group(2)] not in cost[i]) >= 2:
                continue  # "Pazarda 100 taş 100 altın": an exchange of two resources the thing does not cost
            if right == n or (r, n) in in_sentence or have.get(r) == n:
                continue
            if right and n % right == 0 and 2 <= n // right <= 50:
                continue
            out.append((base + am.start(1), base + am.end(1), i, r, n))
    return out


def cost_text(i: str, turkish: bool) -> str:
    units, buildings, techs = tables()
    row = next((t[i] for t in (units, buildings, techs) if i in t), {})
    tr_res = {"food": "yemek", "wood": "odun", "gold": "altın", "stone": "taş"}
    return ", ".join(f"{v} {tr_res[k] if turkish else k}" for k, v in sorted((row.get("cost") or {}).items()))


def fix_cost_numbers(text: str, snapshot: dict | None, turkish: bool) -> tuple[str, list[str], list[tuple[str, str, int]]]:
    """(text with wrong cost numbers replaced where the resource is right, notes for the rest, every correction).
    A wrong number of a resource the thing does cost is swapped in place ("Şövalye 90 yemek 70 altın" -> 80 altın);
    a resource it does not cost at all ("Cami 75 altın") gets a note with the real cost."""
    units, buildings, techs = tables()
    cost = {i: row.get("cost") or {} for t in (units, buildings, techs) for i, row in t.items()}
    notes, fixed = [], []
    for s, e, i, r, n in sorted(cost_corrections(text, snapshot), reverse=True):
        right = cost[i].get(r)
        fixed.append((i, r, n))
        if right is not None:
            text = text[:s] + str(int(right)) + text[e:]
        else:
            name = TR_NAME.get(i, i) if turkish else i
            if turkish:
                name = name[:1].upper() + name[1:]
            notes.append(f"{name} maliyeti: {cost_text(i, True)}" if turkish else f"{name} costs {cost_text(i, False)}")
    return text, list(dict.fromkeys(reversed(notes))), list(reversed(fixed))
