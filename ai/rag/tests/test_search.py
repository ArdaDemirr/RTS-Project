from rag import build_kb, search as S


def ids(q, k=3):
    return [r["source_id"] for r in S.search(q, k)]


def test_iron_weapons_first():
    assert ids("What does Iron Weapons do?")[0] == "tech_iron_weapons"


def test_counters_cavalry():
    top = ids("what counters cavalry")
    assert "unit_spearman" in top or "rule_counters" in top


def test_population():
    top = ids("how do I get more population")
    assert "building_house" in top or "rule_economy" in top


def test_age2_top1():
    assert ids("Age II requirements")[0] == "tech_age_2"


def test_synonyms(monkeypatch):
    monkeypatch.setenv("RAG_MODE", "bm25")  # the synonym map is a BM25 feature (dense ranks "horse" -> Horse Archer)
    assert "unit_spearman" in ids("pikeman")
    # 4-age KB: Cavalry Cuirass and Horse Archer also match "horse"/"cavalry", so Cavalry is in the top 3, not top 2
    assert "unit_cavalry" in ids("horse")


def test_scores_and_shape():
    r = S.search("archer", 5)
    assert len(r) == 5
    assert all(0 <= x["score"] <= 1 and len(x["text"]) <= 600 for x in r)
    assert r[0]["score"] == 1.0


def test_clamp_and_garbage():
    assert len(S.search("archer", 99)) <= 5
    assert len(S.search("archer", 0)) == 1
    assert S.search("") == [] and S.search("???!!") == [] and S.search("zzqxv") == []


def test_deterministic():
    assert S.search("fog of war") == S.search("fog of war")


def test_kb_regeneration_identical(tmp_path):
    """The committed KB equals what build_kb generates from the current GameData. Fails while the committed docs are
    stale (new GameData not regenerated yet): regenerate with `python -m rag.build_kb` once GameData is final."""
    out = tmp_path / "kb"
    build_kb.main(kb_dir=out)
    committed = sorted(p.name for p in build_kb.KB_DIR.glob("*.md"))
    assert committed == sorted(p.name for p in out.glob("*.md"))
    for n in committed:
        assert (build_kb.KB_DIR / n).read_text(encoding="utf-8") == (out / n).read_text(encoding="utf-8")  # git autocrlf may turn LF into CRLF
    assert len(committed) == len(build_kb.build_docs(build_kb.DEFAULT_DATA))
