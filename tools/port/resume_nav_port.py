#!/usr/bin/env python3
"""
Port-first proof for b76:
  (1) resume-start-index: where a resumed sitting should open
  (2) back-navigation lock rules

These are the two pure decisions the C# will mirror. Proving them here keeps
the edge cases (all answered, none answered, gaps) honest before touching the
pager.

Run with: python3 -I tools/port/resume_nav_port.py
"""

# ---------------------------------------------------------------------------
# (1) Resume start index
#
# A resumed paper has one "answered?" bool per question in paper order. We want
# to open on the FIRST UNANSWERED question -- that's where work resumes -- but
# never past the end, and never before 0.
#
# Rationale vs alternatives:
#   - "last answered" literally would reopen a question already done; the point
#     of the complaint (400+ Q quiz) is to skip what's done, so first-unanswered
#     is the useful target.
#   - If every question is answered (paused on the last screen, ready to submit),
#     open on the LAST question, not index 0 -- they were at the end.
#   - If NONE are answered, that's index 0 anyway (fresh-feeling resume).
# ---------------------------------------------------------------------------

def resume_index(answered):
    """answered: list[bool] in paper order. Returns the index to open on."""
    n = len(answered)
    if n == 0:
        return 0
    for i, a in enumerate(answered):
        if not a:
            return i
    # All answered -> sit on the last question (ready to review/submit).
    return n - 1


# ---------------------------------------------------------------------------
# (2) Back-navigation permission
#
# allow_back:          author's quiz-level toggle ("Allow going back to change
#                      earlier answers"), default True.
# instant_feedback:    per-device study mode. When ON, the taker has already
#                      seen Correct/Not-quite on answered questions, so going
#                      back to flip answers would corrupt the score. Lock it
#                      regardless of allow_back.
#
# Returns whether the Previous/back control is enabled AT ALL for the sitting.
# (Per-position "IsFirst" still applies on top: you can't go back from Q1.)
# ---------------------------------------------------------------------------

def back_enabled(allow_back, instant_feedback):
    if instant_feedback:
        return False          # immediate feedback always locks back-nav
    return allow_back


def can_go_previous(index, allow_back, instant_feedback):
    """Full gate the pager's CanGoPrevious should use."""
    return back_enabled(allow_back, instant_feedback) and index > 0


# ---------------------------------------------------------------------------
# Tests
# ---------------------------------------------------------------------------

def _run():
    failures = []

    def check(label, got, want):
        if got != want:
            failures.append(f"  FAIL {label}: got {got!r}, want {want!r}")
        else:
            print(f"  ok   {label}: {got!r}")

    print("resume_index:")
    check("empty", resume_index([]), 0)
    check("none answered (fresh)", resume_index([False, False, False]), 0)
    check("first few answered", resume_index([True, True, False, False]), 2)
    check("gap in the middle", resume_index([True, False, True, False]), 1)
    check("all answered -> last", resume_index([True, True, True]), 2)
    check("single unanswered", resume_index([False]), 0)
    check("single answered -> that one", resume_index([True]), 0)
    # the motivating case: 400+ Q, answered through 250
    big = [True] * 250 + [False] * 160
    check("400+ resume at 250", resume_index(big), 250)

    print("\nback_enabled:")
    check("default (allow, no instant)", back_enabled(True, False), True)
    check("author locked", back_enabled(False, False), False)
    check("instant feedback overrides allow", back_enabled(True, True), False)
    check("instant + locked", back_enabled(False, True), False)

    print("\ncan_go_previous:")
    check("allowed, mid-paper", can_go_previous(3, True, False), True)
    check("allowed, at Q1", can_go_previous(0, True, False), False)
    check("locked by author, mid-paper", can_go_previous(3, False, False), False)
    check("locked by instant, mid-paper", can_go_previous(3, True, True), False)

    print()
    if failures:
        print("\n".join(failures))
        print(f"\n{len(failures)} FAILURE(S)")
        raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")


if __name__ == "__main__":
    _run()
