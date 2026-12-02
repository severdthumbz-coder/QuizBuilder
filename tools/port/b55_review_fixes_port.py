#!/usr/bin/env python3
"""
Ports for the b55 code-review fixes. Three risk-bearing changes proven here
before the C#:

  F1  Matching score denominator must exclude pairs whose Right is blank — those
      are never shown as an option, so counting them makes 100% unreachable.

  F3  Short-answer text matching gains two SAFE normalizations that can only
      help a legitimately-correct answer match, never make a wrong one match:
        - Unicode NFC (canonical composition): "café" == "café"
        - internal-whitespace collapse: "New   York" == "New York"
      Case sensitivity stays the author's per-question choice, applied AFTER
      normalization.

  C2  AtomicFile.Write ordering: there must be NO instant at which the target
      path has no file. Model the state machine and prove that after any single
      crash point the original (or the fully-written new file) still exists.

  C1  Bounded copy: a reader capped at N bytes stops the instant it passes N,
      regardless of any self-declared length, and reports "too big" rather than
      materializing the whole stream.
"""

from __future__ import annotations

import unicodedata


# --------------------------------------------------------------------------- #
#  F1 — matching denominator excludes blank Right
# --------------------------------------------------------------------------- #

def score_matching(pairs, answers, points):
    """
    pairs: list of (left, right). answers: dict index -> chosen right string.
    Only pairs with a non-blank right are gradable (they are the only ones the
    taker can pick), and they form the denominator.
    """
    gradable = [(i, right) for i, (_left, right) in enumerate(pairs)
                if right is not None and right.strip() != ""]
    if not gradable:
        return 0.0

    hits = 0
    for i, right in gradable:
        given = answers.get(i)
        if given is not None and given == right:   # ordinal, values picked from a list
            hits += 1
    return hits / len(gradable) * points


# --------------------------------------------------------------------------- #
#  F3 — safe short-answer normalization
# --------------------------------------------------------------------------- #

def normalize_answer(text):
    """NFC + trim + collapse internal whitespace runs to a single space."""
    if text is None:
        return ""
    text = unicodedata.normalize("NFC", text)
    # Split on any run of whitespace and rejoin with single spaces; this also
    # trims leading/trailing whitespace.
    return " ".join(text.split())


def short_answer_matches(given, accepted, case_sensitive):
    g = normalize_answer(given)
    if g == "":
        return False
    for a in accepted:
        an = normalize_answer(a)
        if case_sensitive:
            if g == an:
                return True
        else:
            if g.casefold() == an.casefold():
                return True
    return False


# --------------------------------------------------------------------------- #
#  C2 — atomic write ordering (state machine)
# --------------------------------------------------------------------------- #
#
# We model a tiny filesystem as a set of existing paths and simulate a crash
# after each step. Invariant to prove: after a crash at ANY step, the target
# path still resolves to a complete file (old or new) once a recovery step
# (promote the .bak back if target is missing) runs — i.e. the user never ends
# up with the target simply gone.

def simulate_atomic_write_fallback(crash_after_step):
    """
    Models the rename-backup fallback used when atomic replace is unavailable:
        step1: write temp (new content) -> temp exists
        step2: move target -> backup      (target now absent, backup = old)
        step3: move temp -> target        (target = new)
        step4: delete backup
    On recovery: if target is absent but backup exists, move backup -> target.
    Returns the content that 'target' resolves to after recovery, or None if lost.
    """
    fs = {"target": "OLD", "temp": None, "backup": None}

    steps = [
        lambda: fs.__setitem__("temp", "NEW"),                         # step1
        lambda: (fs.__setitem__("backup", fs["target"]), fs.__setitem__("target", None)),  # step2
        lambda: (fs.__setitem__("target", fs["temp"]), fs.__setitem__("temp", None)),      # step3
        lambda: fs.__setitem__("backup", None),                        # step4
    ]

    for n, step in enumerate(steps, start=1):
        step()
        if n == crash_after_step:
            break

    # Recovery on next launch: if target missing but backup present, promote it.
    if fs["target"] is None and fs["backup"] is not None:
        fs["target"] = fs["backup"]

    return fs["target"]


