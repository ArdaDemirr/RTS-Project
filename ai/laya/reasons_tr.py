"""Turkish user-facing reasons for Laya's head choices, rendered at response time from the CURRENT state.

The move book stores free-form (rule templates or LLM, mostly English) reasons; they stay untouched on disk and are
only used for kNN voting. What the player sees is built here from the chosen option + the snapshot context.
"""
from __future__ import annotations

from typing import Any

RES_TR = {"food": "yemek", "wood": "odun", "gold": "altın", "stone": "taş"}
# unit names as in the game UI (agent/rules.py TR_NAME) + their dative ("-e karşı") form
UNIT_TR = {"worker": "işçi", "spearman": "mızraklı", "archer": "okçu", "cavalry": "süvari", "swordsman": "kılıçlı",
           "knight": "şövalye", "rifleman": "tüfekçi", "horse_archer": "atlı okçu", "horse_rifleman": "ejderha süvarisi"}
UNIT_TR_DAT = {"worker": "işçiye", "spearman": "mızraklıya", "archer": "okçuya", "cavalry": "süvariye",
               "swordsman": "kılıçlıya", "knight": "şövalyeye", "rifleman": "tüfekçiye", "horse_archer": "atlı okçuya",
               "horse_rifleman": "ejderha süvarisine"}


def unit_tr(u: str | None) -> str:
    return UNIT_TR.get(u or "", (u or "birlik").replace("_", " "))


def enemy_dative(units: dict[str, int]) -> str:
    """{"archer": 4, "spearman": 2} -> "4 okçu ve 2 mızraklıya" (only the last name takes the dative)."""
    items = list(units.items())[:3]
    if not items:
        return "düşmana"
    head = [f"{n} {unit_tr(u)}" for u, n in items[:-1]]
    u, n = items[-1]
    last = f"{n} {UNIT_TR_DAT.get(u, unit_tr(u) + 'e')}"
    return (", ".join(head) + " ve " + last) if head else last


def enemy_text(units: dict[str, int]) -> str:
    return ", ".join(f"{n} {unit_tr(u)}" for u, n in list(units.items())[:3]) or "düşman ordusu"


def _cost_tr(cost: dict[str, int]) -> str:
    return ", ".join(f"{c} {RES_TR.get(r, r)}" for r, c in cost.items() if c > 0)


def _pop_blocked(unit: str, ctx: Any) -> bool:
    """True when the unit is paid for but the population cap leaves no room for it (not a resource shortage)."""
    from .heads import affordable, pop_fits
    return affordable(unit, ctx.res) > 0 and pop_fits(unit, ctx) == 0


def _pop_full_reason(units: dict[str, int], want: str, ctx: Any) -> str:
    from .heads import unit_cost
    pop = ctx.snap.get("population") or {}
    return (f"{enemy_dative(units)} karşı {unit_tr(want)} gerekir ama nüfus sınırı dolu "
            f"({pop.get('current', 0)}/{pop.get('cap', 0)}); ev inşa et ({_cost_tr(unit_cost('house'))}).")


def threat_reason(head: str, option: str | None, ctx: Any) -> str | None:
    """Turkish reason under a visible threat at / next to the base (None: no threat, use the normal text)."""
    from .heads import COUNTER_MIN, _train_unit, missing_resource, res_after_production, threat_target_unit, unit_cost
    t = ctx.sem.get("threat")
    if not t or not option:
        return None
    units, ratio = t["units"], ctx.sem.get("army_ratio")
    where = "üste" if t.get("at_base") else "üssün yakınında"
    res = ctx.snap.get("resources") or {}
    if head == "production":
        if option in ("TRAIN_ARCHER", "TRAIN_SOLDIER"):
            from .heads import counter_score, to_action
            a = to_action(head, option, ctx) or {}
            u, n = a.get("unit_type") or _train_unit(option, ctx), a.get("count", 1)
            if counter_score(u, units) >= COUNTER_MIN:
                return f"{enemy_dative(units)} karşı {n} {unit_tr(u)} üret; {unit_tr(u)} bunlara karşı güçlü."
            return f"{enemy_dative(units)} karşı daha iyi birlik yok; savunma için {n} {unit_tr(u)} üret."
        want = threat_target_unit(ctx)
        if want and option in ("BUILD_TOWER", "NONE") and _pop_blocked(want, ctx):
            return _pop_full_reason(units, want, ctx)
        if want and option in ("BUILD_TOWER", "NONE"):
            r = missing_resource(want, ctx)
            short = f"{RES_TR.get(r, r)} yetmiyor (elde {res.get(r, 0)})" if r else "kaynak yetmiyor"
            tail = "; şimdilik gözetleme kulesi inşa et." if option == "BUILD_TOWER" else "; önce kaynak topla."
            return f"{enemy_dative(units)} karşı {unit_tr(want)} gerekir ({_cost_tr(unit_cost(want))}) ama {short}{tail}"
        if option == "BUILD_TOWER":
            return f"{enemy_text(units)} {where}; askerî birlik üretilemiyor, gözetleme kulesi inşa et."
        if option == "NONE":
            return f"{enemy_text(units)} {where}; şu an üretilebilecek savunmacı yok."
        return None
    if head == "workers":
        if option == "FLEE_TO_BASE":
            return f"{enemy_text(units)} üste ve ordu zayıf ({ratio}); işçileri Şehir Merkezi'ne sığdır."
        if option.startswith("GATHER_"):
            k = option[7:].lower()
            want = threat_target_unit(ctx)
            if want and _pop_blocked(want, ctx):
                return f"Nüfus sınırı dolu; ev kurulana kadar işçiler {RES_TR.get(k, k)} toplasın."
            if want and k in unit_cost(want):
                left = res_after_production(ctx).get(k, 0)
                trained = ctx.sem.get("threat") and left != int(res.get(k, 0) or 0)
                have = f"üretimden sonra {left} kalır" if trained else f"elde {left}"
                return f"{unit_tr(want).capitalize()} için {RES_TR.get(k, k)} gerekli ({have}); işçiler {RES_TR.get(k, k)} toplasın."
        return None
    if head == "army":
        if option == "DEFEND_BASE":
            return f"{enemy_text(units)} {where} ({ratio}); ordunla üssü savun."
        if option == "HOLD":
            return f"{enemy_text(units)} {where}; savunacak ordu yok, önce birlik üret."
    return None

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
    t = threat_reason(head, option, ctx)
    if t:
        return t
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
