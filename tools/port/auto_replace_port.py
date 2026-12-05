#!/usr/bin/env python3
"""
Python port of the auto-replace tokenizer, proven here before the C#.

The feature: while typing in a question/answer field, a shortcut like "(R)"
becomes "®", "(TM)" becomes "™", "(C)" becomes "©", and so on, from an
editable shortcut->symbol list. This runs on every text change, so it has to be
exact about three things, which is why it earns a port:

  1. TRIGGER ONLY AT THE CARET. The replacement applies to the text immediately
     BEFORE the caret, and only when the just-typed characters complete a
     shortcut. We never rewrite text elsewhere in the field (a "(R)" the user
     typed earlier and moved past must stay as the user left it).

  2. LONGEST MATCH WINS. If both "(C)" -> © and "(CM)" -> ℠ exist, and the text
     before the caret ends with "(CM)", the longer one must win, never a partial.

  3. CARET MATH. After replacing an N-char shortcut with an M-char symbol, the
     caret must sit right after the inserted symbol: new_caret = caret - N + M.
     Off-by-one here drops the user a character into or past the symbol.

Contract the C# implements (QuizBuilder.Core.Services.AutoReplace.Apply):
    given (text, caret, pairs) return (new_text, new_caret) or None if nothing
    fired. The caret is a 0-based offset (count of chars before the caret), the
    WPF TextBox.CaretIndex. pairs is an ordered map shortcut->replacement.
"""

from __future__ import annotations


def apply_auto_replace(text, caret, pairs):
    """
    Returns (new_text, new_caret) if a shortcut just before `caret` fired, else
    None. `pairs` is a dict (insertion order irrelevant: we pick the longest
    matching shortcut explicitly). Matching is case-SENSITIVE: "(r)" is not
    "(R)".
    """
    if caret < 0 or caret > len(text):
        return None

    before = text[:caret]

    # Longest shortcut that `before` ends with wins. Sort by length desc so the
    # first hit is the longest; ties can't happen (distinct keys), but sorting by
    # (len desc, key) keeps it deterministic.
    best = None
    for shortcut in sorted(pairs, key=lambda s: (-len(s), s)):
        if shortcut and before.endswith(shortcut):
            best = shortcut
            break

    if best is None:
        return None

    replacement = pairs[best]
    start = caret - len(best)
    new_text = text[:start] + replacement + text[caret:]
    new_caret = start + len(replacement)
    return new_text, new_caret


# --------------------------------------------------------------------------- #
#  Tests
# --------------------------------------------------------------------------- #

PAIRS = {
    "(R)": "®",    # ®
    "(C)": "©",    # ©
    "(TM)": "™",   # ™
    "(CM)": "℠",   # ℠  (service mark -- shares the "(C" prefix family)
    "-->": "→",    # →
    "...": "…",    # …
}


def _check(name, cond):
    print(("PASS " if cond else "FAIL ") + name)
    if not cond:
        raise SystemExit(1)


def test_basic_registered():
    # "Acme(R)" caret at end -> "Acme®"
    r = apply_auto_replace("Acme(R)", 7, PAIRS)
    _check("(R) -> ®", r == ("Acme®", 5))


def test_trademark():
    r = apply_auto_replace("Widget(TM)", 10, PAIRS)
    _check("(TM) -> ™", r == ("Widget™", 7))


def test_longest_match_wins():
    # text ends with "(CM)"; both "(C)"? no -- (C) is not a suffix here, but ensure
    # "(CM)" beats any shorter accidental match.
    r = apply_auto_replace("Brand(CM)", 9, PAIRS)
    _check("(CM) -> ℠ (longest)", r == ("Brand℠", 6))


def test_longest_match_prefers_longer_of_two_suffixes():
    # Construct a case where both a short and a long shortcut are suffixes.
    pairs = {":)": "\U0001F642", ":-)": "\U0001F603"}
    # before = "hi:-)" ends with both ":)" (no -- ":)" is not a suffix of ":-)")
    # Make a real overlap: "<3" and "<<3"
    pairs = {"<3": "♥", "<<3": "♡"}
    r = apply_auto_replace("a<<3", 4, pairs)
    _check("longest suffix wins (<<3 over <3)", r == ("a♡", 2))


def test_no_fire_when_caret_not_after_shortcut():
    # "(R)" exists but caret is in the middle of the word, not after ")".
    r = apply_auto_replace("Acme(R) and more", 16, PAIRS)
    _check("no fire when caret past the shortcut", r is None)


def test_no_fire_mid_text_match_only_at_caret():
    # The shortcut sits earlier; caret is right after "Acme", before "(R)".
    r = apply_auto_replace("Acme(R)", 4, PAIRS)
    _check("no fire when caret before the shortcut", r is None)


def test_arrow_and_ellipsis():
    _check("--> -> →", apply_auto_replace("if x-->", 7, PAIRS) == ("if x→", 5))
    _check("... -> …", apply_auto_replace("wait...", 7, PAIRS) == ("wait…", 5))


def test_caret_in_middle_of_longer_text():
    # "see (C) now" with caret right after "(C)" (offset 7) -> replace just that.
    r = apply_auto_replace("see (C) now", 7, PAIRS)
    _check("fires at caret inside larger text", r == ("see © now", 5))


def test_case_sensitive():
    _check("lowercase (r) does not fire", apply_auto_replace("x(r)", 4, PAIRS) is None)


def test_empty_and_bounds():
    _check("empty text no fire", apply_auto_replace("", 0, PAIRS) is None)
    _check("caret 0 no fire", apply_auto_replace("(R)", 0, PAIRS) is None)
    _check("caret past end rejected", apply_auto_replace("(R)", 99, PAIRS) is None)


def test_no_pairs_noop():
    _check("empty pairs -> no fire", apply_auto_replace("Acme(R)", 7, {}) is None)


def test_replacement_shorter_or_longer_caret_math():
    # shortcut 3 chars -> 1 char symbol: caret shifts back by 2
    r = apply_auto_replace("Acme(R)", 7, {"(R)": "®"})
    _check("caret math shrink", r == ("Acme®", 5))
    # shortcut 2 chars -> 3 char replacement: caret moves forward by 1
    r = apply_auto_replace("x->", 3, {"->": "==>"})
    _check("caret math grow", r == ("x==>", 4))


if __name__ == "__main__":
    test_basic_registered()
    test_trademark()
    test_longest_match_wins()
    test_longest_match_prefers_longer_of_two_suffixes()
    test_no_fire_when_caret_not_after_shortcut()
    test_no_fire_mid_text_match_only_at_caret()
    test_arrow_and_ellipsis()
    test_caret_in_middle_of_longer_text()
    test_case_sensitive()
    test_empty_and_bounds()
    test_no_pairs_noop()
    test_replacement_shorter_or_longer_caret_math()
    print("\nAll auto-replace port checks passed.")
