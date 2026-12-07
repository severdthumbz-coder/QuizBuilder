#!/usr/bin/env python3
"""Port: the Android flash-card auto-fit font-size heuristic.

Mirrors StudyCardsViewModel.FaceFontSize (player). Short faces get large type,
long faces get smaller type, so the card fills without clipping (a ScrollView is
the safety net for the longest). The mapping must be MONOTONE NON-INCREASING in
length and CLAMPED to a sane [min,max].

Run: python3 -I tools/port/flashcard_autofit_port.py
"""


def face_font_size(length):
    if length <= 12:  return 40
    if length <= 30:  return 34
    if length <= 60:  return 28
    if length <= 120: return 24
    if length <= 220: return 20
    if length <= 400: return 17
    return 15


def main():
    checks = []

    def ok(name, cond):
        checks.append((name, cond)); print(("PASS " if cond else "FAIL ") + name)

    ok("very short -> max 40", face_font_size(1) == 40)
    ok("empty -> max 40", face_font_size(0) == 40)
    ok("long -> min 15", face_font_size(5000) == 15)
    ok("bucket edges exact", face_font_size(12) == 40 and face_font_size(13) == 34)

    # Monotone non-increasing across a wide range.
    sizes = [face_font_size(n) for n in range(0, 1000)]
    ok("monotone non-increasing", all(sizes[i] >= sizes[i + 1] for i in range(len(sizes) - 1)))

    # Clamped to [15, 40] everywhere.
    ok("clamped in [15,40]", all(15 <= s <= 40 for s in sizes))

    print()
    if all(c for _, c in checks):
        print("All flash-card auto-fit port checks passed."); return 0
    print("SOME CHECKS FAILED."); return 1


if __name__ == "__main__":
    raise SystemExit(main())
