# report.py - writes Docs/PHYSICS_CHECKS.md from Bullet's results and what the kit made of them.
#
#   python -I report.py --results out/results.json --out ../../Docs/PHYSICS_CHECKS.md [--kit out/kit.json]
#
# out/results.json comes from run_checks.py; out/kit.json from the kit's tests (X03-X13 record each verdict, X23 the
# tuned glue values). The report carries a fingerprint of both, so test X23 can tell when it is out of date.
# Exits 1 if a check failed or a case has no check (the report is still written, saying so).
import argparse
import hashlib
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def sha(path):
    with open(path, "rb") as f:
        return hashlib.sha256(f.read().replace(b"\r\n", b"\n")).hexdigest()[:16]


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def num(x, places=2):
    return f"{x:.{places}f}"


def bullet_cell(case):
    """Bullet's own number for a case: what it measured, in the case's terms."""
    if case is None:
        return "—"
    if "fallenFraction" in case:
        return f"moved {num(case['maxDisplacement'] * 1000, 1)} mm; {round(case['fallenFraction'] * 100)}% down"
    if "reboundHeight" in case:
        return f"rebound {num(case['reboundHeight'])} m"
    if "speedKept" in case:
        return f"kept {num(case['speedKept'] * 100, 1)}% over {num(case['distance'], 1)} m"
    if "startSpeed" in case:
        return f"rolled {num(case['distance'])} m"
    if case.get("peakImpulse", 0) > 0:
        return f"peak {num(case['peakImpulse'])} N·s at {num(case['impactSpeed'])} m/s"
    return "fell" if case.get("fell") else "—"


def verdict(p):
    return "PASS" if p is True else ("FAIL" if p is False else "measured")


def esc(s):
    return str(s).replace("|", "\\|")


