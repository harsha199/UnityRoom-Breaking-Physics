#!/usr/bin/env python3
"""
The Calm sound choices (Settings > Sound): one quiet stereo loop for each, in Assets/_Project/Audio/Calm, and calm.json,
which lists them with their level, where the game's filter goes when you play hard, their source and licence.

    python3 -I make_calm_sounds.py --nature DIR --piano DIR --game Assets/_Project [--only rain,piano]

  --nature  a checkout of github.com/rafaelmardojai/blanket: three of its recordings are used, see SOURCES (its
            SOUNDS_LICENSING.md names each author and licence)
  --piano   a checkout of github.com/sgossner/VCSL (CC0): the soft layer of "Grand Piano, Steinway B/Sus", octaves 1 to 5

The piano plays a piece written here (SONG). Everything else that is not a recording is made here from noise and waves.
Every loop closes on itself: made sounds are built on a circle, recordings have their end faded into their start. The
loudest moment of each is set to one level (K-weighted, as broadcasters measure it), then 'check' makes sure each stays 12 dB under a medium
hit and that the end meets the start. Needs numpy, scipy, soundfile and ffmpeg. The same every run.
"""
import argparse
import json
import pathlib
import subprocess
import tempfile

import numpy as np
import soundfile as sf
from scipy import signal

SR = 44100
LOUDEST = -20.0          # the loudest tenth of a second of every file, K-weighted, so one volume fits all
VOLUME = 0.17            # in the game, before the Ambience slider (0.7 unless moved)
AMBIENCE = 0.7
UNDER_HITS = 12.0        # dB
HERE = pathlib.Path(__file__).resolve()

SOURCES = [
    {"id": "made", "name": "Calm sounds: rain, wind, fire, hum, pad, beat; the piano piece", "author": "Made for this kit", "url": "Tools/ContentGen/audio/make_calm_sounds.py", "licence": "CC0-1.0"},
    {"id": "vcsl", "name": "Piano samples: Grand Piano, Steinway B (Versilian Community Sample Library)", "author": "Versilian Studios LLC", "url": "https://github.com/sgossner/VCSL", "licence": "CC0-1.0"},
    {"id": "stream", "name": "Stream recording (looped, filtered, mixed with wind)", "author": "gluckose", "url": "https://freesound.org/people/gluckose/sounds/333987/", "licence": "CC0-1.0"},
    {"id": "birds", "name": "Birds recording (looped, filtered, mixed with a fire)", "author": "kvgarlic", "url": "https://freesound.org/people/kvgarlic/sounds/156826/", "licence": "CC0-1.0"},
    {"id": "waves", "name": "oceanwavescrushing.wav (looped, levelled)", "author": "Luftrum", "url": "https://freesound.org/people/Luftrum/sounds/48412/", "licence": "CC-BY-4.0"},
]


# ------------------------------------------------------------------------------------------------ on a circle

def noise(rng, seconds, shape, together=0.6):
    """Two channels of noise, this loud over frequency, partly the same in both ears. Made of whole waves, so it loops."""
    n = int(SR * seconds)
    f = np.fft.rfftfreq(n, 1 / SR)
    size = np.zeros(len(f))
    size[1:] = shape(f[1:])
    both, own = (rng.normal(size=(2, len(f))) + 1j * rng.normal(size=(2, len(f))) for _ in range(2))
    y = np.fft.irfft((together * both[0] + np.sqrt(1 - together ** 2) * own) * size, n)
    return y / y.std()


def band(f, low, high, order=4):
    return 1 / np.sqrt((1 + (low / f) ** (2 * order)) * (1 + (f / high) ** (2 * order)))


def drift(rng, seconds, slowest=1, fastest=6, tilt=1.0):
    """A slow, uneven line between -1 and 1 that closes on itself: 'slowest' to 'fastest' waves in the loop."""
    t = np.arange(int(SR * seconds)) / SR
    y = sum(np.sin(2 * np.pi * (k * t / seconds + rng.random())) / k ** tilt for k in range(slowest, fastest + 1))
    return y / np.abs(y).max()


def db(x):
    return 10 ** (x / 20)


