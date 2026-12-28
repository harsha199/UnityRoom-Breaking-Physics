#!/usr/bin/env python3
"""
Builds the kit's recorded sounds (spec 6.9) from the Kenney "Impact Sounds" pack (CC0) and Meta's Oculus Audio Pack 1
(CC BY 4.0). Reads sound_list.json (made by make_sound_list.py), which says for every sound id and layer how each take is
made: a recording trimmed and normalised, or several recordings layered, pitched and filtered (a glass break is a real
bottle break plus a spray of real micro-impacts). Writes 16-bit 44.1 kHz WAVs (mono; the room tone stays stereo), each
trimmed of leading silence and normalised to -1 dBFS peak, and sounds.json describing them.

    python -I build_sounds.py --kenney DIR --meta DIR --list sound_list.json --out DIR

DIR is where the pack's files were exported (see the kit's docs). Run it again and the output is byte-for-byte the same:
every random choice has a seed.
"""
import argparse
import json
import os
import sys

import numpy as np
import soundfile as sf
from scipy import signal

SR = 44100
PEAK_DB = -1.0

# A harder blow is louder and heavier. Takes are not all pushed to the same peak: the heavy layer peaks at -1 dBFS, the
# medium 3 dB under it and the light 6 dB under that, and the weight of each layer's low end is shaped to match (a light
# tap loses some of its lows, a heavy blow gains body). The game then scales every sound again by how hard the blow was.
# A break's light layer is a dense spray of tiny hits, which reads louder than a single tap at the same peak, so it sits lower.
LAYER_PEAK_DB = {"light": -9.0, "medium": -4.0, "heavy": -1.0, "any": -1.0}
BREAK_LIGHT_PEAK_DB = -11.0
# Share of the sound's own lows (below ~300 Hz) taken out or added back; a break has more body than a hit.
LAYER_BODY = {"light": -0.5, "medium": 0.0, "heavy": 0.7}
BREAK_BODY = {"light": -0.8, "medium": 0.8, "heavy": 1.3}


def db(x):
    return 10.0 ** (x / 20.0)


# ---------------------------------------------------------------- reading

class Library:
    def __init__(self, roots):
        self.roots = roots          # source id -> directory holding the .ogg files
        self.cache = {}
        self.index = {}             # source id -> sorted list of file stems
        for sid, root in roots.items():
            names = []
            for dirpath, _, files in os.walk(root):
                for f in files:
                    if f.lower().endswith(".ogg"):
                        names.append(os.path.join(dirpath, f))
            self.index[sid] = sorted(names)

    def expand(self, ref):
        """'kenney:impact_glass_light_*' -> every matching file's reference; a plain reference gives itself."""
        sid, name = ref.split(":", 1)
        if "*" not in name:
            return [ref]
        prefix = name.split("*")[0]
        hits = [os.path.splitext(os.path.basename(p))[0] for p in self.index[sid] if os.path.basename(p).startswith(prefix)]
        if not hits:
            raise SystemExit(f"nothing matches {ref}")
        return [f"{sid}:{h}" for h in hits]

    def load(self, ref, stereo=False):
        key = (ref, stereo)
        if key in self.cache:
            return self.cache[key]
        sid, name = ref.split(":", 1)
        path = next((p for p in self.index[sid] if os.path.splitext(os.path.basename(p))[0] == name), None)
        if path is None:
            raise SystemExit(f"missing source file {ref}")
        data, rate = sf.read(path, dtype="float64", always_2d=True)
        if rate != SR:
            data = signal.resample_poly(data, SR, rate, axis=0)
        if stereo:
            data = data if data.shape[1] >= 2 else np.repeat(data, 2, axis=1)
            data = data[:, :2]
        else:
            data = data.mean(axis=1)
        self.cache[key] = data
        return data


# ---------------------------------------------------------------- dsp helpers

def trim_start(y, floor_db=-42.0, pre=0.002):
    mono = np.abs(y) if y.ndim == 1 else np.abs(y).max(axis=1)
    peak = mono.max()
    if peak <= 0:
        return y
    idx = np.argmax(mono >= peak * db(floor_db))
    return y[max(0, idx - int(pre * SR)):]


def trim_end(y, floor_db=-60.0, fade=0.02):
    mono = np.abs(y) if y.ndim == 1 else np.abs(y).max(axis=1)
    peak = mono.max()
    if peak <= 0:
        return y
    idx = len(mono) - np.argmax(mono[::-1] >= peak * db(floor_db))
    y = y[:min(len(y), idx + int(fade * SR))]
    return fade_out(y, fade)


