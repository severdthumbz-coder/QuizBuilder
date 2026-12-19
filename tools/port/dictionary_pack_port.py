#!/usr/bin/env python3
"""
Port-first proof for b88: add-on dictionary packs for the offline spell-checker.

Two pure decisions the C# mirrors:
  (1) parse_pack: read a simple .txt word-list pack -> (name, words). Lines that
      are blank or start with '#' are skipped; a '# name: X' header sets the
      pack name; every other line contributes one word (trimmed). Words are
      stored normalized (trim + casefold) for lookup, but a pack with zero real
      words is still a valid (empty) pack.
  (2) composite_is_known: a word is known if the BASE dictionary knows it OR any
      ENABLED pack contains it (normalized, case-insensitive). Disabled packs
      never contribute. Suggestions always come from the base only.

Run: python3 -I tools/port/dictionary_pack_port.py
"""


def normalize(w):
    return (w or "").strip().casefold()


def parse_pack(text, fallback_name="Imported"):
    name = fallback_name
    words = []
    seen = set()
    for raw in (text or "").splitlines():
        line = raw.strip()
        if not line:
            continue
        if line.startswith("#"):
            # header form "# name: Legal & Real Estate"
            body = line[1:].strip()
            low = body.lower()
            if low.startswith("name:"):
                name = body[5:].strip() or fallback_name
            continue
        n = normalize(line)
        if not n or n in seen:
            continue
        seen.add(n)
        words.append(line.strip())   # keep surface form; lookup normalizes
    return name, words


def composite_is_known(word, base_words, packs, enabled_names):
    """base_words: set of normalized base words. packs: {name: [surface words]}.
    enabled_names: set of pack names that are turned on."""
    n = normalize(word)
    if n in base_words:
        return True
    for name, words in packs.items():
        if name not in enabled_names:
            continue
        if n in {normalize(w) for w in words}:
            return True
    return False


def _run():
    fails = []
    def check(label, got, want):
        if got != want: fails.append(f"  FAIL {label}: got {got!r} want {want!r}")
        else: print(f"  ok   {label}: {got!r}")

    print("parse_pack:")
    txt = """# name: Legal & Real Estate
# terms that a general dictionary flags but are correct

escheat
Estoppel
lis pendens
   servient
escheat
"""
    name, words = parse_pack(txt)
    check("name from header", name, "Legal & Real Estate")
    check("dedupe case-insensitive (escheat once)",
          [w.lower() for w in words], ["escheat", "estoppel", "lis pendens", "servient"])
    check("no header -> fallback name", parse_pack("alpha\nbeta")[0], "Imported")
    check("blank/comment-only pack is empty", parse_pack("# just a note\n\n")[1], [])

    print("\ncomposite_is_known:")
    base = {"house", "value", "mortgage"}
    packs = {"Legal": ["escheat", "Estoppel", "servient"], "Math": ["hypotenuse"]}
    on = {"Legal"}
    check("base word known", composite_is_known("House", base, packs, on), True)
    check("enabled pack word known (case-insensitive)",
          composite_is_known("ESCHEAT", base, packs, on), True)
    check("word only in a DISABLED pack is unknown",
          composite_is_known("hypotenuse", base, packs, on), False)
    check("after enabling Math, known",
          composite_is_known("hypotenuse", base, packs, {"Legal", "Math"}), True)
    check("genuinely unknown word", composite_is_known("onlhy", base, packs, on), False)
    check("no packs enabled -> base only",
          composite_is_known("escheat", base, packs, set()), False)

    print()
    if fails:
        print("\n".join(fails)); print(f"\n{len(fails)} FAILURE(S)"); raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")

if __name__ == "__main__":
    _run()
