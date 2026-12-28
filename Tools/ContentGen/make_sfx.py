#!/usr/bin/env python3
"""
Synthesizes the kit's starter sound effects (16-bit mono WAV, 44.1 kHz) into Assets/_Project/Audio/Generated.

Every sound is built from physics-flavoured pieces rather than samples, so the kit ships with no third-party audio:
  - modal resonances: a struck object rings at a few inharmonic frequencies that die away at different rates
    (glass rings high and long, wood is dull and short, a steel plate rings for over a second);
  - transients: the crack of a fracture is a very short burst of filtered noise;
  - showers: a shatter is the crack followed by dozens of tiny shard pings scattered in time.

They are good stand-ins for playtesting. For a shipped game, record or license real ones (Docs/AUDIO.md lists CC0
sources) and drop them into the same Sound Sets.

Run:  python3 Tools/ContentGen/make_sfx.py          (needs numpy; the output is the same every time)
"""
import pathlib
import wave

import numpy as np

SR = 44100
OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets" / "_Project" / "Audio" / "Generated"


# ---------------------------------------------------------------------------------------------- building blocks

def times(duration):
    return np.arange(int(SR * duration)) / SR


def band(x, lo=None, hi=None, order=2):
    """Zero-phase band-pass by shaping the spectrum. Filter steady noise first, then apply the envelope."""
    n = len(x)
    spectrum = np.fft.rfft(x)
    f = np.maximum(np.fft.rfftfreq(n, 1.0 / SR), 1e-3)
    gain = np.ones_like(f)
    if lo:
        gain /= np.sqrt(1.0 + (lo / f) ** (2 * order))
    if hi:
        gain /= np.sqrt(1.0 + (f / hi) ** (2 * order))
    return np.fft.irfft(spectrum * gain, n)


def noise(rng, duration, lo=None, hi=None, order=2):
    x = band(rng.standard_normal(max(16, int(SR * duration))), lo, hi, order)
    return x / (np.max(np.abs(x)) + 1e-12)


def decay(duration, tau, attack=0.0005):
    t = times(duration)
    env = np.exp(-t / tau)
    if attack > 0:
        env *= np.minimum(1.0, t / attack)
    return env


def burst(rng, duration, tau, lo=None, hi=None, attack=0.0001):
    """Filtered noise with a sharp attack and an exponential decay: cracks, clicks, crunches."""
    return noise(rng, duration, lo, hi) * decay(duration, tau, attack)


def modes(rng, f0, ratios, taus, amps, duration, detune=0.01, attack=0.0004):
    """A struck object's ring: decaying sines at inharmonic multiples of f0."""
    t = times(duration)
    y = np.zeros_like(t)
    for ratio, tau, amp in zip(ratios, taus, amps):
        f = f0 * ratio * (1.0 + rng.uniform(-detune, detune))
        if f > SR * 0.45:
            continue
        y += amp * np.sin(2 * np.pi * f * t + rng.uniform(0, 2 * np.pi)) * np.exp(-t / tau)
    return y * np.minimum(1.0, t / attack)


def thump(duration, f_start, f_end, tau_f, tau_amp, attack=0.002, second=0.25):
    """A body blow: a sine whose pitch falls from f_start to f_end, with a little second harmonic."""
    t = times(duration)
    f = f_end + (f_start - f_end) * np.exp(-t / tau_f)
    phase = 2 * np.pi * np.cumsum(f) / SR
    return (np.sin(phase) + second * np.sin(2 * phase)) * decay(duration, tau_amp, attack)


def mix(total, parts):
    """parts: (sound, start in seconds, gain)."""
    out = np.zeros(int(SR * total))
    for sound, start, gain in parts:
        i = int(SR * start)
        n = min(len(sound), len(out) - i)
        if n > 0:
            out[i:i + n] += gain * sound[:n]
    return out


def shower(rng, total, count, mean_start, max_start, f_lo, f_hi, ratios, taus, ring, amp_tau, tick=0.3, tick_lo=2500):
    """Many small pieces pinging after a fracture: onsets thin out over time and later ones are quieter."""
    parts = []
    for start in np.clip(rng.exponential(mean_start, count), 0.0, max_start):
        f0 = float(np.exp(rng.uniform(np.log(f_lo), np.log(f_hi))))
        scale = (np.sqrt(f_lo * f_hi) / f0) ** 0.5  # higher pieces ring shorter
        piece_taus = [tau * scale * rng.uniform(0.7, 1.3) for tau in taus]
        amps = [1.0] + [float(rng.uniform(0.25, 0.7)) for _ in ratios[1:]]
        piece = modes(rng, f0, ratios, piece_taus, amps, ring)
        tick_sound = burst(rng, 0.004, 0.0006, tick_lo)
        piece[: len(tick_sound)] += tick * tick_sound
        parts.append((piece, float(start), float(rng.uniform(0.3, 1.0) * np.exp(-start / amp_tau))))
    return mix(total, parts)


