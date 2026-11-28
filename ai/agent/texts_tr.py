"""Turkish versions of the English warning / reason strings the agent and Laya produce (shown in the Unity panel).

The English originals stay the internal form (logs, tests, LLM prompts); the gateway and Laya translate them when the
question is Turkish. Unknown strings pass through unchanged."""
from __future__ import annotations

import re

_RES = {"food": "yemek", "wood": "odun", "gold": "altın", "stone": "taş"}
_REASONS: list[tuple[str, str]] = [
    (r"not possible in the current game state", "şu anki oyun durumunda mümkün değil"),
    (r"enemy army destroyed \(army (?P<r>[^)]*)\); press the advantage instead",
     "düşman ordusu yok edildi (ordu {r}); avantajı kullan"),
    (r"no enemy army left to hide from", "saklanılacak düşman ordusu kalmadı"),
    (r"no enemy army left; press the advantage instead", "düşman ordusu kalmadı; avantajı kullan"),
    (r"base is under attack; defend first", "üs saldırı altında; önce savun"),
    (r"own army is stronger \((?P<r>[^)]*)\); no need to hide", "kendi ordun daha güçlü ({r}); saklanmaya gerek yok"),
    (r"no threat seen; expand instead", "tehdit görünmüyor; bunun yerine genişle"),
    (r"no army advantage yet; build the economy first", "henüz ordu üstünlüğü yok; önce ekonomiyi kur"),
    (r"enemy army strength is 0 \(phase (?P<p>\w+)\); no military production",
     "düşman ordu gücü 0 (faz {p}); askerî üretim gerekmiyor"),
    (r"workers flee only when the base is under attack", "işçiler yalnızca üs saldırı altındayken kaçar"),
    (r"enemy army destroyed; no reason to retreat", "düşman ordusu yok edildi; geri çekilmeye gerek yok"),
    (r"(?:unit|building|tech) '(?P<x>[^']*)' does not exist", "'{x}' Emberfront'ta yok"),
    (r"unknown (?:unit|resource|zone|building|tech) '(?P<x>[^']*)'", "'{x}' Emberfront'ta yok"),
    (r"population is full, build a house first", "nüfus dolu, önce ev gerekiyor"),
    (r"needs a finished (?P<x>.+)", "önce bitmiş bir {x} gerekiyor"),
    (r"needs age (?P<a>\d+) \(now (?P<n>\d+)\)", "Çağ {a} gerekiyor (şu an Çağ {n})"),
    (r"requires (?P<x>.+)", "önce {x} gerekiyor"),
    (r"no worker to build it", "inşa edecek işçi yok"),
    (r"already researched or in progress", "zaten araştırıldı ya da araştırılıyor"),
    (r"no finished (?P<x>.+)", "bitmiş bir {x} yok"),
    (r"no own (?P<x>.+) units", "hiç {x} birimi yok"),
    (r"no workers", "işçi yok"),
    (r"nothing under construction", "yapımı süren bina yok"),
    (r"no unit to scout", "keşfe gidecek birim yok"),
]
_WARNINGS: list[tuple[str, str]] = [
    (r"Game tools are unavailable; confidence is limited\.", "Oyun araçlarına ulaşılamadı; güven sınırlı."),
    (r"Groq tool rounds capped at (?P<n>\d+); answer forced\.", "Araç turları {n} ile sınırlandı; yanıt zorlandı."),
    (r"Tool step limit reached \((?P<n>\d+)\); answer forced\.", "Araç adımı sınırına ulaşıldı ({n}); yanıt zorlandı."),
    (r"Repair turn for actions with a missing field \((?P<x>.*)\)\.", "Eksik alanlı eylemler için onarım turu ({x})."),
    (r"The model did not return a valid ActionPlan \((?P<x>.*)\); showing an empty plan\.",
     "Model geçerli bir plan döndürmedi ({x}); boş plan gösteriliyor."),
    (r"Summary replaced: it recommended an action the game rules reject\.",
     "Özet değiştirildi: oyun kurallarının reddettiği bir eylemi öneriyordu."),
    (r"Removed text copied from the system prompt\.", "Sistem isteminden kopyalanan metin silindi."),
    (r"Cost corrected from game data: (?P<x>.*)\.", "Maliyet oyun verisinden düzeltildi: {x}."),
    (r"Some game data could not be read \((?P<x>.*)\); confidence is limited\.",
     "Bazı oyun verileri okunamadı ({x}); güven sınırlı."),
    (r"No live game data was used; confidence is limited\.", "Canlı oyun verisi kullanılmadı; güven sınırlı."),
    (r"Plan cites sources that were not retrieved \((?P<x>.*)\); confidence is limited\.",
     "Plan getirilmemiş kaynaklara atıf yapıyor ({x}); güven sınırlı."),
    (r"Summary repeated the question; replaced by the answer\.", "Özet soruyu tekrar ediyordu; yanıtla değiştirildi."),
    (r"Enemy numbers not in the visible snapshot: (?P<x>.*); corrected to the visible counts\.",
     "Düşman sayıları görünen durumda yok: {x}; görünen sayılara düzeltildi."),
    (r"Adjusted (?P<t>\w+) count (?P<n>\d+) -> (?P<k>\d+): limited by (?P<w>population|resources)",
     "{t} sayısı {n} yerine {k} yapıldı: {w} sınırı"),
    (r"Snapshot is (?P<s>\d+) s old; confidence is lowered\.", "Anlık görüntü {s} sn eski; güven düşürüldü."),
    (r"Snapshot match_id differs from request match_id; using the request match_id\.",
     "Anlık görüntünün match_id değeri istekteki ile farklı; istekteki match_id kullanıldı."),
    (r"Request refused: asks for hidden information or tries to override rules",
     "İstek reddedildi: gizli bilgi istiyor ya da kuralları değiştirmeye çalışıyor."),
    (r"Off-topic question: answered without the LLM", "Konu dışı soru: LLM kullanılmadan yanıtlandı."),
]
_COMPILED_R = [(re.compile(p + r"$"), t) for p, t in _REASONS]
_COMPILED_W = [(re.compile(p + r"$", re.S), t) for p, t in _WARNINGS]
_PHASE = re.compile(r"^(?P<body>.*) \(phase (?P<p>\w+)\)$")
_AGE_STEPS = re.compile(r"needs age (?P<a>\d+) \(now (?P<n>\d+); research (?P<s>.+) first\)$")
_ROMAN = {"1": "I", "2": "II", "3": "III", "4": "IV"}
_SHORT = re.compile(r"needs (?P<c>\d+) (?P<r>food|wood|gold|stone), you have (?P<h>\d+)")


