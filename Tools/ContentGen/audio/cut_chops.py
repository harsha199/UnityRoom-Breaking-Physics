"""Cuts over-long hit recordings down to one blow, in place (so every reference to them still holds).
weapon_chop_any_*: whole sessions of dozens of chops -> the loudest chop with room after it, under 1 s.
paper_break_heavy_*: trimmed to under 3 s. Files already short are left alone."""
import glob, wave
import numpy as np

def read(path):
    with wave.open(path) as w:
        p = w.getparams()
        a = np.frombuffer(w.readframes(p.nframes), dtype=np.int16).astype(float)
    return p, a.reshape(-1, p.nchannels)

def write(path, p, a, fade_out):
    n = int(p.framerate * fade_out)
    a[-n:] *= np.linspace(1, 0, n)[:, None]
    m = int(p.framerate * 0.003)
    a[:m] *= np.linspace(0, 1, m)[:, None]
    with wave.open(path, "wb") as w:
        w.setparams(p)
        w.writeframes(a.astype(np.int16).tobytes())

def one_chop(a, rate):
    hop = rate // 200
    env = np.array([np.abs(a[i:i + hop]).max() for i in range(0, len(a) - hop, hop)])
    onsets, i = [], 0
    while i < len(env):
        if env[i] > 0.35 * env.max() and (i == 0 or env[max(0, i - 20):i].max() < env[i] * 0.5):
            onsets.append(i); i += 60
        else:
            i += 1
    ends = onsets[1:] + [len(env)]
    roomy = [(env[s:s + 20].max(), s, e) for s, e in zip(onsets, ends) if (e - s) * 0.005 >= 0.8]
    _, start, end = max(roomy)
    first = max(0, start * hop - rate // 100)
    return a[first:min(end * hop - rate // 50, first + int(rate * 0.8))].copy()

for path in sorted(glob.glob("Assets/_Project/Audio/Recorded/*.wav")):
    name = path.rsplit("/", 1)[-1].rsplit("\\", 1)[-1]
    if not (name.startswith("weapon_chop_") or name.startswith("paper_break_heavy_")):
        continue
    p, a = read(path)
    if len(a) <= 3 * p.framerate:
        continue
    if name.startswith("weapon_chop_"):
        write(path, p, one_chop(a, p.framerate), 0.12)
    else:
        write(path, p, a[:int(p.framerate * 2.9)].copy(), 0.4)
    print(name, "->", round(len(read(path)[1]) / p.framerate, 2), "s")