def crackle(rng, total, count, spread, lo, hi, tau=0.0015):
    """A rapid run of tiny snaps: wood fibres tearing, a laminated windscreen crazing."""
    gaps = rng.gamma(2.0, spread / max(1, count) / 2.0, count)
    starts = np.cumsum(gaps)
    parts = [(burst(rng, 0.006, tau * rng.uniform(0.6, 1.4), lo, hi), float(s), float(rng.uniform(0.35, 1.0)))
             for s in starts]
    return mix(total, parts)


def finish(x, peak=0.89, fade_out=0.015):
    """Remove DC, fade the ends, trim the silent tail and normalise to 'peak' (-1 dBFS) without clipping."""
    x = band(x, lo=25, order=1)
    n_in = int(SR * 0.0005)
    x[:n_in] *= np.linspace(0.0, 1.0, n_in)
    level = np.abs(x)
    loud = np.nonzero(level > np.max(level) * 10 ** (-60 / 20))[0]
    end = min(len(x), (int(loud[-1]) if len(loud) else len(x) - 1) + int(SR * 0.02))
    x = x[:end]
    n_out = min(len(x), int(SR * fade_out))
    x[-n_out:] *= np.linspace(1.0, 0.0, n_out)
    x = x / (np.max(np.abs(x)) + 1e-12)
    x = np.tanh(1.2 * x) / np.tanh(1.2)  # gentle soft-clip: rounds off rare spikes, adds a little density
    return x * peak


