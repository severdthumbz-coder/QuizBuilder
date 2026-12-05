#!/usr/bin/env python3
"""Port: when is a question's answer-explanation shown to the taker?

Mirrors TakeQuestionViewModel.ShowExplanation:

    ShowExplanation = _explanationsEnabled && IsSubmitted && HasExplanation
    HasExplanation  = not string.IsNullOrWhiteSpace(Question.Explanation)

The contract the user asked for:
  - shown only AFTER the quiz is completed (submitted),
  - only when the "show answer explanations" setting is on,
  - only when the author actually wrote one (blank / whitespace => nothing),
  - works regardless of question type (type is not part of the gate; an author
    simply leaves it blank where an explanation doesn't fit).
Run with: python3 -I tools/port/explanation_gating_port.py
"""


def has_explanation(explanation):
    # Matches string.IsNullOrWhiteSpace: None, "", or all-whitespace -> False.
    return explanation is not None and explanation.strip() != ""


def show_explanation(enabled, submitted, explanation):
    return enabled and submitted and has_explanation(explanation)


def main():
    checks = []

    def ok(name, cond):
        checks.append((name, cond))
        print(("PASS " if cond else "FAIL ") + name)

    # has_explanation
    ok("blank None -> no explanation", has_explanation(None) is False)
    ok("blank '' -> no explanation", has_explanation("") is False)
    ok("whitespace -> no explanation", has_explanation("   \t\n") is False)
    ok("real text -> has explanation", has_explanation("Because X.") is True)
    ok("text with surrounding space -> has explanation",
       has_explanation("  Because X.  ") is True)

    # The gate: all three must be true.
    ok("on + submitted + text -> shown",
       show_explanation(True, True, "Because X.") is True)
    ok("off + submitted + text -> hidden (setting gates it)",
       show_explanation(False, True, "Because X.") is False)
    ok("on + not submitted + text -> hidden (only after completion)",
       show_explanation(True, False, "Because X.") is False)
    ok("on + submitted + blank -> hidden (nothing to show)",
       show_explanation(True, True, "") is False)
    ok("on + submitted + whitespace -> hidden",
       show_explanation(True, True, "   ") is False)
    ok("off + not submitted + blank -> hidden",
       show_explanation(False, False, None) is False)

    # Type-independence: the gate never inspects the question type, so a type for
    # which the author left the field blank shows nothing, and any type with a
    # real explanation shows it. Represented here by the fact that only the
    # explanation string participates.
    ok("essay-style (blank) -> hidden", show_explanation(True, True, None) is False)
    ok("mcq-style (text) -> shown", show_explanation(True, True, "A is correct.") is True)

    print()
    if all(c for _, c in checks):
        print("All explanation-gating port checks passed.")
        return 0
    print("SOME CHECKS FAILED.")
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