def fade_out(y, seconds):
    n = min(len(y), int(seconds * SR))
    if n <= 0:
        return y
    ramp = np.linspace(1.0, 0.0, n)
    y = y.copy()
    y[-n:] *= ramp if y.ndim == 1 else ramp[:, None]
    return y


def pitch_shift(y, ratio):
    """Plays the recording 'ratio' times faster (pitch and speed together, as a tape would)."""
    if abs(ratio - 1.0) < 1e-4:
        return y
    from fractions import Fraction
    f = Fraction(ratio).limit_denominator(200)
    return signal.resample_poly(y, f.denominator, f.numerator, axis=0)


def filt(y, kind, hz, order=4):
    sos = signal.butter(order, hz, btype=kind, fs=SR, output="sos")
    return signal.sosfiltfilt(sos, y, axis=0)


def peak_of(y):
    return float(np.abs(y).max()) if len(y) else 0.0


def normalise(y, peak_db=PEAK_DB):
    p = peak_of(y)
    return y if p <= 0 else y * (db(peak_db) / p)


def shape_body(y, amount, hz=300.0):
    """Adds (amount > 0) or removes (amount < 0) a share of the part of the sound below 'hz'."""
    if amount == 0.0:
        return y
    return y + amount * filt(y, "lowpass", hz, order=2)


def make_loop(y, fade=0.25):
    """Seamless loop: the last 'fade' seconds are cross-faded into the first, then dropped."""
    n = int(fade * SR)
    if len(y) <= 2 * n:
        return y
    body = y[:len(y) - n].copy()
    a = np.linspace(0.0, 1.0, n)
    tail = y[len(y) - n:]
    head = body[:n]
    mixed = head * (a if y.ndim == 1 else a[:, None]) + tail * ((1 - a) if y.ndim == 1 else (1 - a)[:, None])
    body[:n] = mixed
    return body


def place(into, y, at):
    start = int(at * SR)
    end = start + len(y)
    if end > len(into):
        pad = np.zeros((end - len(into),) + into.shape[1:])
        into = np.concatenate([into, pad], axis=0)
    into[start:end] += y
    return into


# ---------------------------------------------------------------- recipes

class Renderer:
    def __init__(self, lib):
        self.lib = lib
        self.used = set()

    def render(self, spec, rng):
        t = spec.get("type", "file")
        if t == "file":
            self.used.add(spec["file"].split(":")[0])
            y = self.lib.load(spec["file"], stereo=spec.get("stereo", False))
            if spec.get("from") or spec.get("to"):
                y = y[int(spec.get("from", 0) * SR): int(spec.get("to", len(y) / SR) * SR)]
        elif t == "cluster":
            y = self.cluster(spec, rng)
        elif t == "mix":
            y = np.zeros(1)
            for part in spec["parts"]:
                p = self.render(part, rng)
                p = p * db(part.get("level_db", 0.0))
                y = place(y, p, part.get("at", 0.0))
        elif t == "noise":
            y = self.noise(spec, rng)
        else:
            raise SystemExit(f"unknown recipe type {t}")
        return self.post(spec, y)

    def post(self, spec, y):
        if "pitch" in spec:
            y = pitch_shift(y, spec["pitch"])
        if "highpass" in spec:
            y = filt(y, "highpass", spec["highpass"])
        if "lowpass" in spec:
            y = filt(y, "lowpass", spec["lowpass"])
        if spec.get("trim", False):
            y = trim_end(trim_start(y))
        if "max_seconds" in spec:
            y = y[:int(spec["max_seconds"] * SR)]
        if "fade_out" in spec:
            y = fade_out(y, spec["fade_out"])
        if "gain_db" in spec:
            y = y * db(spec["gain_db"])
        return y

    def cluster(self, spec, rng):
        """A burst of real micro-impacts: n hits of files from the pool, thinning and quietening over 'span' seconds."""
        pool = []
        for ref in spec["pool"]:
            pool += self.lib.expand(ref)
        n, span, decay = spec["n"], spec["span"], spec.get("decay", 3.0)
        lo, hi = spec.get("pitch_range", [0.9, 1.2])
        g_hi, g_lo = spec.get("gain_range_db", [-3.0, -24.0])
        y = np.zeros(int((span + 0.5) * SR))
        u = np.sort(rng.random(n))
        times = -np.log(1.0 - u * (1.0 - np.exp(-decay))) / decay * span
        times[0] = 0.0
        for at in times:
            ref = pool[int(rng.integers(len(pool)))]
            self.used.add(ref.split(":")[0])
            hit = self.lib.load(ref)
            hit = trim_start(hit)
            hit = pitch_shift(hit, float(rng.uniform(lo, hi)))
            hit = hit[:int(spec.get("hit_seconds", 0.25) * SR)]
            hit = fade_out(hit, 0.03)
            gain = g_hi + (g_lo - g_hi) * (at / max(span, 1e-6)) + float(rng.uniform(-3.0, 0.0))
            y = place(y, hit * db(gain) * spec.get("level", 1.0) / max(peak_of(hit), 1e-6) * 0.5, at)
        return y

    def noise(self, spec, rng):
        n = int(spec["seconds"] * SR)
        y = rng.standard_normal(n)
        env = np.ones(n)
        if "attack" in spec:
            a = int(spec["attack"] * SR)
            env[:a] = np.linspace(0, 1, a)
        if "decay" in spec:
            env *= np.exp(-np.arange(n) / SR * spec["decay"])
        if spec.get("crackle", False):
            # sparks: a handful of very short, sharp bursts
            bursts = np.zeros(n)
            for _ in range(int(spec.get("bursts", 12))):
                at = int(rng.random() * n * 0.9)
                width = int(rng.uniform(0.0008, 0.004) * SR)
                bursts[at:at + width] += rng.uniform(0.3, 1.0)
            env = env * bursts
        return y * env


