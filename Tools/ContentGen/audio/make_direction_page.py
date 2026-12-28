#!/usr/bin/env python3
"""
The headphone page: does a sound behind you sound behind? Ten sounds from ahead, behind, left or right, and one tap each
(goal: 8 of 10). Also a sound that walks round you once, as the game was before and as it is on headphones now.

It puts the game's own recordings through the same Steam Audio library and settings as the game (HeadphoneSound.cs), so
the page can be judged before there is a build. Without the room's reverb, and nothing turns when you turn your head, so
the game itself should be a little easier. One file, sounds inside. The words and the looks are in direction_page.html.

Run:  python3 Tools/ContentGen/audio/make_direction_page.py --library .../libphonon.so [--out FILE]
      (needs numpy and ffmpeg; on Windows the library is Assets/Plugins/SteamAudio/Binaries/Windows/x86_64/phonon.dll)
"""
import argparse
import base64
import ctypes as ct
import json
import pathlib
import subprocess

import numpy as np

import make_weapon_voices as V

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SR, FRAME = V.SR, 256
VOLUME = 0.75            # HeadphoneSound.Volume
VERSION = 4 << 16 | 8 << 8 | 1
SIDES = {"ahead": 0, "right": 90, "behind": 180, "left": 270}


class Context(ct.Structure):
    _fields_ = [("version", ct.c_uint32), ("log", ct.c_void_p), ("allocate", ct.c_void_p), ("free", ct.c_void_p), ("simd", ct.c_int), ("flags", ct.c_int)]


class Audio(ct.Structure):
    _fields_ = [("rate", ct.c_int32), ("frame", ct.c_int32)]


class Hrtf(ct.Structure):
    _fields_ = [("type", ct.c_int), ("file", ct.c_char_p), ("data", ct.c_void_p), ("size", ct.c_int), ("volume", ct.c_float), ("norm", ct.c_int)]


class Effect(ct.Structure):
    _fields_ = [("hrtf", ct.c_void_p)]


class Where(ct.Structure):
    _fields_ = [("x", ct.c_float), ("y", ct.c_float), ("z", ct.c_float), ("interpolation", ct.c_int), ("blend", ct.c_float), ("hrtf", ct.c_void_p), ("delays", ct.c_void_p)]


class Buffer(ct.Structure):
    _fields_ = [("channels", ct.c_int32), ("samples", ct.c_int32), ("data", ct.POINTER(ct.POINTER(ct.c_float)))]