def put(out, x, at, gain=1.0, pan=0.0):
    """Adds a mono sound to the loop. What runs past the end goes on at the start. pan: -1 left, 1 right."""
    angle = (pan + 1) * np.pi / 4
    where = (int(at * SR) + np.arange(len(x))) % out.shape[1]
    np.add.at(out[0], where, x * gain * np.cos(angle) * np.sqrt(2))
    np.add.at(out[1], where, x * gain * np.sin(angle) * np.sqrt(2))


def filtered(y, shape):
    f = np.maximum(np.fft.rfftfreq(y.shape[1], 1 / SR), 1e-3)
    return np.fft.irfft(np.fft.rfft(y) * shape(f), y.shape[1])


def room(rng, y, seconds, share, dark=2500):
    """A soft hall round it, wrapped so the tail of the end is heard at the start."""
    n = y.shape[1]
    t = np.arange(int(SR * seconds * 1.5)) / SR
    tail = np.zeros((2, n))
    tail[:, :len(t)] = rng.normal(size=(2, len(t))) * 10 ** (-3 * t / seconds) * np.minimum(t / .03, 1)
    tail = filtered(tail, lambda f: band(f, 180, dark, 1))
    tail /= np.sqrt((tail ** 2).sum(1, keepdims=True))
    return y + share * np.fft.irfft(np.fft.rfft(y) * np.fft.rfft(tail), n)


