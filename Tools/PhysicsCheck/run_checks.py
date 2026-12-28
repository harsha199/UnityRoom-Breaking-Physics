# run_checks.py - runs the §6.13 cases in a second physics engine with the game's numbers and writes out/results.json.
#
#   python -I run_checks.py --engine bullet --out out [--only case,case] [--rooms <Assets/_Project/Data/Rooms>]
#
# Each case is run in a fresh world. The towers also write their settled poses to the room data files.
import argparse
import json
import os
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import pybullet as p  # noqa: E402

import cases  # noqa: E402
import tower  # noqa: E402

KIT = os.path.abspath(os.path.join(HERE, "..", ".."))


def main(argv=None):
    a = argparse.ArgumentParser()
    a.add_argument("--engine", choices=["bullet", "mujoco"], default="bullet")
    a.add_argument("--out", default=os.path.join(HERE, "out"))
    a.add_argument("--only", default="")
    a.add_argument("--rooms", default=os.path.join(KIT, "Assets", "_Project", "Data", "Rooms"))
    args = a.parse_args(argv)
    if args.engine != "bullet":
        raise SystemExit("Only Bullet is set up: pybullet installs here, so the MuJoCo fallback was never needed.")

    with open(os.path.join(HERE, "calibration.json"), encoding="utf-8") as f:
        calibration = json.load(f)
    wanted = calibration["cases"] + calibration.get("softCases", [])   # softCases: Part 2's hanging things (Z tests)
    only = [c for c in args.only.split(",") if c]
    data = cases.Data()
    tmp = os.path.join(args.out, "hulls")
    path = os.path.join(args.out, "results.json")
    results = {}
    if only and os.path.exists(path):   # a partial run keeps the other cases' last results
        with open(path, encoding="utf-8") as f:
            results = json.load(f).get("cases", {})

    table = cases.all_cases()
    for case in wanted:
        if only and case not in only:
            continue
        t0 = time.time()
        if case.startswith("tower_"):
            tiers = int(case.split("_")[1])
            r = tower.run(data, tiers, tmp, os.path.join(args.rooms, f"ChampagneTower_{tiers}.json"))
        else:
            w = cases.World(data, tmp)
            try:
                r = table[case](w)
            finally:
                w.close()
        results[case] = r
        brief = {k: (round(v, 4) if isinstance(v, float) else v) for k, v in r.items() if k != "contactPointLocal"}
        print(f"{case:24s} {time.time() - t0:6.1f}s  {brief}", flush=True)

    os.makedirs(args.out, exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump({"engine": "bullet", "engineVersion": f"pybullet 3.2.7 (API {p.getAPIVersion()})",
                   "timeStep": cases.DT, "cases": {c: results[c] for c in wanted if c in results}},
                  f, indent=1, allow_nan=False)
        f.write("\n")
    print(f"wrote {path} ({len(results)} cases)")


if __name__ == "__main__":
    main()