class Head:
    def __init__(self, library):
        self.lib = ct.CDLL(str(library))
        self.context, self.hrtf, self.audio = ct.c_void_p(), ct.c_void_p(), Audio(SR, FRAME)
        self.do("iplContextCreate", ct.byref(Context(version=VERSION)), ct.byref(self.context))
        self.do("iplHRTFCreate", self.context, ct.byref(self.audio), ct.byref(Hrtf(volume=VOLUME)), ct.byref(self.hrtf))

    def do(self, name, *args):
        error = getattr(self.lib, name)(*args)
        assert error == 0, f"{name}: error {error}"

    def place(self, x, degrees):
        """The sound at this angle, clockwise from straight ahead: one number, or one for every 256 samples. Two channels."""
        blocks = -(-(len(x) + 4 * FRAME) // FRAME)
        x = np.pad(x, (0, blocks * FRAME - len(x))).astype(np.float32)
        turn = np.radians(np.broadcast_to(degrees, blocks))
        out, block = np.zeros((2, len(x)), np.float32), np.zeros(FRAME, np.float32)
        heard = np.zeros((2, FRAME), np.float32)
        pointer = lambda a: a.ctypes.data_as(ct.POINTER(ct.c_float))
        into, back = (ct.POINTER(ct.c_float) * 1)(pointer(block)), (ct.POINTER(ct.c_float) * 2)(pointer(heard[0]), pointer(heard[1]))
        effect = ct.c_void_p()
        self.do("iplBinauralEffectCreate", self.context, ct.byref(self.audio), ct.byref(Effect(self.hrtf)), ct.byref(effect))
        for b in range(blocks):
            block[:] = x[b * FRAME:(b + 1) * FRAME]
            where = Where(np.sin(turn[b]), 0, -np.cos(turn[b]), 1, 1, self.hrtf, None)       # 1: bilinear, as the game asks for
            self.lib.iplBinauralEffectApply(effect, ct.byref(where), ct.byref(Buffer(1, FRAME, into)), ct.byref(Buffer(2, FRAME, back)))
            out[:, b * FRAME:(b + 1) * FRAME] = heard
        self.lib.iplBinauralEffectRelease(ct.byref(effect))
        return out


def plain(x, degrees):
    """Left and right only, equal power, as on the speaker."""
    turn = np.radians(np.interp(np.arange(len(x)), np.linspace(0, len(x), np.size(degrees)), degrees))
    side = (np.sin(turn) + 1) * np.pi / 4
    return np.stack([x * np.cos(side), x * np.sin(side)])


def join(*parts):
    out = np.zeros(max(int(SR * at) + len(x) for x, at, _ in parts))
    for x, at, gain in parts:
        out[int(SR * at):int(SR * at) + len(x)] += gain * x
    return out


def sounds():
    rec, made = V.recorded, V.make()
    twice = lambda x, gap: join((x, 0, 1), (x, gap, 1))      # two chances to place it
    return {
        "Breaking glass": twice(join((rec("glass_break_heavy_01"), 0, .8), (rec("glass_break_light_02"), .05, .5)), 1.0),
        "Breaking wood": twice(rec("wood_break_heavy_02"), 1.0),
        "A pan on metal": twice(join((made["frying_pan_hit_heavy_1"], 0, .6), (rec("metal_hit_heavy_01"), 0, .7)), 1.0),
        "Breaking porcelain": twice(rec("ceramic_break_heavy_01"), 1.0),
        "A bat on wood": twice(join((made["baseball_bat_hit_heavy_1"], 0, .7), (rec("wood_hit_heavy_02"), 0, .6)), .8),
        "Falling pieces": join(*[(rec(f"glass_debris_any_{1 + i % 4:02d}"), .17 * i, .9) for i in range(9)]),
    }


def mp3(y):
    pcm = (np.clip(y.T, -1, 1) * 32767).astype("<i2").tobytes()
    run = subprocess.run(["ffmpeg", "-v", "error", "-f", "s16le", "-ar", str(SR), "-ac", "2", "-i", "-", "-map_metadata", "-1",
                          "-c:a", "libmp3lame", "-b:a", "160k", "-joint_stereo", "0", "-f", "mp3", "-"], input=pcm, capture_output=True, check=True)
    return base64.b64encode(run.stdout).decode()


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--library", type=pathlib.Path, required=True)
    p.add_argument("--out", type=pathlib.Path, default=ROOT / "Builds" / "ListeningPage" / "headphone_sounds.html")
    args = p.parse_args()
    head = Head(args.library)
    clips, leans = {}, []
    for name, x in sounds().items():
        placed = {side: head.place(x, angle) for side, angle in SIDES.items()}
        lean = [np.subtract(*map(heard_db, placed[side])) * sign for side, sign in (("left", 1), ("right", -1))]
        assert min(lean) > 2, f"{name}: the near ear is only {lean} dB louder"
        leans += lean
        loud = .9 / max(np.abs(y).max() for y in placed.values())        # one gain for all four, so loudness is no hint of ours
        clips[name] = {side: y * loud for side, y in placed.items()}
    steps = join(*[(V.recorded(f"wood_hit_medium_{1 + i % 3:02d}"), .45 * i, .8) for i in range(18)])
    blocks = len(steps) // FRAME + 1
    round_you = np.linspace(0, 360, blocks + 5)[:-(-(len(steps) + 4 * FRAME) // FRAME)]
    walk = {"now": head.place(steps, round_you), "before": plain(steps, np.linspace(0, 360, 400))}
    walk = {k: y * .8 / np.abs(y).max() for k, y in walk.items()}
    data = {"clips": {n: {s: mp3(y) for s, y in c.items()} for n, c in clips.items()}, "walk": {k: mp3(y) for k, y in walk.items()}}
    page = (HERE / "direction_page.html").read_text(encoding="utf-8").replace("/*DATA*/null", json.dumps(data, separators=(",", ":")).replace("</", "<\\/"))
    print("the near ear is louder by", ", ".join(f"{l:.0f}" for l in leans), "dB")
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(page, encoding="utf-8")
    print(f"{args.out}: {len(page) / 1e6:.1f} MB; ahead against behind differ by " + ", ".join(f"{np.abs(spectrum(c['ahead']) - spectrum(c['behind'])).mean():.1f}" for c in clips.values()) + " dB over the bands")


def heard_db(x):
    """How loud it is to an ear (A-weighted). The library's head data is the wrong way round under about 150 Hz: the far ear
    gets up to 5 dB more bass. Ears hardly place sounds by bass, but a plain sum would be fooled by a thud."""
    f = np.maximum(np.fft.rfftfreq(len(x), 1 / SR), 1)
    a = 12194 ** 2 * f ** 4 / ((f ** 2 + 20.6 ** 2) * np.sqrt((f ** 2 + 107.7 ** 2) * (f ** 2 + 737.9 ** 2)) * (f ** 2 + 12194 ** 2))
    return 10 * np.log10(np.sum(np.abs(np.fft.rfft(x)) ** 2 * a ** 2) + 1e-9)


def spectrum(y):
    """Third octaves from 200 Hz to 16 kHz, both ears together, in dB."""
    p, f = (np.abs(np.fft.rfft(y)) ** 2).sum(0), np.fft.rfftfreq(y.shape[1], 1 / SR)
    edges = 200 * 2 ** (np.arange(20) / 3)
    return np.array([10 * np.log10(p[(f >= a) & (f < b)].sum() + 1e-9) for a, b in zip(edges, edges[1:])])


if __name__ == "__main__":
    main()