def evened(y, share, reach=.25):
    """Holds back what is louder than usual by this share of its excess (in dB), looking 'reach' seconds round each moment."""
    n = y.shape[1]
    w = np.zeros(n)
    k = np.hanning(2 * int(SR * reach) + 1)
    w[:len(k)] = k / k.sum()
    power = np.fft.irfft(np.fft.rfft((k_weighted(np.concatenate([y, y], 1))[:, n:] ** 2).sum(0)) * np.fft.rfft(np.roll(w, -(len(k) // 2))), n)
    over = np.maximum(power / np.mean(power), 1)
    return y * over ** (-share / 2)


def loop(y, start, seconds, blend):
    """A piece of a recording whose last seconds fade into the ones just before its start."""
    n, b, a = int(SR * seconds), int(SR * blend), int(SR * start)
    out = y[:, a:a + n].copy()
    t = np.linspace(0, np.pi / 2, b)
    out[:, -b:] = out[:, -b:] * np.cos(t) + y[:, a - b:a] * np.sin(t)
    return out


def recording(folder, name):
    y, rate = sf.read(pathlib.Path(folder) / "data/resources/sounds" / f"{name}.ogg")
    assert rate == SR
    return y.T


# ------------------------------------------------------------------------------------------------ the sounds

def rain(rng, _):
    """Pink noise, and thousands of drops: ticks on leaves, and a few that plop."""
    T = 40
    y = noise(rng, T, lambda f: f ** -0.5 * band(f, 120, 9000, 1)) * db(1.2 * drift(rng, T))
    drops = np.zeros((2, int(SR * T)))
    for at in rng.uniform(0, T, 90 * T):
        length = rng.uniform(.002, .009)
        t = np.arange(int(SR * length * 5)) / SR
        tick = np.sin(2 * np.pi * rng.uniform(1200, 5200) * t + rng.uniform(0, 6)) * np.exp(-t / length)
        put(drops, tick, at, .16 * rng.lognormal(0, .7), rng.uniform(-.9, .9))
    for at in rng.uniform(0, T, 5 * T):
        length = rng.uniform(.012, .03)
        t = np.arange(int(SR * length * 6)) / SR
        low = rng.uniform(420, 1100)
        plop = np.sin(2 * np.pi * low * (t + 4 * t ** 2)) * np.exp(-t / length) * np.minimum(t / .002, 1)
        put(drops, plop, at, .16 * rng.lognormal(0, .5), rng.uniform(-.8, .8))
    return y + room(rng, drops, .5, .5, 5000)


def rumble(rng, _):
    """Brown noise. Its lowest part is bent a little, which adds the higher tones a phone can play."""
    T = 24
    low = noise(rng, T, lambda f: band(f, 38, 110, 2) / f)
    bent = filtered(np.tanh(1.6 * low + .5), lambda f: band(f, 150, 700, 2))
    y = noise(rng, T, lambda f: band(f, 40, 1600, 1) / f) + .9 * bent / bent.std() * db(-1)
    return y * db(1.5 * drift(rng, T, 1, 5))


def wind_stream(rng, sources):
    """A real stream in the woods, and wind in the middle of the range (green noise) that moves about."""
    T = 60
    water = filtered(loop(recording(sources.nature, "stream"), 20, T, 5), lambda f: band(f, 260, 9000, 2))
    wind = np.zeros((2, int(SR * T)))
    height = drift(rng, T, 2, 11, .6)                    # how high and strong the wind is now
    for i, centre in enumerate((180, 260, 370, 520, 740, 1050)):
        part = noise(rng, T, lambda f: np.exp(-.5 * (np.log2(f / centre) / .3) ** 2) / np.sqrt(f))
        near = np.exp(-.5 * ((i / 5 * 2 - 1 - height) / .55) ** 2)
        wind += part * near * db(4 * height)
    return evened(water / water.std() + .55 * wind / wind.std(), .6)


def fire_birds(rng, sources):
    """A small fire: a low flutter, crackle in bursts, a few pops. Real birds, some way off."""
    T = 91
    flicker = drift(rng, T, 8, 400, .5)                  # 1/f: long and short changes alike
    y = noise(rng, T, lambda f: band(f, 70, 420, 1) / f ** .5) * db(5 * flicker)
    heat = np.maximum(0, drift(rng, T, 3, 60, .5) + .35)
    chance = np.cumsum(heat) / heat.sum()
    crackle = np.zeros((2, int(SR * T)))
    for u in rng.random(13 * T):
        at = np.searchsorted(chance, u) / SR
        length = rng.uniform(.0008, .005)
        t = np.arange(int(SR * length * 6)) / SR
        snap = signal.lfilter([1, -.7], [1], rng.normal(size=len(t))) * np.exp(-t / length)
        put(crackle, snap, at, .22 * rng.lognormal(0, .8), rng.uniform(-.5, .5))
    for at in rng.uniform(0, T, T // 5):
        t = np.arange(int(SR * .12)) / SR
        pop = np.sin(2 * np.pi * rng.uniform(180, 420) * t * (1 - .8 * t)) * np.exp(-t / rng.uniform(.012, .03)) + .4 * rng.normal(size=len(t)) * np.exp(-t / .004)
        put(crackle, pop, at, .8 * rng.uniform(.5, 1), rng.uniform(-.4, .4))
    crackle = filtered(np.clip(crackle, -3, 3), lambda f: band(f, 100, 6500, 1))
    birds = filtered(loop(recording(sources.nature, "birds"), 25, T, 6), 
                     lambda f: band(f, 1500, 6200, 3) * (1 - .96 * np.exp(-.5 * ((f - 4820) / 190) ** 2)))   # without the hum below and a cricket's steady whine
    birds = evened(birds, .6, .12)                       # the nearest calls held back
    crackle = evened(crackle, .5, .05)                   # and the hardest snaps
    return evened(y * db(-7) + crackle * 1.5 + room(rng, birds / birds.std() * .28, 1.6, .7, 5000), .55, .1)


def waves(rng, sources):
    """A real shore."""
    y = filtered(loop(recording(sources.nature, "waves"), 8, 100, 6), lambda f: band(f, 60, 9000, 1))
    return evened(evened(y, .5, 1.0), .4)                # they still come and go, but the biggest don't jump out


def tones(rng, T, parts, sway, spread=1.0):
    """Steady tones, each a pair a hair apart so it breathes. parts: (Hz, dB). Every tone fits the loop a whole number of times."""
    t = np.arange(int(SR * T)) / SR
    y = np.zeros((2, len(t)))
    for hz, level in parts:
        for side in (-1, 1):
            exact = round((hz + side * rng.uniform(.04, .12)) * T) / T
            for ear in (0, 1):
                y[ear] += db(level) * np.sin(2 * np.pi * exact * t + rng.uniform(0, 2 * np.pi) * (spread if ear else 1)) * db(sway * drift(rng, T, 1, 3))
    return y


def hum(rng, _):
    """50 to 150 Hz, and quieter tones above them so that a phone plays something too."""
    T = 20
    y = tones(rng, T, [(50, -8), (75, -4), (100, 0), (150, -2), (200, -7), (225, -9), (300, -5), (400, -10), (450, -9), (600, -13), (800, -20)], 2.5)
    return y + noise(rng, T, lambda f: band(f, 60, 400, 1) / f) * .06


def pad(rng, _):
    """An open chord on 432 Hz: A, E, C sharp, in whole ratios, each tone swelling by itself."""
    parts = [(108, -3), (162, -6), (216, 0), (270, -7), (324, -4), (432, -3), (540, -13), (648, -12), (864, -16), (1296, -24)]
    T = 40
    y = tones(rng, T, parts, 4)
    return room(rng, y + noise(rng, T, lambda f: np.exp(-.5 * (np.log2(f / 432) / .5) ** 2)) * .05, 3, .5)


def beat(rng, _):
    """One tone in each ear, 10 Hz apart (200 and 210 Hz, and softer an octave down and a fifth up), over a little soft noise."""
    T = 16
    t = np.arange(int(SR * T)) / SR
    y = noise(rng, T, lambda f: f ** -.5 * band(f, 80, 1200, 1), 1.0) * .16
    for hz, level in ((200, 0), (100, -7), (300, -13)):
        for ear in (0, 1):
            y[ear] += db(level) * np.sin(2 * np.pi * (hz + 10 * ear) * t)
    return y


# The piano piece: 32 slow bars of four beats, in F, in four phrases (one, one again but changed, another, and home).
# A chord is what the left hand breaks upwards; a tune note is (beat, key). Middle C is 60.
CHORDS = {"F": (41, 48, 57, 64), "Am": (45, 52, 60, 67), "Dm": (38, 45, 53, 64), "Bb": (46, 53, 62, 69), "F/A": (45, 53, 60, 64),
          "Csus": (36, 43, 55, 62), "C": (36, 43, 55, 64), "Gm": (43, 50, 58, 69)}
SONG = [
    ("F", [(1, 72), (2.5, 69)]), ("Am", [(1, 67), (3, 64)]), ("Dm", [(.5, 65), (1.5, 69), (3, 72)]), ("Bb", [(1, 74), (2.5, 72)]),
    ("F/A", [(1, 69), (2, 72), (3, 76)]), ("Csus", [(1, 74), (3, 67)]), ("Bb", [(.5, 69), (2, 65)]), ("C", [(1, 67)]),
    ("F", [(1, 76), (2.5, 72)]), ("Am", [(1.5, 67)]), ("Dm", [(.5, 69), (2, 77), (3, 76)]), ("Bb", [(1, 74), (3, 69)]),
    ("F/A", [(1, 72)]), ("Csus", [(1, 67), (2, 69), (3, 74)]), ("Bb", [(1, 72), (2.5, 69)]), ("Csus", [(1, 67)]),
    ("Dm", [(1, 77), (2, 76), (3, 72)]), ("Bb", [(1, 74)]), ("Gm", [(1, 70), (2, 74), (3, 77)]), ("Csus", [(1, 74), (2.5, 72)]),
    ("Am", [(1, 76), (3, 79)]), ("Dm", [(1, 77), (2.5, 72)]), ("Bb", [(1, 74), (2, 72), (3, 69)]), ("Csus", [(1.5, 67)]),
    ("F", [(2, 72)]), ("Am", [(1, 64)]), ("Dm", [(1, 69), (3, 65)]), ("Bb", [(1, 74), (2, 77)]),
    ("F/A", [(1, 76)]), ("Csus", [(1.5, 74), (3, 72)]), ("Bb", [(1, 69)]), ("C", [(2, 67)]),
]
BEAT = 1.05


def piano(rng, sources):
    folder = pathlib.Path(sources.piano) / "Chordophones/Zithers/Grand Piano, Steinway B/Sus"
    names = {"C": 0, "D": 2, "E": 4, "F#": 6, "G#": 8, "A#": 10}
    keys = {}
    for path in folder.glob("*_vl2_rr1.wav"):
        name = path.stem.split("_")[3]
        keys[12 * (int(name[-1]) + 1) + names[name[:-1]]] = path
    kept = {}

    def note(key, strength, held):
        near = min(keys, key=lambda k: (abs(k - key), k))
        if near not in kept:
            y, rate = sf.read(keys[near])
            assert rate == SR
            y = y[:SR * 14].mean(1)
            pitch = np.fft.rfft(y[4000:4000 + SR * 2] * np.hanning(SR * 2))
            hz = 440 * 2 ** ((near - 69) / 12)
            around = lambda x: np.abs(pitch[int(2 * x * .985):int(2 * x * 1.015) + 2]).max()
            assert around(hz) > 4 * around(hz * 2 ** (1 / 12 * 2.5)), f"{keys[near].name} is not {hz:.0f} Hz"
            kept[near] = y
        y, ratio = kept[near], 2 ** ((key - near) / 12)
        y = np.interp(np.arange(0, len(y) - 1, ratio), np.arange(len(y)), y)
        t = np.arange(len(y)) / SR
        y = y * np.exp(-np.maximum(0, t - held) / .6) * np.minimum(t / .006, 1)         # the pedal lifts, the hammer is felt
        b, a = signal.butter(2, 900 + 1500 * strength, fs=SR)
        return signal.lfilter(b, a, y[:int(SR * (held + 4))]) * strength

    T = len(SONG) * 4 * BEAT
    out = np.zeros((2, int(round(SR * T))))
    late = lambda: rng.normal(0, .012)
    for bar, (chord, tune) in enumerate(SONG):
        start = bar * 4 * BEAT
        swell = 1 + .12 * np.sin(2 * np.pi * (bar % 8) / 8 - 1)
        for i, key in enumerate(CHORDS[chord]):
            at = (0, .5, 1, 2)[i] if bar % 8 != 7 else (0, .5, 1.5, 3)[i]
            put(out, note(key, (.62, .42, .4, .36)[i] * swell * rng.uniform(.92, 1.08), (4.2 - at) * BEAT), start + at * BEAT + .03 + late(), 1, (key - 62) / 60)
        for i, (at, key) in enumerate(tune):
            end = (tune[i + 1][0] if i + 1 < len(tune) else 4.6) - at
            put(out, note(key, .74 * swell * rng.uniform(.9, 1.08), end * BEAT + .5), start + at * BEAT + .045 + late(), 1, (key - 62) / 60)
    return evened(room(rng, out, 2.8, .6), .5, .12)


# id, the menu's name, the maker, where the filter goes when you play hard (Hz), what it is made of
STEADY = ("hum", "pad", "beat")   # nothing in them above 3 kHz, and pure tones show every rounding: kept as WAV at half the rate
SOUNDS = [
    ("rain", "Rain", rain, 900, "made"), ("rumble", "Deep rumble", rumble, 220, "made"), ("wind_stream", "Wind and stream", wind_stream, 1000, "stream"),
    ("fire_birds", "Fire and birds", fire_birds, 700, "birds"), ("waves", "Ocean waves", waves, 1000, "waves"), ("piano", "Piano", piano, 420, "vcsl"),
    ("hum", "Soft hum", hum, 180, "made"), ("pad", "Warm pad", pad, 260, "made"), ("beat", "Alpha beat", beat, 220, "made"),
]


# ------------------------------------------------------------------------------------------------ measuring

def k_weighted(y):
    """ITU-R BS.1770's ear weighting at 44.1 kHz, by its two filters' formulas."""
    def shelf(f0, gain, q):
        k, v = np.tan(np.pi * f0 / SR), 10 ** (gain / 20)
        vb = v ** .4996667741545416
        a = 1 + k / q + k * k
        return [(v + vb * k / q + k * k) / a, 2 * (k * k - v) / a, (v - vb * k / q + k * k) / a], [1, 2 * (k * k - 1) / a, (1 - k / q + k * k) / a]
    b, a = shelf(1681.974450955533, 3.999843853973347, .7071752369554196)
    y = signal.lfilter(b, a, y)
    k, q = np.tan(np.pi * 38.13547087602444 / SR), .5003270373238773
    d = 1 + k / q + k * k
    return signal.lfilter([1, -2, 1], [1, 2 * (k * k - 1) / d, (1 - k / q + k * k) / d], y)


def loudest(y, window=.1):
    """The loudest tenth of a second, dB, both ears together."""
    p = (k_weighted(np.atleast_2d(y)) ** 2).sum(0)
    n = int(SR * window)
    return 10 * np.log10(max(np.convolve(p, np.ones(n) / n, "valid").max() if len(p) > n else p.mean() * len(p) / n, 1e-12))


def loudness(y):
    return 10 * np.log10((k_weighted(np.concatenate([y, y], 1))[:, y.shape[1]:] ** 2).sum(0).mean())


def medium_hits(game):
    """What the game plays for a medium blow, 1.5 m away, sliders as they come: the quietest weapon on each material, dB."""
    folder, out = pathlib.Path(game) / "Audio/Recorded", {}
    weapons = {}
    for path in sorted((pathlib.Path(game) / "Audio/Weapons").glob("*_hit_medium_?.wav")):
        weapons.setdefault(path.name.split("_hit_")[0], []).append(loudest(sf.read(path)[0]))
    weapon = min(np.mean(v) for v in weapons.values())
    for s in json.loads((folder / "sounds.json").read_text(encoding="utf-8"))["sounds"]:
        if s["id"].endswith(".hit") and s["layer"] == "medium":
            levels = [loudest(sf.read(folder / f)[0]) for f in s["files"]]
            both = 10 * np.log10(10 ** (np.mean(levels) / 10) + 10 ** (weapon / 10))
            out[s["id"][:-4]] = both + 20 * np.log10(.9 * .85 / 1.5)     # SoundSet volume, SoundChoice.Volume, distance
    return out


def check(name, y, game_gain, hits):
    peak = loudest(y) + 20 * np.log10(game_gain)
    quietest = min(hits, key=hits.get)
    under = hits[quietest] - peak
    bend = np.abs(np.diff(np.concatenate([y[:, -SR:], y], 1), 2)).max(0)          # how sharply the wave turns: a click is a corner
    corner, usual = bend[SR - 66:SR + 64].max(), max(bend[SR + 64:].max(), .02 * y.std())
    b, a = signal.butter(2, 400, "high", fs=SR)
    phone = loudness(signal.lfilter(b, a, y)) + 20 * np.log10(game_gain)
    print(f"{name:12s} {y.shape[1] / SR:6.1f} s  loudest moment {peak:6.1f} dB, {under:4.1f} under the quietest medium hit ({quietest}); on a phone speaker {phone:6.1f}; "
          f"on average {loudness(y) + 20 * np.log10(game_gain):.1f}; join {corner / usual:.2f} of the sharpest corner; peak {np.abs(y).max():.2f}")
    assert under >= UNDER_HITS, f"{name} is too loud"
    assert corner <= usual, f"{name} clicks where it loops"
    assert np.abs(y).max() < .98, name


def file_of(name):
    return f"calm_{name}." + ("wav" if name in STEADY else "ogg")


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--nature", required=True)
    p.add_argument("--piano", required=True)
    p.add_argument("--game", required=True, type=pathlib.Path)
    p.add_argument("--only", default="")
    args = p.parse_args()
    out = args.game / "Audio" / "Calm"
    out.mkdir(parents=True, exist_ok=True)
    hits = medium_hits(args.game)
    print("medium hits:", ", ".join(f"{k} {v:.1f}" for k, v in sorted(hits.items(), key=lambda x: x[1])))
    total = 0
    for i, (name, _, make, _, _) in enumerate(SOUNDS):
        path = out / file_of(name)
        if not args.only or name in args.only.split(","):
            y = make(np.random.default_rng([25, i]), args)
            y = y * db(LOUDEST - loudest(np.concatenate([y, y[:, :SR]], 1)))
            if name in STEADY:
                sf.write(path, signal.resample(y, y.shape[1] // 2, axis=1).T, SR // 2, subtype="PCM_16")
            else:
                with tempfile.TemporaryDirectory() as tmp:
                    sf.write(f"{tmp}/a.wav", y.T, SR, subtype="PCM_24")
                    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", f"{tmp}/a.wav", "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact",
                                    "-c:a", "libvorbis", "-q:a", "6", str(path)], check=True)
        back, rate = sf.read(path)
        back = back.T if rate == SR else signal.resample(back, len(back) * 2).T
        decoded = subprocess.run(["ffmpeg", "-v", "error", "-i", str(path), "-f", "s16le", "-"], check=True, capture_output=True).stdout
        assert len(decoded) // 4 == back.shape[1] * rate // SR, f"{name}: two decoders disagree about its length, so one of them would leave a gap"
        check(name, back, VOLUME * AMBIENCE, hits)
        total += path.stat().st_size
    listed = [{"id": n, "name": title, "file": file_of(n), "volume": VOLUME, "deepHz": deep, "source": source,
               "licence": next(s["licence"] for s in SOURCES if s["id"] == source)} for n, title, _, deep, source in SOUNDS]
    (out / "calm.json").write_text(json.dumps({"version": 1, "sources": SOURCES, "sounds": listed}, indent=1) + "\n", encoding="utf-8", newline="\n")
    print(f"{len(SOUNDS)} loops, {total / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
