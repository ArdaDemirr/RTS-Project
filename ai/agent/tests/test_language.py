"""Answer language follows the question (the NEDEN? button sends a Turkish question)."""
from agent.llm.fake import FakeLLM, final_reply
from agent.loop import SYSTEM_PROMPT, language_line, question_language, run_agent
from agent.router import LIVE_STATE

from .helpers import StubTools

WHY_TR = ("Önerdiğin bu planı neden öneriyorsun? Kısaca açıkla. Plan: Mızraklı yetiştir. "
          "Eylemler: TRAIN_UNIT spearman x4")
PLAN_TR = {"summary": "Mızraklı yetiştir.", "confidence": 0.8, "actions": [],
           "explanation": "Doğuda süvari var; mızraklılar onlara karşı etkilidir."}


def test_language_detection():
    assert question_language(WHY_TR) == "Turkish"
    assert question_language("Neden bu plan") == "Turkish"
    assert question_language("Düşman süvari görüyorum ne yapayım") == "Turkish"
    assert question_language("Why do you suggest this plan?") == "English"
    assert question_language("Can I afford 3 Archers right now?") == "English"
    assert "Turkish" in language_line(WHY_TR) and "English" in language_line("What counters cavalry?")


def test_system_prompt_has_language_rule():
    assert "language of the question" in SYSTEM_PROMPT


async def test_why_question_asks_for_turkish_answer():
    llm = FakeLLM([final_reply(PLAN_TR)])
    res = await run_agent(WHY_TR, LIVE_STATE, llm, StubTools())
    first_user = llm.calls[0]["messages"][1]["content"]
    assert "Answer language: Turkish" in first_user
    assert res.plan_valid and res.explanation.startswith("Doğuda")


async def test_english_question_asks_for_english_answer():
    llm = FakeLLM()
    await run_agent("Why do you suggest this plan?", LIVE_STATE, llm, StubTools())
    assert "Answer language: English" in llm.calls[0]["messages"][1]["content"]


async def test_repair_turn_keeps_language():
    llm = FakeLLM([final_reply("not json"), final_reply(PLAN_TR)])
    await run_agent(WHY_TR, LIVE_STATE, llm, StubTools())
    repair = llm.calls[1]["messages"][-1]["content"]
    assert "invalid" in repair and "Answer language: Turkish" in repair


def test_ascii_turkish_defaults_to_turkish():
    assert question_language("Simdi ne yapmaliyim?") == "Turkish"
    assert question_language("What should I do now?") == "English"
    assert question_language("Kac koylu var") == "Turkish"