def build(results_path, kit_path, calibration_path):
    results, kit, calibration = load(results_path), load(kit_path), load(calibration_path)
    cases = results["cases"]
    rows = kit.get("rows", [])
    wanted = calibration["cases"]
    unchecked = [c for c in wanted if not any(r["case"] == c for r in rows)]
    failed = [r for r in rows if r["pass"] is False]

    out = []
    w = out.append
    w("# Physics checks")
    w("")
    w("The kit's physics numbers (materials, masses, balance, inertia and collision hulls, each as the game builds it) run "
      "through a second physics engine in the test cases of spec §6.13: drops, throws, bounces, rolls, a bat swing and the "
      "champagne towers. The kit then scores each Bullet impact through its own breaking code and judges the result "
      "against the line in the spec. You don't need any of this to play; it's for anyone changing materials, masses or models.")
    w("")
    w("This file is written by `Tools/PhysicsCheck/report.py`. Don't edit it by hand: see "
      "`Tools/PhysicsCheck/README.md` to rerun the checks.")
    w("")
    w("## Engine")
    w("")
    w(f"- **Engine:** {results['engine']} ({results['engineVersion']})")
    w(f"- **Time step:** 1/{round(1 / results['timeStep'])} s")
    w(f"- **Sources:** `results.json` {sha(results_path)}, `kit.json` {sha(kit_path)} (SHA-256, first 16 hex digits)")
    w("")
    w("## Method")
    w("")
    w("1. Test X01 builds every calibration item from its real meshes with the kit's own `ItemBuilder` and exports the "
      "game's numbers (`data/materials.json`, `data/items.json`).")
    w("2. `run_checks.py` runs each case in Bullet with those numbers: the item's convex hulls, mass, centre of mass and "
      "inertia, and the per-pair friction, bounce and rolling resistance. It records the peak impulse a contact carried "
      "in its first 20 ms, where, and how fast.")
    w("3. Tests X03–X13 feed each Bullet impact into the real glue graph of the real item, the way "
      "`Breakable.OnPartCollision` scores a hit:")
    w("   - damage = FractureImpulse(max(peak impulse, μ·v), μ, v) × HardnessFactor(striker, target);")
    w("   - FractureImpulse(J, μ, v) = J · max(v, 1)^0.2 · max(μ, 0.01)^−0.4 (μ: the reduced mass; a short, hard blow "
      "breaks more than a slow push with the same impulse);")
    w("   - HardnessFactor = clamp01(striker hardness ÷ target hardness)².")
    w("4. The kit column is that damage and what the glue graph did with it. The verdict is the spec's line.")
    w("")
    w("## Cases")
    w("")
    w("| Test | Case | What must happen | Bullet | Kit | Verdict |")
    w("|---|---|---|---|---|---|")
    for r in rows:
        case = cases.get(r["case"]) if r["case"] else None
        label = f"`{r['case']}`" if r["case"] else "kit only"
        w(f"| {r['test']} | {label} | {esc(r['expected'])} | {esc(bullet_cell(case))} | {esc(r['kit'])} | {verdict(r['pass'])} |")
    for c in unchecked:
        w(f"| — | `{c}` | (no check reads this case) | {esc(bullet_cell(cases.get(c)))} | — | NOT CHECKED |")
    w("")
    measured = [r for r in rows if r["pass"] is None]
    if measured:
        w("Rows marked *measured* have no line in §6.13 to judge them by. They're recorded for later work:")
        for r in measured:
            w(f"- `{r['case']}`: {esc(r['expected'])}, {esc(r['kit'])}.")
        w("")
    passed = sum(1 for r in rows if r["pass"] is True)
    w(f"**{passed} passed, {len(failed)} failed, {len(measured)} measured, {len(unchecked)} not checked.**")
    w("")

    towers = sorted((c for c in cases if c.startswith("tower_")), key=lambda c: int(c.split("_")[1]))
    if towers:
        w("## The champagne towers")
        w("")
        w("Each tower is k × k coupes on tier k, rim to rim. It settles for 2 s, then must stand 60 s with no coupe moving "
          "more than 1 cm. Then a bat barrel at 17 m/s is driven into the bottom-corner coupe. A coupe has fallen if it "
          "dropped 2 cm or tipped 30°. The settled poses are saved to `Assets/_Project/Data/Rooms/ChampagneTower_{k}.json`.")
        w("")
        w("| Tower | Coupes | Most any coupe moved in 60 s | Fallen after one bat hit |")
        w("|---|---|---|---|")
        for t in towers:
            c = cases[t]
            w(f"| `{t}` | {c['coupes']} | {num(c['maxDisplacement'] * 1000, 1)} mm | {c['fallen']} of {c['coupes']} "
              f"({round(c['fallenFraction'] * 100)}%) |")
        w("")

    presets = kit.get("presets", [])
    if presets:
        w("## Tuned constants")
        w("")
        w(f"The glue of each material preset (glue version {kit.get('glueVersion', '?')}), as Setup gives it. "
          "Bond strength is N·s per m² of shared face; λ is how far a blow's load spreads (m); the joint factor is the "
          "share of the strength that bonds between an item's parts (a chair's joints) get. The comments beside each "
          "preset in `DefaultContent.cs` give the window its tests allow.")
        w("")
        w("| Preset | Bond strength | λ (m) | Crack share | No-effect share | Joint factor | Threshold (N·s) | Hardness | Cut resistance (J/m²) |")
        w("|---|---|---|---|---|---|---|---|---|")
        for p in presets:
            cut = "can't be cut" if p.get("cutResistance") is None else f"{p['cutResistance']:g}"
            w(f"| {p['name']} | {p['bondStrength']:g} | {p['loadFalloff']:g} | {p['crackShare']:g} | {p['noEffectFraction']:g} | "
              f"{p['betweenChunkFactor']:g} | {p['damageThreshold']:g} | {p['hardness']:g} | {cut} |")
        w("")
    return "\n".join(out), failed, unchecked


def main(argv=None):
    a = argparse.ArgumentParser()
    a.add_argument("--results", default=os.path.join(HERE, "out", "results.json"))
    a.add_argument("--kit", default=os.path.join(HERE, "out", "kit.json"))
    a.add_argument("--calibration", default=os.path.join(HERE, "calibration.json"))
    a.add_argument("--out", required=True)
    args = a.parse_args(argv)
    text, failed, unchecked = build(args.results, args.kit, args.calibration)
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    for r in failed:
        print(f"FAIL {r['test']}: {r['expected']} ({r['kit']})")
    for c in unchecked:
        print(f"NOT CHECKED {c}")
    print(f"wrote {args.out}: {len(failed)} failed, {len(unchecked)} not checked")
    return 1 if failed or unchecked else 0


if __name__ == "__main__":
    sys.exit(main())