# --------------------------------------------------------------------------- #
#  C1 — bounded copy
# --------------------------------------------------------------------------- #

def copy_bounded(data_len, max_bytes, chunk=8):
    """
    Returns the number of bytes 'copied' if within cap, or -1 if the source
    exceeds max_bytes. Proves it stops past the cap rather than copying all.
    """
    total = 0
    remaining = data_len
    while remaining > 0:
        read = min(chunk, remaining)
        remaining -= read
        total += read
        if total > max_bytes:
            return -1
    return total


# --------------------------------------------------------------------------- #
#  Tests
# --------------------------------------------------------------------------- #

def _check(name, cond):
    print(("PASS " if cond else "FAIL ") + name)
    if not cond:
        raise SystemExit(1)


def test_matching_blank_right_excluded():
    pairs = [("France", "Paris"), ("Japan", "Tokyo"), ("Blank", "  ")]
    answers = {0: "Paris", 1: "Tokyo"}      # taker got both answerable ones right
    # Only 2 gradable pairs, both hit -> full marks, despite the blank pair.
    _check("matching: blank right excluded, 100% reachable",
           abs(score_matching(pairs, answers, 2.0) - 2.0) < 1e-9)


def test_matching_all_blank_is_zero():
    pairs = [("a", ""), ("b", None)]
    _check("matching: all-blank -> 0", score_matching(pairs, {}, 2.0) == 0.0)


def test_matching_partial():
    pairs = [("France", "Paris"), ("Japan", "Tokyo")]
    answers = {0: "Paris", 1: "Madrid"}
    _check("matching: half right -> half points",
           abs(score_matching(pairs, answers, 2.0) - 1.0) < 1e-9)


def test_nfc_equivalence():
    composed = "café"          # café (precomposed)
    decomposed = "café"       # cafe + combining acute
    _check("nfc: composed == decomposed",
           short_answer_matches(decomposed, [composed], case_sensitive=False))


def test_whitespace_collapse():
    _check("ws: internal runs collapse",
           short_answer_matches("New    York", ["New York"], case_sensitive=False))
    _check("ws: trim too",
           short_answer_matches("  Paris  ", ["Paris"], case_sensitive=True))


def test_case_still_honored():
    _check("case-sensitive: differs -> no match",
           not short_answer_matches("paris", ["Paris"], case_sensitive=True))
    _check("case-insensitive: matches",
           short_answer_matches("paris", ["Paris"], case_sensitive=False))


def test_normalization_never_matches_a_wrong_answer():
    # Normalization must not turn a genuinely different answer into a match.
    _check("safety: different words still differ",
           not short_answer_matches("London", ["Paris"], case_sensitive=False))
    _check("safety: empty never matches",
           not short_answer_matches("   ", ["Paris"], case_sensitive=False))


def test_atomic_write_never_loses_target():
    # Crash after each of the 4 steps -> target always resolves to OLD or NEW.
    for step in range(1, 5):
        result = simulate_atomic_write_fallback(step)
        _check(f"atomic: crash after step {step} keeps a complete file",
               result in ("OLD", "NEW"))
    # Full completion -> NEW.
    _check("atomic: full run yields NEW",
           simulate_atomic_write_fallback(99) == "NEW")


def test_bounded_copy():
    _check("bounded: within cap returns size",
           copy_bounded(data_len=100, max_bytes=1000) == 100)
    _check("bounded: exactly at cap ok",
           copy_bounded(data_len=1000, max_bytes=1000) == 1000)
    _check("bounded: over cap -> -1",
           copy_bounded(data_len=5000, max_bytes=1000) == -1)


if __name__ == "__main__":
    test_matching_blank_right_excluded()
    test_matching_all_blank_is_zero()
    test_matching_partial()
    test_nfc_equivalence()
    test_whitespace_collapse()
    test_case_still_honored()
    test_normalization_never_matches_a_wrong_answer()
    test_atomic_write_never_loses_target()
    test_bounded_copy()
    print("\nAll b55 review-fix port checks passed.")