def sources_of(renderer_used):
    return sorted(renderer_used)


def build(args):
    lib = Library({"kenney": args.kenney, "meta": args.meta})
    with open(args.list, encoding="utf-8") as f:
        plan = json.load(f)
    os.makedirs(args.out, exist_ok=True)
    for old in os.listdir(args.out):
        if old.endswith(".wav") or old == "sounds.json":
            os.remove(os.path.join(args.out, old))

    entries = []
    total = 0.0
    for sound in plan["sounds"]:
        files = []
        used_all = set()
        for take_no, take in enumerate(sound["takes"], start=1):
            rng = np.random.default_rng(sound.get("seed", 0) * 1000 + take_no + hash_str(sound["id"] + sound["layer"]) % 100000)
            r = Renderer(lib)
            y = r.render(take, rng)
            stereo = y.ndim == 2
            y = trim_start(y) if sound["kind"] == "oneshot" else y
            if sound["kind"] == "oneshot":
                y = trim_end(y)
            else:
                y = make_loop(y, sound.get("crossfade", 0.25))
            is_break = sound["id"].endswith(".break")
            y = shape_body(y, (BREAK_BODY if is_break else LAYER_BODY).get(sound["layer"], 0.0))
            peak_db = BREAK_LIGHT_PEAK_DB if is_break and sound["layer"] == "light" else LAYER_PEAK_DB[sound["layer"]]
            if sound["kind"] == "oneshot":
                y = trim_start(y, floor_db=-36.0)  # shaping smears an onset a little: cut it again
            y = normalise(y, peak_db)
            name = f"{sound['id'].replace('.', '_')}_{sound['layer']}_{take_no:02d}.wav"
            sf.write(os.path.join(args.out, name), y, SR, subtype="PCM_16")
            files.append(name)
            total += len(y) / SR
            used_all |= r.used
        sources = sources_of(used_all)
        licence = "CC-BY-4.0" if any(plan["sources"][s]["licence"].startswith("CC-BY") for s in sources) else "CC0-1.0"
        credit = "; ".join(f"{plan['sources'][s]['name']} by {plan['sources'][s]['author']}" for s in sources)
        entries.append({
            "id": sound["id"], "layer": sound["layer"], "kind": sound["kind"], "stereo": bool(sound.get("stereo", False)),
            "files": files, "source": ",".join(sources), "licence": licence, "credit": credit,
        })
    out = {
        "version": 1,
        "sources": [dict(id=sid, **{k: v for k, v in info.items() if k != "dir"}) for sid, info in plan["sources"].items()],
        "sounds": entries,
    }
    with open(os.path.join(args.out, "sounds.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
        f.write("\n")
    print(f"wrote {sum(len(e['files']) for e in entries)} files for {len(entries)} sounds, {total:.1f} s in all")


def hash_str(s):
    h = 0
    for ch in s:
        h = (h * 131 + ord(ch)) & 0x7FFFFFFF
    return h


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--kenney", required=True)
    ap.add_argument("--meta", required=True)
    ap.add_argument("--list", required=True)
    ap.add_argument("--out", required=True)
    build(ap.parse_args())
