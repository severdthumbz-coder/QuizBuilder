#!/usr/bin/env python3
"""
Port-first proof for b87: mapping GrammarBot's /v2/check response onto the app's
anchored GrammarSuggestion shape.

GrammarBot (and the LanguageTool API it mirrors) returns, per checked text:
  { "matches": [
      { "offset": 12, "length": 4, "message": "...",
        "replacements": [ { "value": "their" }, { "value": "there" } ] },
      ...
  ] }

We call it once PER FIELD, so each match anchors to that field_id at the match's
offset/length. The app needs: field_id, start, length, original (the exact
source substring), rewrite (first replacement), explanation (message).

Rules proven here:
  (1) map_matches: offset/length -> start/length; original sliced from the field
      text at that span; rewrite = first replacement's value; explanation =
      message. A match with NO replacements is dropped (nothing to apply).
  (2) a match whose span falls outside the text is dropped (defensive: never
      emit a span the applier would reject).

Run: python3 -I tools/port/grammarbot_map_port.py
"""


def map_matches(field_id, text, matches):
    """Returns list of dicts {field_id,start,length,original,rewrite,explanation}."""
    out = []
    n = len(text)
    for m in matches or []:
        offset = m.get("offset")
        length = m.get("length")
        if offset is None or length is None:
            continue
        if offset < 0 or length < 0 or offset + length > n:
            continue  # span outside the text -> drop
        reps = m.get("replacements") or []
        if not reps:
            continue  # nothing to apply -> drop
        rewrite = reps[0].get("value")
        if rewrite is None:
            continue
        out.append({
            "field_id": field_id,
            "start": offset,
            "length": length,
            "original": text[offset:offset + length],
            "rewrite": rewrite,
            "explanation": (m.get("message") or "").strip(),
        })
    return out


def _run():
    fails = []

    def check(label, got, want):
        if got != want:
            fails.append(f"  FAIL {label}: got {got!r} want {want!r}")
        else:
            print(f"  ok   {label}")

    text = "I beleive their coming to the party"
    matches = [
        {"offset": 2, "length": 7, "message": "Spelling",
         "replacements": [{"value": "believe"}]},
        {"offset": 10, "length": 5, "message": "Did you mean they're?",
         "replacements": [{"value": "they're"}, {"value": "there"}]},
    ]
    got = map_matches(7, text, matches)
    check("two matches mapped", len(got), 2)
    check("first original sliced", got[0]["original"], "beleive")
    check("first rewrite", got[0]["rewrite"], "believe")
    check("second original sliced", got[1]["original"], "their")
    check("second rewrite is first replacement", got[1]["rewrite"], "they're")
    check("field id carried", got[0]["field_id"], 7)
    check("explanation carried", got[1]["explanation"], "Did you mean they're?")

    # no replacements -> dropped
    check("no-replacement dropped",
          map_matches(1, "abc", [{"offset": 0, "length": 1, "replacements": []}]), [])
    # span outside text -> dropped
    check("out-of-range dropped",
          map_matches(1, "abc", [{"offset": 2, "length": 5,
                                  "replacements": [{"value": "x"}]}]), [])
    # missing offset -> dropped
    check("missing offset dropped",
          map_matches(1, "abc", [{"length": 1, "replacements": [{"value": "x"}]}]), [])
    # empty matches
    check("empty matches", map_matches(1, "abc", []), [])
    check("none matches", map_matches(1, "abc", None), [])

    print()
    if fails:
        print("\n".join(fails))
        print(f"\n{len(fails)} FAILURE(S)")
        raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")


if __name__ == "__main__":
    _run()
