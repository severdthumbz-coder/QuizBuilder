#!/usr/bin/env python3
"""
Port-first proof for b78: question-bank tags + difficulty, and the migration
from the old single free-text Category.

Pins the three decisions the C# mirrors:
  (1) normalise_tags: trim, drop blanks, de-dupe case-insensitively, keep order
  (2) migrate: an old entry with only Category -> that becomes its first tag;
      an entry that already has Tags is left alone (never double-migrate)
  (3) matches_filter: an entry matches a tag filter if it carries that tag
      (case-insensitive); a difficulty filter if its difficulty equals the asked
      one; both together are AND.

Run: python3 -I tools/port/bank_tags_port.py
"""

# difficulty is a small closed set; Unspecified is the default/"any"
DIFFICULTIES = ["Unspecified", "Easy", "Medium", "Hard"]


def normalise_tags(raw):
    """raw: list[str|None]. Trim, drop blank, de-dupe case-insensitively,
    preserve first-seen order and original casing."""
    out = []
    seen = set()
    for t in raw or []:
        if t is None:
            continue
        s = t.strip()
        if not s:
            continue
        key = s.lower()
        if key in seen:
            continue
        seen.add(key)
        out.append(s)
    return out


def migrate(tags, category):
    """Given an entry's stored tags and its legacy category, return the effective
    tag list. If tags already present, keep them (category is legacy noise then).
    Otherwise seed from category. Always normalised."""
    tags = normalise_tags(tags)
    if tags:
        return tags
    if category and category.strip():
        return normalise_tags([category])
    return []


def matches_filter(entry_tags, entry_difficulty, tag_filter, difficulty_filter):
    """
    entry_tags: list[str]; entry_difficulty: str in DIFFICULTIES.
    tag_filter: str|None (None = any tag); difficulty_filter: str|None or
    'Unspecified' (both mean 'any difficulty').
    """
    if tag_filter:
        low = {t.lower() for t in entry_tags}
        if tag_filter.strip().lower() not in low:
            return False
    if difficulty_filter and difficulty_filter != "Unspecified":
        if entry_difficulty != difficulty_filter:
            return False
    return True


def distinct_tags(entries):
    """entries: list of (tags, difficulty). Returns sorted distinct tags,
    case-insensitive, original casing of first occurrence."""
    seen = {}
    for tags, _ in entries:
        for t in tags:
            k = t.lower()
            if k not in seen:
                seen[k] = t
    return sorted(seen.values(), key=lambda s: s.lower())


def _run():
    fails = []

    def check(label, got, want):
        if got != want:
            fails.append(f"  FAIL {label}: got {got!r} want {want!r}")
        else:
            print(f"  ok   {label}: {got!r}")

    print("normalise_tags:")
    check("trim+blank+dupe", normalise_tags([" Math ", "math", "", None, "Algebra"]),
          ["Math", "Algebra"])
    check("empty", normalise_tags([]), [])

    print("\nmigrate:")
    check("old category only", migrate([], "Chapter 3"), ["Chapter 3"])
    check("already tagged keeps tags", migrate(["A", "B"], "Chapter 3"), ["A", "B"])
    check("no tags no category", migrate([], None), [])
    check("blank category", migrate([], "   "), [])

    print("\nmatches_filter:")
    check("tag hit", matches_filter(["Math", "Hard"], "Hard", "math", None), True)
    check("tag miss", matches_filter(["Math"], "Easy", "history", None), False)
    check("any tag", matches_filter(["Math"], "Easy", None, None), True)
    check("difficulty hit", matches_filter(["Math"], "Hard", None, "Hard"), True)
    check("difficulty miss", matches_filter(["Math"], "Easy", None, "Hard"), False)
    check("both and", matches_filter(["Math"], "Hard", "math", "Hard"), True)
    check("both, tag ok diff no", matches_filter(["Math"], "Easy", "math", "Hard"), False)
    check("difficulty 'Unspecified' == any", matches_filter(["Math"], "Easy", None, "Unspecified"), True)

    print("\ndistinct_tags:")
    check("sorted distinct ci", distinct_tags([(["Math", "algebra"], "Easy"),
                                               (["MATH", "Geometry"], "Hard")]),
          ["algebra", "Geometry", "Math"])

    print()
    if fails:
        print("\n".join(fails))
        print(f"\n{len(fails)} FAILURE(S)")
        raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")


if __name__ == "__main__":
    _run()
