#!/usr/bin/env python3
"""
The calm sounds page: every choice of Settings > Sound > Calm sound, looping, with a switch between calm and hard play and
the game's own hits over it, all at the game's levels. The filter, the fades and the numbers are the game's (CalmSound.cs).
One file, sounds inside, nothing loaded from elsewhere. The words and the looks are in calm_page.html.

Run:  python3 -I Tools/ContentGen/audio/make_calm_page.py [--out FILE]      (needs numpy, scipy, soundfile, ffmpeg)
"""
import argparse
import base64
import json
import pathlib
import subprocess

import numpy as np
import soundfile as sf
from scipy import signal

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
AUDIO = ROOT / "Assets/_Project/Audio"
SR, EDGE = 44100, .5        # each loop has this much of its other end on both sides, so the player can loop inside it
SAY = {
    "rain": "Steady rain, with drops close by.", "rumble": "A low, even roar, like far thunder that never stops.", "wind_stream": "A stream in the woods and a wind that comes and goes.",
    "fire_birds": "A small fire that crackles, birds some way off.", "waves": "Waves on a shore.", "piano": "A slow, soft piano piece of a little over two minutes.",
    "hum": "Deep, still tones, like a big quiet machine.", "pad": "A warm chord tuned to 432 Hz.", "beat": "One tone in each ear, 10 Hz apart. Only works on headphones.",
}


def read(path):
    y, rate = sf.read(path, always_2d=True)
    y = y if rate == SR else signal.resample(y, len(y) * SR // rate)
    return (y if y.shape[1] == 2 else np.repeat(y, 2, 1)).T


def mp3(y, rate="128k"):
    pcm = (np.clip(y.T, -1, 1) * 32767).astype("<i2").tobytes()
    run = subprocess.run(["ffmpeg", "-v", "error", "-f", "s16le", "-ar", str(SR), "-ac", "2", "-i", "-", "-map_metadata", "-1",
                          "-c:a", "libmp3lame", "-b:a", rate, "-joint_stereo", "0", "-f", "mp3", "-"], input=pcm, capture_output=True, check=True)
    return base64.b64encode(run.stdout).decode()


def hits():
    """Medium blows as the game plays them 1.5 m away: the weapon and the material together."""
    out = []
    for weapon, material in (("baseball_bat", "wood"), ("frying_pan", "metal"), ("iron_rod", "glass"), ("sledgehammer_01", "ceramic"), ("crowbar_01", "electronics"), ("baseball_bat", "stone")):
        a, b = read(AUDIO / f"Weapons/{weapon}_hit_medium_1.wav"), read(AUDIO / f"Recorded/{material}_hit_medium_02.wav")
        y = np.zeros((2, max(a.shape[1], b.shape[1])))
        y[:, :a.shape[1]] += a
        y[:, :b.shape[1]] += b
        out.append(y * .9 * .85 / 1.5)
    return out


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--out", type=pathlib.Path, default=ROOT / "Builds" / "ListeningPage" / "calm_sounds.html")
    args = p.parse_args()
    calm = json.loads((AUDIO / "Calm/calm.json").read_text(encoding="utf-8"))
    blows = hits()
    louder = .75 / max(np.abs(y).max() for y in blows)           # everything by one number, so hits and calm keep their distance
    n = int(SR * EDGE)
    sounds = []
    for s in calm["sounds"]:
        y = read(AUDIO / "Calm" / s["file"])
        source = next(x for x in calm["sources"] if x["id"] == s["source"])
        sounds.append({"id": s["id"], "name": s["name"], "say": SAY[s["id"]], "seconds": y.shape[1] / SR, "volume": s["volume"] * louder, "deep": s["deepHz"],
                       "from": f"{source['author']}, {source['licence'].replace('-1.0', '').replace('-4.0', ' 4.0').replace('CC-BY', 'CC BY')}", "data": mp3(np.concatenate([y[:, -n:], y, y[:, :n]], 1))})
    data = {"edge": EDGE, "sounds": sounds, "hits": [mp3(y * louder) for y in blows]}
    page = (HERE / "calm_page.html").read_text(encoding="utf-8").replace("/*DATA*/null", json.dumps(data, separators=(",", ":")).replace("</", "<\\/"))
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(page, encoding="utf-8")
    print(f"{args.out}: {len(page) / 1e6:.1f} MB, all {20 * np.log10(louder):.1f} dB louder than in the game")


if __name__ == "__main__":
    main()
