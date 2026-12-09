#!/usr/bin/env python3
"""
Port-first proof for b79: the question-bank image sidecar's reference logic.

The bank is a flat JSON file; its images live in a sidecar folder
(question-bank-images/) content-addressed by hash, exactly like the quiz
package's images/ folder. Two pure decisions the C# mirrors:

  (1) referenced_files: given every entry's image path (some None, some sharing
      the same path because identical bytes hash the same), the set of sidecar
      files that are still in use. Drives garbage collection: a file on disk
      that is NOT referenced is orphaned and may be deleted.
  (2) orphans: files on disk minus referenced -> deletable. Never deletes a
      referenced file even if it appears twice; never trips over a referenced
      path that has no file yet (just-written ordering).

Run: python3 -I tools/port/bank_image_gc_port.py
"""


def referenced_files(entry_image_paths):
    """entry_image_paths: list[str|None]. Returns the set of distinct non-null
    paths still referenced by some entry."""
    return {p for p in entry_image_paths if p}


def orphans(files_on_disk, entry_image_paths):
    """Files present in the sidecar that no entry references -> safe to delete.
    files_on_disk: iterable[str] (sidecar-relative paths)."""
    referenced = referenced_files(entry_image_paths)
    return sorted(set(files_on_disk) - referenced)


def _run():
    fails = []

    def check(label, got, want):
        if got != want:
            fails.append(f"  FAIL {label}: got {got!r} want {want!r}")
        else:
            print(f"  ok   {label}: {got!r}")

    print("referenced_files:")
    check("mixed none", referenced_files(["a.png", None, "b.png", None]),
          {"a.png", "b.png"})
    check("shared path counted once", referenced_files(["x.png", "x.png"]),
          {"x.png"})
    check("all none", referenced_files([None, None]), set())

    print("\norphans:")
    # one entry removed; its unique image is now orphaned
    check("orphan after remove",
          orphans(["a.png", "b.png"], ["a.png"]), ["b.png"])
    # shared image: still referenced by another entry -> NOT orphaned
    check("shared image kept",
          orphans(["x.png"], ["x.png", "x.png"]), [])
    # nothing referenced -> everything is orphaned
    check("all orphaned",
          orphans(["a.png", "b.png"], [None]), ["a.png", "b.png"])
    # referenced path with no file yet -> no crash, nothing to delete
    check("referenced-but-absent is fine",
          orphans(["a.png"], ["a.png", "c.png"]), [])
    # empty disk
    check("empty disk", orphans([], ["a.png"]), [])

    print()
    if fails:
        print("\n".join(fails))
        print(f"\n{len(fails)} FAILURE(S)")
        raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")


if __name__ == "__main__":
    _run()
