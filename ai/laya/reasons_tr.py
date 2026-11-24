"""Turkish user-facing reasons for Laya's head choices, rendered at response time from the CURRENT state.

The move book stores free-form (rule templates or LLM, mostly English) reasons; they stay untouched on disk and are
only used for kNN voting. What the player sees is built here from the chosen option + the snapshot context.
"""
from __future__ import annotations

from typing import Any

RES_TR = {"food": "yemek", "wood": "odun", "gold": "altın", "stone": "taş"}

_STATIC = {
    "TRAIN_VILLAGER": "Ekonomiyi büyütmek için köylü üret.",
    "TRAIN_ARCHER": "Ordu için okçu üret.",
    "TRAIN_SOLDIER": "Savunma ve baskı için askerî birlik üret.",
    "BUILD_HOUSE": "Nüfus sınırı doldu; ev inşa et.",
    "BUILD_TOWER": "Bölgeyi güçlendirmek için gözetleme kulesi inşa et.",
    "NONE": "Şimdilik üretime gerek yok.",
    "BUILD": "Yarım kalan inşaata yardım et.",
    "FLEE_TO_BASE": "Düşman üsde güçlü; işçileri Şehir Merkezi'ne sığdır.",
    "ATTACK": "Üstünlük sende; düşmana baskı yap.",
    "DEFEND_BASE": "Üssü savun.",
    "RETREAT": "Ordu zayıf; üsse geri çekil.",
    "SCOUT": "Düşmanı bulmak için keşfe çık.",
    "HOLD": "Belirgin bir üstünlük yok; mevzide bekle.",
}


def reason_tr(head: str, option: str | None, ctx: Any) -> str:
    """Turkish one-liner for `option` chosen on `head` given the Ctx (state read only)."""
    if not option:
        return "Uygun seçenek yok."
    sem = ctx.sem
    ratio = sem.get("army_ratio")
    res = (ctx.snap.get("resources") or {})
    if option.startswith("GATHER_"):
        k = option[7:].lower()
        return f"{RES_TR.get(k, k).capitalize()} elde {res.get(k, 0)}; boştaki işçileri {RES_TR.get(k, k)} toplamaya yönlendir."
    if option == "TRAIN_VILLAGER" and sem.get("phase") == "ENEMY_ARMY_DESTROYED":
        return f"Düşman ordusu yok edildi ({ratio}); askerî üretme, ekonomiyi büyüt."
    if option in ("TRAIN_ARCHER", "TRAIN_SOLDIER") and sem.get("phase") == "UNDER_ATTACK":
        return f"Üs saldırı altında ({ratio}); savunmacı üret."
    if option == "TRAIN_VILLAGER" and ctx.workers < 18:
        return f"Sadece {ctx.workers} işçi var; ekonomiyi büyüt, köylü üret."
    if option == "ATTACK" and sem.get("phase") in ("ENEMY_ARMY_DESTROYED", "ARMY_ADVANTAGE"):
        return f"Düşman ordusu {'yok edildi' if sem['phase'] == 'ENEMY_ARMY_DESTROYED' else 'geride'} ({ratio}); avantajı kullan."
    if option == "DEFEND_BASE" and sem.get("phase") == "UNDER_ATTACK":
        return f"Üs saldırı altında ({ratio}); savunmaya geç."
    if option == "RETREAT":
        return f"Ordu zayıf ({ratio}); üsse geri çekil."
    return _STATIC.get(option, option)
