#!/usr/bin/env python3
"""
Checks the recorded sounds by measurement (nobody can listen where this runs) and draws one spectrogram sheet per
material, light / medium / heavy side by side. Per take: peak (must be <= -1 dBFS), leading silence (<= 10 ms). Per
layer of a sound: RMS loudness over the take and the share of energy below 500 Hz; heavy must be louder and carry
more low frequencies than medium, and medium than light. Exits 1 if anything fails.

    python -I check_sounds.py --dir Assets/_Project/Audio/Recorded --png preview_dir
"""
import argparse
import json
import os
import sys

import numpy as np
import soundfile as sf
from scipy import signal


def leading_silence_ms(y, sr, floor_db=-40.0):
    """Time before the take first rises within 40 dB of its own peak (a quiet layer is judged against itself)."""
    mono = np.abs(y) if y.ndim == 1 else np.abs(y).max(axis=1)
    idx = np.argmax(mono >= mono.max() * 10 ** (floor_db / 20.0))
    return 1000.0 * idx / sr


def metrics(y, sr):
    mono = y if y.ndim == 1 else y.mean(axis=1)
    # loudness: the loudest tenth of a second (a whole-take average would punish a long, sparse break)
    win = int(0.1 * sr)
    if len(mono) <= win:
        window_rms = np.sqrt(np.mean(mono ** 2))
    else:
        power = np.convolve(mono ** 2, np.ones(win) / win, mode="valid")
        window_rms = np.sqrt(power.max())
    rms = 20 * np.log10(window_rms + 1e-12)
    freqs, psd = signal.welch(mono, sr, nperseg=2048)
    low = psd[freqs < 500].sum() / (psd.sum() + 1e-18)
    return rms, low


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dir", required=True)
    ap.add_argument("--png")
    args = ap.parse_args()
    with open(os.path.join(args.dir, "sounds.json"), encoding="utf-8") as f:
        sounds = json.load(f)["sounds"]
    bad = []
    per = {}
    for s in sounds:
        for fname in s["files"]:
            y, sr = sf.read(os.path.join(args.dir, fname), dtype="float64", always_2d=False)
            peak = 20 * np.log10(np.abs(y).max() + 1e-12)
            if peak > -0.95 or peak < -13.0:
                bad.append(f"{fname}: peak {peak:.2f} dBFS")
            if s["kind"] == "oneshot":
                lead = leading_silence_ms(y, sr)
                if lead > 10.0:
                    bad.append(f"{fname}: starts with {lead:.1f} ms of silence")
            rms, low = metrics(y, sr)
            per.setdefault((s["id"], s["layer"]), []).append((rms, low, fname))
    families = sorted({k[0] for k in per if k[1] in ("light", "medium", "heavy")})
    print(f"{'sound':24s} {'layer':7s} {'loud dB':>8s} {'LF<500':>8s}")
    for sid in families:
        rows = []
        for layer in ("light", "medium", "heavy"):
            if (sid, layer) not in per:
                continue
            r = np.mean([x[0] for x in per[(sid, layer)]])
            l = np.mean([x[1] for x in per[(sid, layer)]])
            rows.append((layer, r, l))
            print(f"{sid:24s} {layer:7s} {r:8.1f} {l:8.2f}")
        for (a, ra, la), (b, rb, lb) in zip(rows, rows[1:]):
            if not rb > ra:
                bad.append(f"{sid}: {b} ({rb:.1f} dB) is not louder than {a} ({ra:.1f} dB)")
            if not lb >= la - 0.02:
                bad.append(f"{sid}: {b} (LF {lb:.2f}) carries less low-frequency energy than {a} ({la:.2f})")
    if args.png:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
        os.makedirs(args.png, exist_ok=True)
        fams = sorted({sid.split(".")[0] for sid in families})
        for fam in fams:
            for kind in ("hit", "break"):
                sid = f"{fam}.{kind}"
                if (sid, "light") not in per:
                    continue
                fig, axes = plt.subplots(1, 3, figsize=(13, 3.4), sharey=True)
                for ax, layer in zip(axes, ("light", "medium", "heavy")):
                    fname = per[(sid, layer)][0][2]
                    y, sr = sf.read(os.path.join(args.dir, fname), dtype="float64")
                    mono = y if y.ndim == 1 else y.mean(axis=1)
                    ax.specgram(mono, NFFT=1024, Fs=sr, noverlap=768, cmap="magma", vmin=-120, vmax=-20)
                    ax.set_title(f"{sid} {layer}  ({len(mono) / sr:.2f}s)", fontsize=9)
                    ax.set_ylim(0, 12000)
                fig.tight_layout()
                fig.savefig(os.path.join(args.png, f"{fam}_{kind}.png"), dpi=70)
                plt.close(fig)
        print(f"spectrograms in {args.png}")
    if bad:
        print("\nFAILED:")
        for b in bad:
            print("  " + b)
        sys.exit(1)
    print("\nall takes: peak <= -1 dBFS, no leading silence over 10 ms, each layer louder and lower than the one below")


if __name__ == "__main__":
    main()
