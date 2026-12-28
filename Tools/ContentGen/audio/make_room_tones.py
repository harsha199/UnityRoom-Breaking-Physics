#!/usr/bin/env python3
"""
The Wooden Room's quiet: the air of a closed study, warm and dark, with a little wind at the windows that comes and goes.
Nothing in it repeats that the ear could catch: no creak, no clock. Made here, so there is nothing to credit.

    python3 -I make_room_tones.py --out Assets/_Project/Audio/Recorded

It is built from whole waves that fit the loop exactly, so the end runs into the start without a seam. Brings sounds.json up
to date. Needs numpy. The same every run.
"""
import argparse
import json
import os
import wave

import numpy as np

SR, SECONDS, PEAK_DB = 44100, 12, -1.5


def noise(rng, shape):
    """Two channels of noise with this loudness over frequency, partly the same in both ears."""
    n = SR * SECONDS
    f = np.fft.rfftfreq(n, 1.0 / SR)
    size = np.zeros_like(f)
    size[1:] = shape(f[1:])
    both, own = (rng.normal(size=(2, len(f))) + 1j * rng.normal(size=(2, len(f))) for _ in range(2))
    mix = 0.6 * both[0] + 0.8 * own
    y = np.fft.irfft(mix * size, n)
    return y / y.std()


def breath(rng, depth_db):
    """A slow, uneven rise and fall that also closes on itself."""
    t = np.arange(SR * SECONDS) / SR
    y = sum(np.sin(2 * np.pi * (k * t / SECONDS + rng.random())) / k for k in (1, 2, 3))
    return 10 ** (depth_db * y / np.abs(y).max() / 20)


def wooden():
    rng = np.random.default_rng(812)
    # the room itself: falls about 5 dB an octave above 90 Hz, nothing under 45 Hz that a phone would only waste power on
    air = noise(rng, lambda f: 1 / np.sqrt(1 + (45 / f) ** 8) / (1 + (f / 90) ** 0.85) / np.sqrt(1 + (f / 5000) ** 4))
    # the wind outside, through old frames
    wind = noise(rng, lambda f: np.exp(-0.5 * (np.log2(f / 330) / 0.7) ** 2))
    return air + 0.35 * wind * breath(rng, 7.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    out = ap.parse_args().out
    y = wooden()
    y *= 10 ** (PEAK_DB / 20) / np.abs(y).max()
    name = "room_tone_wood_any_01.wav"
    with wave.open(os.path.join(out, name), "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(np.round(y.T * 32767).astype("<i2").tobytes())
    listing = os.path.join(out, "sounds.json")
    with open(listing, encoding="utf-8") as f: book = json.load(f)
    if not any(s["id"] == "made" for s in book["sources"]):
        book["sources"].append({"id": "made", "name": "Room tone", "author": "Made for this kit", "url": "Tools/ContentGen/audio/make_room_tones.py", "licence": "CC0-1.0"})
    entry = {"id": "room.tone_wood", "layer": "any", "kind": "loop", "stereo": True, "files": [name], "source": "made", "licence": "CC0-1.0", "credit": "Made for this kit"}
    book["sounds"] = [s for s in book["sounds"] if s["id"] != entry["id"]] + [entry]
    with open(listing, "w", encoding="utf-8", newline="\n") as f:
        json.dump(book, f, indent=1)
        f.write("\n")
    print(f"{name}: {SECONDS} s, {20 * np.log10(y.std()):.1f} dB RMS, join {np.abs(y[:, 0] - y[:, -1]).max():.4f} against a usual step of {np.abs(np.diff(y)).mean():.4f}")


if __name__ == "__main__":
    main()
