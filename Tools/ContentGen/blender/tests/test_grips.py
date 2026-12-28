# Tests for the fitted grips (Task 6.2): every weapon and the pick-up pose are within 4 mm of the surface, nothing pokes through
# more than 4 mm, every joint is inside its limit, and the right weapons have a second hand.
# Run: blender -b --factory-startup --python Tools/ContentGen/blender/tests/test_grips.py
import json
import os
import sys
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
LIB = os.path.dirname(HERE)
sys.path.insert(0, LIB)
sys.dont_write_bytecode = True

import grip_fit as G  # noqa: E402

KINDS = {"power_wrap", "bat", "hammer", "sword_two", "knife_pinch", "pan", "ball_hold", "ball_cradle", "extinguisher", "pickup"}
# the short ones (cross-pein hammer, machete, mace, saber) are one-handed; the long ones are two-handed (ledger ruling, Task 6.2)
ONE_HANDED = {"chef_knife", "frying_pan", "stone_a", "stone_b", "stone_c", "baseball_01", "pickup", "cross_pein_hammer", "machete",
              "ornate_medieval_mace", "wooden_handle_saber"}
TWO_HANDED = {"bowling_ball", "football", "iron_rod", "baseball_bat", "antique_katana_01", "ornate_war_hammer", "sledgehammer_01",
              "wooden_axe", "crowbar_01", "pipe_wrench", "korean_fire_extinguisher_01"}
GRIPS = G.load_grips(os.path.join(G.DATA, "grips.json"))
RESULTS = []


def case(fn):
    try:
        fn()
        RESULTS.append((fn.__name__, None))
    except Exception:
        RESULTS.append((fn.__name__, traceback.format_exc()))
    return fn


@case
def every_weapon_and_the_pickup_has_a_grip():
    ids = set(G.PLAN) | {"pickup"}
    assert set(GRIPS) == ids, sorted(set(GRIPS) ^ ids)
    for wid, g in GRIPS.items():
        assert g["kind"] in KINDS, (wid, g["kind"])


@case
def off_hand_present_only_for_two_handed_kinds():
    for wid, g in GRIPS.items():
        if wid in ONE_HANDED:
            assert g["off"] is None and not g["twoHanded"], wid
        if wid in TWO_HANDED:
            assert g["off"] is not None and g["twoHanded"] and g["off"]["mirrored"] and not g["main"]["mirrored"], wid
    assert ONE_HANDED | TWO_HANDED == set(GRIPS), sorted(set(GRIPS) - ONE_HANDED - TWO_HANDED)


@case
def curl_and_spread_arrays_have_five_fingers():
    for wid, g in GRIPS.items():
        for rec in (g["main"], g["off"]):
            if rec is None:
                continue
            assert len(rec["curl"]) == 5 and all(len(r) == 3 for r in rec["curl"]) and len(rec["spread"]) == 5, wid
            assert len(rec["position"]) == 3 and len(rec["rotation"]) == 4, wid


@case
def remeasured_gap_and_poke_within_4mm_and_joints_within_limits():
    bad = []
    for wid, g in GRIPS.items():
        surface, _c, _r = G.load_surface(wid)
        for hand in ("main", "off"):
            rec = g[hand]
            if rec is None:
                continue
            m = G.measure_record(surface, rec)
            if m["maxGapMm"] > 4.0 or m["maxPokeMm"] > 4.0 or m["outside"]:
                bad.append("%s %s gap %.1f poke %.1f outside %s" % (wid, hand, m["maxGapMm"], m["maxPokeMm"], m["outside"]))
    assert not bad, "; ".join(bad)


@case
def report_agrees_with_the_limits():
    rep = json.load(open(os.path.join(G.DATA, "grip_report.json")))["weapons"]
    assert set(rep) == set(GRIPS)
    for wid, r in rep.items():
        for hand in ("main", "off"):
            if r[hand]:
                assert r[hand]["maxGapMm"] <= 4.0 and r[hand]["maxPokeMm"] <= 4.0 and not r[hand]["jointsOutsideLimits"], (wid, hand)


failed = [r for r in RESULTS if r[1]]
for name, err in RESULTS:
    print(("FAIL " if err else "ok   ") + name)
    if err:
        print(err)
print("%d/%d passed" % (len(RESULTS) - len(failed), len(RESULTS)))
sys.exit(1 if failed else 0)
