#!/usr/bin/env python3
"""Port: study-card section grouping, generate-from-quiz modes, and per-section
numbering for display.

Mirrors the C# that will land in QuizDocumentService.GenerateStudyCardsFromQuiz
and the StudyCardsViewModel grouping/numbering. Proving it here first because the
grouping + numbering has edge cases (ungrouped bucket, order stability, blank
section names) that are cheaper to get right in Python.

Model (mirror):
  StudyCard = {front, back, section_name|None}
  A section_name of None or blank => the card is "Ungrouped".

Generate modes (from a quiz = list of (section_title, [questions])):
  "keep" : each card's section_name = its source section's title
  "own"  : all generated cards go into one new section the user names
  "none" : section_name = None (flat)

Display: cards are grouped by section in first-appearance order, the Ungrouped
bucket LAST, and numbered 1..n WITHIN each group (reset per group).

Run: python3 -I tools/port/study_card_sections_port.py
"""


UNGROUPED = None


def blank(s):
    return s is None or str(s).strip() == ""


def normalize_section(name):
    """A blank/whitespace section name means ungrouped, consistently."""
    return None if blank(name) else str(name).strip()


# ---- generate from quiz ------------------------------------------------- #

def generate_cards(quiz_sections, mode, own_name=None):
    """quiz_sections: list of (title, [(front, back), ...]).
    Returns list of cards: {front, back, section_name}."""
    cards = []
    for title, pairs in quiz_sections:
        for front, back in pairs:
            if mode == "keep":
                sect = normalize_section(title)
            elif mode == "own":
                sect = normalize_section(own_name)
            elif mode == "none":
                sect = None
            else:
                raise ValueError("bad mode " + repr(mode))
            cards.append({"front": front, "back": back, "section_name": sect})
    return cards


# ---- grouped display with per-section numbering ------------------------- #

def grouped_for_display(cards):
    """Returns list of (section_label, [(display_number, card), ...]).
    Groups in first-appearance order; the ungrouped bucket comes last; numbers
    reset to 1 within each group."""
    order = []            # section keys in first-appearance order
    buckets = {}
    for c in cards:
        key = normalize_section(c.get("section_name"))
        if key not in buckets:
            buckets[key] = []
            order.append(key)
        buckets[key].append(c)

    # Ungrouped (None) always last, if present.
    named = [k for k in order if k is not None]
    groups = named + ([None] if None in buckets else [])

    out = []
    for key in groups:
        numbered = [(i + 1, c) for i, c in enumerate(buckets[key])]
        label = key if key is not None else "Ungrouped"
        out.append((label, numbered))
    return out


def main():
    checks = []

    def ok(name, cond):
        checks.append((name, cond))
        print(("PASS " if cond else "FAIL ") + name)

    quiz = [
        ("I. Law", [("Q1", "A1"), ("Q2", "A2")]),
        ("II. Agency", [("Q3", "A3")]),
    ]

    # ---- generate: keep ----
    keep = generate_cards(quiz, "keep")
    ok("keep: 3 cards", len(keep) == 3)
    ok("keep: first card keeps its section", keep[0]["section_name"] == "I. Law")
    ok("keep: third card in Agency", keep[2]["section_name"] == "II. Agency")

    # ---- generate: own ----
    own = generate_cards(quiz, "own", own_name="My deck")
    ok("own: all in one section", {c["section_name"] for c in own} == {"My deck"})

    # ---- generate: none ----
    none = generate_cards(quiz, "none")
    ok("none: all ungrouped", all(c["section_name"] is None for c in none))

    # ---- own with blank name falls back to ungrouped ----
    own_blank = generate_cards(quiz, "own", own_name="   ")
    ok("own blank name -> ungrouped", all(c["section_name"] is None for c in own_blank))

    # ---- grouped display + numbering ----
    disp = grouped_for_display(keep)
    ok("display: two groups", len(disp) == 2)
    ok("display: group order preserved", [g[0] for g in disp] == ["I. Law", "II. Agency"])
    ok("display: numbering resets per section",
       [n for n, _ in disp[0][1]] == [1, 2] and [n for n, _ in disp[1][1]] == [1])

    # ---- ungrouped bucket last ----
    mixed = [
        {"front": "a", "back": "", "section_name": None},
        {"front": "b", "back": "", "section_name": "S1"},
        {"front": "c", "back": "", "section_name": None},
        {"front": "d", "back": "", "section_name": "S1"},
    ]
    dm = grouped_for_display(mixed)
    ok("mixed: named group first, ungrouped last",
       [g[0] for g in dm] == ["S1", "Ungrouped"])
    ok("mixed: S1 numbered 1,2", [n for n, _ in dm[0][1]] == [1, 2])
    ok("mixed: Ungrouped numbered 1,2", [n for n, _ in dm[1][1]] == [1, 2])

    # ---- blank section name treated as ungrouped (not its own group) ----
    blanks = [
        {"front": "x", "back": "", "section_name": "  "},
        {"front": "y", "back": "", "section_name": None},
    ]
    db = grouped_for_display(blanks)
    ok("blank name folds into Ungrouped (one group)", len(db) == 1 and db[0][0] == "Ungrouped")

    # ---- all ungrouped: single Ungrouped group, no crash ----
    du = grouped_for_display(none)
    ok("all ungrouped -> one group labelled Ungrouped",
       len(du) == 1 and du[0][0] == "Ungrouped" and [n for n, _ in du[0][1]] == [1, 2, 3])

    # ---- empty -> no groups ----
    ok("empty cards -> no groups", grouped_for_display([]) == [])

    print()
    if all(c for _, c in checks):
        print("All study-card-section port checks passed.")
        return 0
    print("SOME CHECKS FAILED.")
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
