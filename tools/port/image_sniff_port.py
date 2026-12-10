#!/usr/bin/env python3
"""
Port-first proof for b85: sniff an image's format from its leading bytes, so the
bank sidecar names a file by CONTENT (hash + real format) rather than by the
upload's filename extension. That makes the same picture added once as .png and
once as .jpg dedupe to one file instead of two.

Returns the extension (".png", ".jpg", ".gif", ".bmp", ".webp") or None when the
bytes don't match a known signature (caller then falls back to the filename).

Signatures:
  PNG   89 50 4E 47 0D 0A 1A 0A
  JPEG  FF D8 FF
  GIF   'GIF87a' / 'GIF89a'
  BMP   'BM'
  WEBP  'RIFF' .... 'WEBP'  (RIFF at 0, WEBP at offset 8)

Run: python3 -I tools/port/image_sniff_port.py
"""


def sniff(b):
    """b: bytes-like. Returns an extension string or None."""
    n = len(b)

    if n >= 8 and b[0] == 0x89 and b[1] == 0x50 and b[2] == 0x4E and b[3] == 0x47 \
            and b[4] == 0x0D and b[5] == 0x0A and b[6] == 0x1A and b[7] == 0x0A:
        return ".png"

    if n >= 3 and b[0] == 0xFF and b[1] == 0xD8 and b[2] == 0xFF:
        return ".jpg"

    if n >= 6 and b[0:3] == b"GIF" and b[3:6] in (b"87a", b"89a"):
        return ".gif"

    if n >= 2 and b[0:2] == b"BM":
        return ".bmp"

    # WEBP: RIFF container whose form type (bytes 8..12) is 'WEBP'
    if n >= 12 and b[0:4] == b"RIFF" and b[8:12] == b"WEBP":
        return ".webp"

    return None


def _run():
    fails = []

    def check(label, got, want):
        if got != want:
            fails.append(f"  FAIL {label}: got {got!r} want {want!r}")
        else:
            print(f"  ok   {label}: {got!r}")

    png = bytes([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) + b"rest"
    jpg = bytes([0xFF, 0xD8, 0xFF, 0xE0]) + b"....JFIF"
    gif87 = b"GIF87a" + b"...."
    gif89 = b"GIF89a" + b"...."
    bmp = b"BM" + bytes(20)
    webp = b"RIFF" + bytes([0x24, 0, 0, 0]) + b"WEBP" + b"VP8 "
    riff_wav = b"RIFF" + bytes([0x24, 0, 0, 0]) + b"WAVE"  # RIFF but NOT webp

    check("png", sniff(png), ".png")
    check("jpg", sniff(jpg), ".jpg")
    check("gif87a", sniff(gif87), ".gif")
    check("gif89a", sniff(gif89), ".gif")
    check("bmp", sniff(bmp), ".bmp")
    check("webp", sniff(webp), ".webp")
    check("riff-but-wav is not webp", sniff(riff_wav), None)
    check("png prefix but truncated", sniff(bytes([0x89, 0x50, 0x4E])), None)
    check("unknown", sniff(b"not an image at all"), None)
    check("empty", sniff(b""), None)
    # the motivating case: same PNG bytes, two different upload names -> same ext
    check("content wins over name", sniff(png), ".png")

    print()
    if fails:
        print("\n".join(fails))
        print(f"\n{len(fails)} FAILURE(S)")
        raise SystemExit(1)
    print("ALL PORT CHECKS PASSED")


if __name__ == "__main__":
    _run()