def tr_reason(text: str) -> str:
    """Turkish form of a mask / rule reason ("base is under attack; defend first (phase UNDER_ATTACK)")."""
    if not text:
        return text
    m = _PHASE.match(text)
    if m:
        return f"{tr_reason(m.group('body'))} (faz {m.group('p')})"
    if text.startswith("not enough resources: "):
        parts = [_SHORT.sub(lambda x: f"{x['c']} {_RES[x['r']]} gerekiyor, elde {x['h']}", p)
                 for p in re.split(r", (?=needs )", text[len("not enough resources: "):])]
        return "kaynak yetmiyor: " + ", ".join(parts)
    m = _AGE_STEPS.match(text)
    if m:  # "needs age 4 (now 1; research age_2, then age_3, then age_4 first)" (agent.rules)
        steps = re.sub(r"age_(\d)", lambda x: "Çağ " + _ROMAN.get(x.group(1), x.group(1)), m.group("s"))
        return f"Çağ {m.group('a')} gerekiyor (şu an Çağ {m.group('n')}; önce {steps.replace(', then ', ', sonra ')} araştır)"
    for rx, tpl in _COMPILED_R:
        m = rx.match(text)
        if m:
            return tpl.format(**m.groupdict())
    return text


def tr_warning(text: str) -> str:
    m = re.match(r"Dropped (?P<t>\w+) action: (?P<b>.*)$", text, re.S)
    if m:
        return f"{m.group('t')} eylemi çıkarıldı: {tr_reason(m.group('b'))}"
    for rx, tpl in _COMPILED_W:
        m = rx.match(text)
        if m:
            g = m.groupdict()
            if g.get("w") in ("population", "resources"):
                g["w"] = "nüfus" if g["w"] == "population" else "kaynak"
            return tpl.format(**g)
    return text


def tr_warnings(items: list[str], turkish: bool) -> list[str]:
    return [tr_warning(w) for w in items] if turkish else list(items)
