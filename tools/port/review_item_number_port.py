#!/usr/bin/env python3
"""
Port-first proof for b86: the item-number + "where" label the spell/grammar
review panel shows, so a finding reads "Q3 · Choice" / "Card 2 · Study card
(front)" instead of just "Choice".

Two pure rules the C# mirrors (TextField.ItemNumber + TextField.WhereLabel):
  (1) item_number: 1-based position of the owning item -- a question within its
      SECTION (resets each section), a study card within the DECK. None for
      quiz title/description and section titles (no number).
  (2) where_label: "Q{n} · {label}" for question-owned fields, "Card {n} ·
      {label}" for study-card fields, or just {label} when there's no number.

Run: python3 -I tools/port/review_item_number_port.py
"""

# field kinds that belong to a study card (get "Card n", not "Qn")
CARD_KINDS = {"StudyCardFront", "StudyCardBack"}

# kinds that never carry a number
UNNUMBERED_KINDS = {"QuizTitle", "QuizDescription", "SectionTitle"}


def item_numbers_for_sections(sections):
    """sections: list of question-counts. Returns the flat list of per-question
    numbers in enumerate order, each resetting to 1 at a new section."""
    out = []
    for count in sections:
        for i in range(count):
            out.append(i + 1)   # 1-based, resets per section
    return out


def where_label(kind, label, item_number):
    if item_number is None or kind in UNNUMBERED_KINDS:
        return label
    prefix = f"Card {item_number}" if kind in CARD_KINDS else f"Q{item_number}"
    return f"{prefix} · {label}"


def _run():
    fails = []

    def check(label, got, want):
        if got != want:
            fails.append(f"  FAIL {label}: got {got!r} want {want!r}")
        else:
            print(f"  ok   {label}: {got!r}")

    print("item numbers reset per section:")
    check("two sections 3 then 2", item_numbers_for_sections([3, 2]),
          [1, 2, 3, 1, 2])
    check("single section", item_numbers_for_sections([4]), [1, 2, 3, 4])
    check("empty section", item_numbers_for_sections([0, 2]), [1, 2])
    check("no sections", item_numbers_for_sections([]), [])

    print("\nwhere labels:")
    check("question choice", where_label("ChoiceText", "Choice", 3), "Q3 · Choice")
    check("question prompt", where_label("QuestionPrompt", "Question prompt", 1),
          "Q1 · Question prompt")
    check("card front", where_label("StudyCardFront", "Study card (front)", 2),
          "Card 2 · Study card (front)")
    check("quiz title has no number", where_label("QuizTitle", "Quiz title", None),
          "Quiz title")
    check("section title unnumbered even if a number slips in",
          where_label("SectionTitle", "Section title", 5), "Section title")

    print()
    if fails:
        print("\n".join(fails))
        print(f"\n{len(fails)} FAILURE(S)")
        raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")


if __name__ == "__main__":
    _run()