def write(name, x):
    OUT.mkdir(parents=True, exist_ok=True)
    data = np.clip(np.round(x * 32767.0), -32768, 32767).astype("<i2")
    with wave.open(str(OUT / f"{name}.wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    return len(data) / SR


def uni(rng, a, b):
    return float(rng.uniform(a, b))


# ---------------------------------------------------------------------------------------------- recipes

GLASS = ([1.0, 2.32, 4.25], [0.06, 0.03, 0.015])
CERAMIC = ([1.0, 2.1, 3.6], [0.03, 0.015, 0.008])


def glass_break(rng):
    total = 1.2
    crack = burst(rng, 0.03, 0.003, lo=1500)
    crunch = burst(rng, 0.25, 0.04, lo=2000, hi=12000)
    body = modes(rng, uni(rng, 420, 800), [1.0, 2.6], [0.02, 0.01], [1.0, 0.4], 0.12)
    tinkles = shower(rng, total, 95, 0.17, 1.0, 2500, 9000, *GLASS, ring=0.35, amp_tau=0.35)
    return mix(total, [(crack, 0, 1.0), (crunch, 0.002, 0.45), (body, 0, 0.35), (tinkles, 0.004, 0.5)])


def glass_hit(rng):
    f0 = uni(rng, 700, 1000)
    ring = modes(rng, f0, [1.0, 2.45, 4.6, 7.2], [0.15, 0.06, 0.03, 0.015], [1.0, 0.6, 0.35, 0.2], 0.45)
    return mix(0.45, [(ring, 0, 1.0), (burst(rng, 0.01, 0.001, lo=2000), 0, 0.5)])


def glass_debris(rng):
    parts = []
    start = 0.0
    for _ in range(int(rng.integers(1, 4))):
        f0 = float(np.exp(rng.uniform(np.log(3000), np.log(8000))))
        parts.append((modes(rng, f0, GLASS[0], [0.04, 0.02, 0.01], [1.0, 0.5, 0.3], 0.15), start, uni(rng, 0.5, 1.0)))
        parts.append((burst(rng, 0.004, 0.0005, lo=4000), start, 0.3))
        start += uni(rng, 0.01, 0.04)
    return mix(0.25, parts)


def ceramic_break(rng):
    total = 0.9
    crack = burst(rng, 0.03, 0.004, lo=1000)
    crunch = burst(rng, 0.2, 0.035, lo=700, hi=6000)
    clack = modes(rng, uni(rng, 250, 500), [1.0, 2.4], [0.025, 0.01], [1.0, 0.4], 0.1)
    pings = shower(rng, total, 55, 0.12, 0.7, 1300, 5000, *CERAMIC, ring=0.15, amp_tau=0.25, tick_lo=1500)
    chunks = shower(rng, total, 8, 0.18, 0.7, 500, 1200, [1.0, 2.5], [0.012, 0.006], ring=0.06, amp_tau=0.4, tick=0.5, tick_lo=800)
    return mix(total, [(crack, 0, 1.0), (crunch, 0.001, 0.55), (clack, 0, 0.5), (pings, 0.003, 0.45), (chunks, 0.01, 0.4)])


def ceramic_hit(rng):
    ring = modes(rng, uni(rng, 900, 1400), [1.0, 2.3, 3.8], [0.08, 0.04, 0.02], [1.0, 0.5, 0.3], 0.3)
    return mix(0.3, [(ring, 0, 1.0), (burst(rng, 0.01, 0.0012, lo=1500), 0, 0.6)])


def ceramic_debris(rng):
    parts = []
    start = 0.0
    for _ in range(int(rng.integers(1, 3))):
        f0 = float(np.exp(rng.uniform(np.log(1800), np.log(4000))))
        parts.append((modes(rng, f0, CERAMIC[0], [0.02, 0.01, 0.005], [1.0, 0.5, 0.3], 0.08), start, uni(rng, 0.5, 1.0)))
        parts.append((burst(rng, 0.004, 0.0006, lo=2000), start, 0.4))
        start += uni(rng, 0.015, 0.05)
    return mix(0.15, parts)


def porcelain_break(rng):
    total = 1.4
    crack = burst(rng, 0.05, 0.01, lo=150, hi=7000)
    thud = thump(0.4, 110, 55, 0.05, 0.1)
    crunch = burst(rng, 0.4, 0.08, lo=300, hi=4000)
    chunks = shower(rng, total, 30, 0.25, 1.2, 500, 2500, [1.0, 2.3, 3.9], [0.02, 0.01, 0.006], ring=0.1, amp_tau=0.5, tick=0.5, tick_lo=900)
    pings = shower(rng, total, 30, 0.15, 0.9, 2000, 5000, *CERAMIC, ring=0.12, amp_tau=0.3)
    return mix(total, [(crack, 0, 1.0), (thud, 0, 0.8), (crunch, 0.002, 0.5), (chunks, 0.01, 0.5), (pings, 0.004, 0.3)])


def porcelain_hit(rng):
    ring = modes(rng, uni(rng, 350, 450), [1.0, 2.4, 4.3, 7.1], [0.2, 0.09, 0.045, 0.02], [1.0, 0.6, 0.35, 0.2], 0.6)
    return mix(0.6, [(ring, 0, 1.0), (thump(0.2, 90, 70, 0.03, 0.05), 0, 0.6), (burst(rng, 0.01, 0.0015, lo=1200), 0, 0.5)])


def wood_hit(rng):
    f0 = uni(rng, 160, 260)
    body = modes(rng, f0, [1.0, 2.3, 3.9, 5.6], [0.06, 0.03, 0.018, 0.01], [1.0, 0.55, 0.3, 0.15], 0.3, detune=0.03)
    knock = burst(rng, 0.03, 0.008, lo=400, hi=3000)  # the part a phone speaker can play
    return mix(0.3, [(body, 0, 1.0), (knock, 0, 0.9), (burst(rng, 0.006, 0.0008, lo=1500), 0, 0.3)])


def wood_debris(rng):
    clack = modes(rng, uni(rng, 500, 1200), [1.0, 2.6], [0.015, 0.008], [1.0, 0.4], 0.06)
    return mix(0.08, [(clack, 0, 1.0), (burst(rng, 0.005, 0.0008, lo=1200), 0, 0.5)])


def wood_break(rng):
    total = 0.9
    snaps = crackle(rng, total, int(rng.integers(12, 25)), uni(rng, 0.08, 0.15), 1500, 9000)
    tear = burst(rng, 0.25, 0.05, lo=800, hi=4000)
    body = modes(rng, uni(rng, 120, 180), [1.0, 2.3, 3.9], [0.05, 0.025, 0.015], [1.0, 0.5, 0.3], 0.25, detune=0.03)
    clatter = mix(total, [(wood_debris(rng), uni(rng, 0.15, 0.5), uni(rng, 0.3, 0.7)) for _ in range(int(rng.integers(3, 7)))])
    return mix(total, [(snaps, 0, 1.0), (tear, 0.004, 0.35), (body, 0, 0.7), (clatter, 0, 0.6)])


def plastic_hit(rng):
    ring = modes(rng, uni(rng, 380, 520), [1.0, 2.2, 4.1], [0.04, 0.02, 0.01], [1.0, 0.6, 0.3], 0.15)
    return mix(0.15, [(ring, 0, 1.0), (burst(rng, 0.008, 0.001, lo=1200, hi=8000), 0, 0.6)])


def plastic_debris(rng):
    tick = modes(rng, uni(rng, 1200, 3000), [1.0, 2.4], [0.006, 0.003], [1.0, 0.4], 0.03)
    return mix(0.04, [(tick, 0, 1.0), (burst(rng, 0.004, 0.0006, lo=1500), 0, 0.5)])


def plastic_break(rng):
    total = 0.7
    crack = burst(rng, 0.03, 0.005, lo=1200, hi=7000)
    hollow = modes(rng, uni(rng, 260, 320), [1.0, 2.4, 4.6, 7.9], [0.035, 0.02, 0.012, 0.008], [1.0, 0.6, 0.4, 0.2], 0.2)
    rattle = mix(total, [(burst(rng, 0.006, 0.004 * uni(rng, 0.5, 1.2), lo=1000, hi=5000), float(s), uni(rng, 0.2, 0.7))
                         for s in np.clip(rng.exponential(0.12, 22), 0, 0.5)])
    t = times(0.12)
    zap = noise(rng, 0.12, lo=2000, hi=8000) * (np.sign(np.sin(2 * np.pi * 120 * t)) * 0.5 + 0.5) * np.exp(-t / 0.05)
    return mix(total, [(crack, 0, 1.0), (hollow, 0, 0.7), (rattle, 0.01, 0.6), (zap, 0.02, 0.25)])


def terracotta_break(rng):
    total = 0.8
    crack = burst(rng, 0.03, 0.006, hi=5000)
    t = times(0.5)
    grains = noise(rng, 0.5, lo=250, hi=2500) * (rng.random(len(t)) < 0.02) * 3.0
    crumble = band(grains + 0.3 * noise(rng, 0.5, lo=250, hi=2500), lo=250, hi=2500) * np.exp(-t / 0.12)
    clacks = shower(rng, total, 35, 0.15, 0.6, 350, 1300, [1.0, 2.2], [0.008, 0.004], ring=0.04, amp_tau=0.3, tick=0.4, tick_lo=500)
    return mix(total, [(crack, 0, 1.0), (crumble, 0.002, 0.5), (clacks, 0.005, 0.6), (thump(0.2, 160, 120, 0.03, 0.04), 0, 0.6)])


def terracotta_hit(rng):
    ring = modes(rng, uni(rng, 450, 600), [1.0, 2.3], [0.035, 0.015], [1.0, 0.4], 0.12)
    return mix(0.12, [(ring, 0, 1.0), (burst(rng, 0.008, 0.001, hi=4000), 0, 0.6)])


def laminated_crack(rng):
    total = 0.5
    craze = crackle(rng, total, 30, 0.06, 1500, 10000, tau=0.001)
    flex = thump(0.25, 120, 90, 0.03, 0.05)
    sizzle = burst(rng, 0.2, 0.04, lo=3000)
    return mix(total, [(craze, 0, 1.0), (flex, 0, 0.35), (sizzle, 0.003, 0.4)])


def metal_clang(rng):
    """The steel throwing wall: a thick plate, low modes ringing for over a second."""
    total = 1.6
    ratios = [1.0, 1.58, 2.08, 2.75, 3.43, 4.18, 4.79, 5.65, 6.35, 7.42, 8.12, 9.6]
    taus = [1.3 * r ** -0.6 for r in ratios]
    amps = [r ** -0.5 * uni(rng, 0.6, 1.0) for r in ratios]
    ring = modes(rng, uni(rng, 140, 200), ratios, taus, amps, total, detune=0.004)
    crash = burst(rng, 0.15, 0.03, lo=1000, hi=8000)
    return mix(total, [(ring, 0, 1.0), (crash, 0, 0.5), (burst(rng, 0.008, 0.001, lo=2000), 0, 0.5)])


def metal_tool_hit(rng):
    """A steel bar (crowbar, pipe, club, hammer head) striking something it doesn't break: free-bar modes."""
    ring = modes(rng, uni(rng, 600, 1100), [1.0, 2.756, 5.404, 8.933, 13.34], [0.35, 0.15, 0.07, 0.04, 0.02],
                 [1.0, 0.6, 0.4, 0.25, 0.15], 0.6, detune=0.005)
    return mix(0.6, [(ring, 0, 0.8), (burst(rng, 0.03, 0.006, lo=300, hi=3000), 0, 0.7), (burst(rng, 0.006, 0.0008, lo=2500), 0, 0.4)])


def floor_thud(rng):
    knock = burst(rng, 0.05, 0.015, lo=200, hi=900)  # audible on a phone speaker
    return mix(0.3, [(thump(0.3, 95, 60, 0.04, 0.07), 0, 0.6), (burst(rng, 0.08, 0.02, hi=700), 0, 0.4), (knock, 0, 1.3)])


def punch(rng):
    """
    The low thump layered under heavy hits: what makes a blow feel like it has weight. Phone speakers can't play
    below about 200 Hz, so a mid-range knock and the harmonics of the drive carry it there: the ear fills in the
    missing low note. On headphones you get the full body.
    """
    body = thump(0.4, uni(rng, 105, 120), uni(rng, 40, 46), 0.05, 0.09, attack=0.002, second=0.3)
    knock = modes(rng, uni(rng, 180, 220), [1.0, 1.5, 2.3], [0.05, 0.03, 0.02], [1.0, 0.6, 0.4], 0.2)
    slap = burst(rng, 0.04, 0.012, lo=300, hi=1500)
    x = mix(0.4, [(body, 0, 0.7), (knock, 0, 1.0), (slap, 0, 0.6), (burst(rng, 0.02, 0.004, lo=200, hi=3000), 0, 0.4)])
    return np.tanh(2.2 * x)


def whoosh(rng, duration=0.42, f_start=350.0, f_peak=1500.0, f_end=500.0, peak_at=0.4):
    """Air rushing past: noise through a band that sweeps up and back down, swelling and fading."""
    n = int(SR * duration)
    src = rng.standard_normal(n + 1024)
    win, hop = 1024, 256
    window = np.hanning(win)
    f = np.maximum(np.fft.rfftfreq(win, 1.0 / SR), 1.0)
    out = np.zeros(n + win)
    for start in range(0, n, hop):
        x = start / n
        if x < peak_at:
            fc = f_start * (f_peak / f_start) ** (x / peak_at)
        else:
            fc = f_peak * (f_end / f_peak) ** ((x - peak_at) / (1 - peak_at))
        gain = np.exp(-0.5 * (np.log(f / fc) / 0.5) ** 2)
        out[start:start + win] += np.fft.irfft(np.fft.rfft(src[start:start + win] * window) * gain, win) * window
    out = out[:n]
    t = np.linspace(0.0, 1.0, n)
    env = np.where(t < peak_at, (t / peak_at) ** 2, np.exp(-(t - peak_at) / 0.18))
    return out * env


# ---------------------------------------------------------------------------------------------- the set

RECIPES = [
    ("Glass_Break", glass_break, 4), ("Glass_Hit", glass_hit, 2), ("Glass_Debris", glass_debris, 5),
    ("Ceramic_Break", ceramic_break, 3), ("Ceramic_Hit", ceramic_hit, 2), ("Ceramic_Debris", ceramic_debris, 4),
    ("Porcelain_Break", porcelain_break, 2), ("Porcelain_Hit", porcelain_hit, 2),
    ("Wood_Break", wood_break, 3), ("Wood_Hit", wood_hit, 3), ("Wood_Debris", wood_debris, 3),
    ("Plastic_Break", plastic_break, 2), ("Plastic_Hit", plastic_hit, 2), ("Plastic_Debris", plastic_debris, 3),
    ("Terracotta_Break", terracotta_break, 2), ("Terracotta_Hit", terracotta_hit, 1),
    ("Laminated_Crack", laminated_crack, 2),
    ("Metal_Clang", metal_clang, 3), ("Metal_ToolHit", metal_tool_hit, 3), ("Floor_Thud", floor_thud, 2),
    ("Punch", punch, 2),
    ("Whoosh", lambda rng: whoosh(rng, uni(rng, 0.36, 0.46), uni(rng, 300, 420), uni(rng, 1300, 1800), uni(rng, 420, 560)), 3),
]


def main():
    total_seconds, count = 0.0, 0
    for index, (name, recipe, variants) in enumerate(RECIPES):
        for v in range(variants):
            rng = np.random.default_rng(1000 * index + v + 7)
            total_seconds += write(f"{name}_{v + 1:02d}", finish(recipe(rng)))
            count += 1
    print(f"wrote {count} sounds ({total_seconds:.1f} s) to {OUT}")


if __name__ == "__main__":
    main()
