#!/usr/bin/env python3
"""
Writes sound_list.json: for every sound id and layer, how each take is made from the recordings (see build_sounds.py).
Run it from this folder; it needs nothing but Python. Edit the recipes here, not the JSON.
"""
import json

K = "kenney:"
M = "meta:"


def F(ref, **post):
    return dict(type="file", file=ref, **post)


def mix(*parts, **post):
    return dict(type="mix", parts=list(parts), **post)


def at(part, seconds, level_db=0.0):
    part = dict(part)
    part["at"] = seconds
    part["level_db"] = level_db
    return part


def lvl(part, level_db):
    part = dict(part)
    part["level_db"] = level_db
    return part


def cluster(pool, n, span, **kw):
    return dict(type="cluster", pool=pool, n=n, span=span, **kw)


def kn(prefix, i, **post):
    return F(f"{K}{prefix}_{i:03d}", **post)


def takes(n, make):
    return [make(i) for i in range(n)]


SOUNDS = []


def add(sid, layer, kind, ts, **extra):
    SOUNDS.append(dict(id=sid, layer=layer, kind=kind, takes=ts, **extra))


def hits(family, light, medium, heavy):
    add(f"{family}.hit", "light", "oneshot", takes(5, light))
    add(f"{family}.hit", "medium", "oneshot", takes(5, medium))
    add(f"{family}.hit", "heavy", "oneshot", takes(5, heavy))


# ---------------------------------------------------------------- hits (one recording, or recordings layered)

hits("glass", lambda i: kn("impact_glass_light", i, trim=True), lambda i: kn("impact_glass_medium", i, trim=True), lambda i: kn("impact_glass_heavy", i, trim=True))
hits("ceramic", lambda i: kn("impact_plate_light", i, trim=True), lambda i: kn("impact_plate_medium", i, trim=True), lambda i: kn("impact_plate_heavy", i, trim=True))
hits("wood", lambda i: kn("impact_wood_light", i, trim=True), lambda i: kn("impact_wood_medium", i, trim=True), lambda i: kn("impact_wood_heavy", i, trim=True))
hits("metal", lambda i: kn("impact_metal_light", i, trim=True), lambda i: kn("impact_metal_medium", i, trim=True), lambda i: kn("impact_metal_heavy", i, trim=True))
hits("stone",
     lambda i: kn("impact_mining", i, pitch=1.25, lowpass=7000, gain_db=-6, trim=True),
     lambda i: kn("impact_mining", i, trim=True),
     lambda i: mix(kn("impact_mining", i, pitch=0.75), lvl(kn("impact_soft_heavy", i, lowpass=300), 0.0)))
hits("electronics",
     lambda i: kn("impact_generic_light", i, pitch=1.1, trim=True),
     lambda i: mix(kn("impact_tin_medium", i), at(F(f"{M}PLASImpt_PlasticObjOnMetalDrop_OS_01"), 0.0, -6.0)),
     lambda i: mix(kn("impact_metal_medium", i, lowpass=5000), lvl(kn("impact_soft_heavy", i, lowpass=250), -2.0)))
hits("plastic",
     lambda i: mix(kn("impact_generic_light", i, pitch=1.15), lvl(F(f"{M}PLASImpt_PlasticCupDrop_OS_01", pitch=1.0 + 0.05 * i), -8.0)),
     lambda i: mix(kn("impact_tin_medium", i, pitch=0.9, lowpass=6000), lvl(F(f"{M}PLASImpt_PlasticObjDrop_OS_01", pitch=1.0 + 0.04 * i), -4.0)),
     lambda i: mix(F(f"{M}PLASImpt_PlasticBottleDrop_OS_01", pitch=0.8 + 0.03 * i), lvl(kn("impact_soft_heavy", i, lowpass=400), -3.0)))
hits("paper",
     lambda i: F(f"{M}PAPRImpt_PaperBallDrop_OS_01", pitch=1.3 - 0.07 * i, max_seconds=0.6),
     lambda i: mix(F(f"{M}PAPRImpt_PaperBallDrop_OS_01", pitch=0.85 - 0.02 * i), lvl(kn("impact_soft_medium", i, lowpass=2500), -4.0)),
     lambda i: mix(kn("impact_soft_heavy", i, lowpass=1800), lvl(F(f"{M}PAPRImpt_PaperBallDrop_OS_01", pitch=0.6 + 0.02 * i), -2.0)))
hits("soft",
     lambda i: kn("impact_soft_medium", i, pitch=1.3, gain_db=-4, trim=True),
     lambda i: kn("impact_soft_medium", i, trim=True),
     lambda i: kn("impact_soft_heavy", i, trim=True))


# ---------------------------------------------------------------- breaks (a real crack, plus a spray of real micro-impacts)

def breaks(family, light, medium, heavy, n=4):
    add(f"{family}.break", "light", "oneshot", takes(n, light), seed=1)
    add(f"{family}.break", "medium", "oneshot", takes(n, medium), seed=2)
    add(f"{family}.break", "heavy", "oneshot", takes(n, heavy), seed=3)


breaks("glass",
       lambda i: mix(cluster([f"{K}impact_glass_light_*"], 7 + i, 0.45, decay=3.0), lvl(F(f"{M}GLASImpt_GlassBottleDrop_OS_01", pitch=1.2 + 0.05 * i, max_seconds=0.7), -10.0)),
       lambda i: mix(F(f"{M}GLASBrk_GlassBottleBreak_OS_01", pitch=0.95 + 0.05 * i, max_seconds=1.8),
                     at(cluster([f"{K}impact_glass_medium_*", f"{K}impact_glass_light_*"], 16 + 2 * i, 0.9, decay=3.0, level=0.8), 0.05, -3.0)),
       lambda i: mix(F(f"{M}GLASBrk_WindowPaneSmallBreak_OS_01", pitch=0.9 + 0.05 * i),
                     at(F(f"{M}GLASBrk_GlassBottleBreak_OS_01", pitch=0.8), 0.02, -3.0),
                     kn("impact_glass_heavy", i, pitch=0.8, level_db=-4.0),
                     at(cluster([f"{K}impact_glass_heavy_*", f"{K}impact_glass_medium_*"], 30 + 3 * i, 1.5, decay=2.5), 0.1, -4.0)))
breaks("ceramic",
       lambda i: mix(cluster([f"{K}impact_plate_light_*"], 7 + i, 0.45), lvl(F(f"{M}CERMImpt_CeramicSmallImpact_OS_01", pitch=1.3 + 0.05 * i, max_seconds=0.8), -8.0)),
       lambda i: mix(F(f"{M}CERMImpt_CeramicSmallImpact_OS_01", pitch=0.9 + 0.04 * i, max_seconds=1.0), kn("impact_plate_medium", i, level_db=-3.0),
                     at(cluster([f"{K}impact_plate_medium_*", f"{K}impact_plate_light_*"], 16 + 2 * i, 0.9), 0.05, -3.0)),
       lambda i: mix(kn("impact_plate_heavy", i), at(F(f"{M}CERMImpt_CeramicSmallImpact_OS_01", pitch=0.7), 0.0, -4.0),
                     at(cluster([f"{K}impact_plate_heavy_*", f"{K}impact_plate_medium_*"], 32 + 3 * i, 1.4), 0.08, -4.0)))
breaks("wood",
       lambda i: mix(cluster([f"{K}impact_wood_light_*"], 6 + i, 0.4, hit_seconds=0.2), lvl(kn("impact_wood_medium", i, pitch=1.3), -6.0)),
       lambda i: mix(kn("impact_wood_heavy", i), at(cluster([f"{K}impact_wood_light_*", f"{K}impact_wood_medium_*"], 14 + 2 * i, 0.8), 0.05, -3.0)),
       lambda i: mix(kn("impact_wood_heavy", i, pitch=0.85), lvl(F(f"{M}WOODImpt_LargeWoodDrop_OS_01", pitch=0.9 + 0.03 * i), -2.0),
                     at(cluster([f"{K}impact_wood_medium_*"], 24 + 2 * i, 1.3), 0.1, -3.0)))
breaks("metal",
       lambda i: cluster([f"{K}impact_metal_light_*"], 8 + i, 0.5, pitch_range=[0.9, 1.5]),
       lambda i: mix(kn("impact_metal_heavy", i, pitch=1.1), at(cluster([f"{K}impact_metal_light_*", f"{K}impact_metal_medium_*"], 14 + i, 0.9), 0.05, -4.0)),
       lambda i: mix(kn("impact_metal_heavy", i, pitch=0.8), lvl(F(f"{M}METLImpt_MetalObjDrop_OS_0{1 + i % 4}"), -3.0),
                     at(cluster([f"{K}impact_metal_medium_*"], 24 + 2 * i, 1.2), 0.1, -4.0)))
breaks("stone",
       lambda i: cluster([f"{K}impact_mining_*"], 7 + i, 0.4, pitch_range=[1.2, 1.8]),
       lambda i: mix(kn("impact_mining", i, pitch=0.9), at(cluster([f"{K}impact_mining_*"], 14 + i, 0.8, pitch_range=[1.0, 1.6]), 0.05, -4.0)),
       lambda i: mix(kn("impact_mining", i, pitch=0.7), lvl(kn("impact_soft_heavy", i, lowpass=300), -2.0),
                     at(cluster([f"{K}impact_mining_*"], 26 + 2 * i, 1.2, pitch_range=[0.8, 1.3]), 0.08, -4.0)))
breaks("electronics",
       lambda i: mix(lvl(F(f"{M}PLASImpt_PlasticObjOnMetalDrop_OS_01", pitch=1.1 + 0.05 * i), -3.0), at(cluster([f"{K}impact_generic_light_*"], 6 + i, 0.4), 0.05, -6.0)),
       lambda i: mix(kn("impact_metal_medium", i, lowpass=6000), lvl(F(f"{M}PLASImpt_PlasticObjOnMetalDrop_OS_01", pitch=0.9), -3.0),
                     at(cluster([f"{K}impact_metal_light_*"], 22, 0.8, pitch_range=[1.8, 2.8], hit_seconds=0.03, highpass=3000), 0.1, -8.0)),
       lambda i: mix(kn("impact_metal_heavy", i, lowpass=5000), lvl(kn("impact_soft_heavy", i, lowpass=300), -2.0),
                     at(cluster([f"{K}impact_tin_medium_*"], 22 + 2 * i, 1.2), 0.1, -4.0),
                     at(cluster([f"{K}impact_metal_light_*"], 30, 1.3, pitch_range=[1.8, 2.8], hit_seconds=0.03, highpass=3000), 0.15, -8.0)))
breaks("plastic",
       lambda i: mix(cluster([f"{K}impact_generic_light_*"], 6 + i, 0.4), lvl(F(f"{M}PLASImpt_PlasticCupDrop_OS_01", pitch=1.3 + 0.05 * i), -6.0)),
       lambda i: mix(F(f"{M}PLASImpt_PlasticObjDrop_OS_01", pitch=0.9 + 0.04 * i), at(cluster([f"{K}impact_tin_medium_*", f"{K}impact_generic_light_*"], 14 + i, 0.8), 0.05, -4.0)),
       lambda i: mix(F(f"{M}PLASImpt_PlasticBottleDrop_OS_01", pitch=0.8 + 0.03 * i), lvl(kn("impact_soft_heavy", i, lowpass=400), -3.0),
                     at(cluster([f"{K}impact_tin_medium_*"], 24, 1.2), 0.08, -4.0)))
breaks("paper",
       lambda i: F(f"{M}PAPRHndl_PaperCrumple_OS_01", pitch=1.3 - 0.06 * i, max_seconds=0.6),
       lambda i: F(f"{M}PAPRRip_PaperTear_OS_01", pitch=1.1 - 0.05 * i, max_seconds=1.1),
       lambda i: mix(F(f"{M}PAPRRip_PaperTear_OS_01", pitch=0.9 - 0.04 * i), at(F(f"{M}PAPRHndl_PaperCrumple_OS_01", pitch=0.8), 0.15, -3.0), lvl(kn("impact_soft_medium", i, lowpass=2500), -6.0)))
breaks("soft",
       lambda i: mix(kn("impact_soft_medium", i, lowpass=3000, pitch=1.1), at(cluster([f"{K}impact_soft_medium_*"], 5, 0.3, pitch_range=[0.9, 1.3]), 0.05, -8.0)),
       lambda i: mix(kn("impact_soft_heavy", i, lowpass=2500, pitch=0.9), at(cluster([f"{K}impact_soft_medium_*"], 10 + i, 0.6, pitch_range=[0.7, 1.1]), 0.05, -5.0)),
       lambda i: mix(kn("impact_soft_heavy", i, lowpass=2000, pitch=0.75), at(cluster([f"{K}impact_soft_medium_*", f"{K}impact_soft_heavy_*"], 18 + i, 0.9, pitch_range=[0.6, 1.0]), 0.05, -4.0)))


# ---------------------------------------------------------------- debris landings (one tiny hit, brighter and shorter than the real thing)

def debris(family, prefix, pitch, hp):
    add(f"{family}.debris", "any", "oneshot", takes(5, lambda i: kn(prefix, i, pitch=pitch + 0.05 * i, highpass=hp, max_seconds=0.2, fade_out=0.05)))


debris("glass", "impact_glass_light", 1.5, 1500)
debris("ceramic", "impact_plate_light", 1.4, 1200)
debris("wood", "impact_wood_light", 1.3, 600)
debris("metal", "impact_metal_light", 1.6, 1500)
debris("stone", "impact_mining", 1.7, 500)
debris("electronics", "impact_tin_medium", 1.5, 1200)
debris("plastic", "impact_generic_light", 1.5, 800)
debris("paper", "impact_soft_medium", 1.6, 1500)
debris("soft", "impact_soft_medium", 1.4, 300)


# ---------------------------------------------------------------- the gap sounds (spec 6.9: none of these is a recording of its own)

# shatter variety: a few more glass smashes, each from different pieces
add("glass.shatter", "any", "oneshot", takes(6, lambda i: mix(
    F(f"{M}GLASBrk_WindowPaneSmallBreak_OS_01", pitch=0.85 + 0.07 * i),
    at(F(f"{M}GLASBrk_GlassBottleBreak_OS_01", pitch=0.7 + 0.08 * i), 0.03 * (i % 3), -4.0),
    at(cluster([f"{K}impact_glass_*"], 24 + 3 * i, 1.4, decay=2.0), 0.08, -5.0))), seed=4)

# rolling: a string of micro-impacts, looped
add("glass.roll", "any", "loop", takes(3, lambda i: cluster([f"{K}impact_glass_light_*"], 70, 3.5, decay=0.05, pitch_range=[1.1 + 0.1 * i, 1.8], gain_range_db=[-14.0, -20.0], hit_seconds=0.12)), seed=5, crossfade=0.3)
add("ceramic.roll", "any", "loop", takes(3, lambda i: cluster([f"{K}impact_plate_light_*"], 60, 3.5, decay=0.05, pitch_range=[1.0 + 0.1 * i, 1.6], gain_range_db=[-14.0, -20.0], hit_seconds=0.14)), seed=6, crossfade=0.3)

# a spark: a string of very small, very bright hits
add("electronics.crackle", "any", "oneshot", takes(4, lambda i: cluster([f"{K}impact_metal_light_*"], 26 + 4 * i, 0.9, decay=2.0, pitch_range=[1.8, 2.8], gain_range_db=[-4.0, -18.0], hit_seconds=0.03, highpass=3000)), seed=7)

# the extinguisher hiss: the air handler's roar, thinned to the top of the spectrum
add("extinguisher.hiss", "any", "loop", takes(2, lambda i: F(f"{M}MACHHvac_HVAC_LOOP_01", highpass=2200 + 400 * i, lowpass=14000, **{"from": 0.5 + 0.7 * i, "to": 5.0 + 0.7 * i})), seed=8, crossfade=0.4)

# the bowling ball: a low rumble and a thump per turn
add("bowling.roll", "any", "loop", takes(2, lambda i: mix(
    F(f"{M}MACHMisc_MachineHum_LOOP_01", pitch=0.6 + 0.05 * i, lowpass=500, **{"from": 0.5, "to": 5.5}),
    lvl(cluster([f"{K}impact_wood_medium_*"], 80, 4.5, decay=0.05, pitch_range=[0.5, 0.7], gain_range_db=[-20.0, -28.0], hit_seconds=0.2, lowpass=900), -6.0))), seed=9, crossfade=0.4)
add("bowling.thump", "any", "oneshot", takes(3, lambda i: mix(kn("impact_soft_heavy", i, lowpass=220, pitch=0.6), lvl(kn("impact_punch_heavy", i, lowpass=300, pitch=0.7), -2.0))), seed=10)

# anything of 5 kg or more lands with a thud under its own sound
add("thud.heavy", "any", "oneshot", takes(4, lambda i: mix(kn("impact_soft_heavy", i, lowpass=250, pitch=0.7), lvl(kn("impact_punch_heavy", i, lowpass=320, pitch=0.65), -3.0))), seed=11)

# the room: a machine room's tone, in stereo
add("room.tone", "any", "loop", [F(f"{M}AMBInd_RoomToneMachineRoom_LOOP_01", stereo=True, **{"from": 0.0, "to": 12.0})], seed=12, crossfade=1.0, stereo=True)

# weapons in the air and in the material
add("weapon.whoosh", "light", "oneshot", takes(3, lambda i: F(f"{M}WHSH_WhooshSmall_OS_0{1 + i}", trim=True)), seed=13)
add("weapon.whoosh", "medium", "oneshot", takes(3, lambda i: F(f"{M}SWSH_Swoosh_OS_0{1 + i}", trim=True)), seed=14)
add("weapon.whoosh", "heavy", "oneshot", takes(3, lambda i: mix(F(f"{M}WHSH_WhooshMedium_OS_0{1 + i}", pitch=0.85), lvl(F(f"{M}SWSH_Swoosh_OS_0{4 + i}", pitch=0.8), -3.0), trim=True)), seed=15)
add("weapon.slice", "any", "oneshot", [F(f"{M}WEAPSwrd_Sword_OS_01", trim=True), F(f"{M}WEAPSwrd_Sword_OS_02", trim=True), F(f"{M}WEAPSwrd_SwordClash_OS_01", pitch=1.1, trim=True)], seed=16)
add("weapon.scrape", "any", "oneshot", [F(f"{M}WEAPKnif_KnifeScrape_OS_01", trim=True), F(f"{M}WEAPSwrd_SwordScrape_OS_01", trim=True), F(f"{M}WEAPSwrd_SwordScrape_OS_02", trim=True)], seed=17)
add("weapon.chop", "any", "oneshot", takes(3, lambda i: mix(F(f"{M}WEAPAxe_WoodCutAxe_OS_01", pitch=0.92 + 0.08 * i), lvl(kn("impact_wood_heavy", i, lowpass=900), -4.0), trim=True)), seed=18)


# ---------------------------------------------------------------- soft things (Part 2, spec 6.9 "built offline")
def noise(seconds, **kw):
    return dict(type="noise", seconds=seconds, **kw)


def fibres(seconds, n, i):
    """Threads snapping: a dense run of tiny bright clicks (crackle noise) over a cloth-dull paper tear."""
    return noise(seconds, crackle=True, bursts=n, highpass=2500 + 300 * i, lowpass=9000)


def rip(seconds, i):
    """Fabric tearing: the paper tear pitched down and dulled (cloth is softer than paper), with snapping fibres;
    a longer tear chains takes of the tear end to end."""
    parts, t = [], 0.0
    k = 0
    while t < seconds - 0.08:                     # no scrap of a segment at the end (too short to filter)
        seg = min(0.45, max(0.12, seconds - t))
        parts.append(at(F(f"{M}PAPRRip_PaperTear_OS_01", pitch=0.72 + 0.05 * ((i + k) % 3), lowpass=4200,
                          **{"from": 0.05 * ((i + k) % 4), "to": 0.05 * ((i + k) % 4) + seg}, fade_out=min(0.06, seg / 3)), t))
        t += seg * 0.85
        k += 1
    parts.append(at(fibres(seconds, int(14 * seconds / 0.2) + 4 * i, i), 0.0, -9.0))
    return mix(*parts, trim=True)


add("fabric.rip_short", "any", "oneshot", takes(3, lambda i: rip(0.18 + 0.02 * i, i)), seed=30)
add("fabric.rip_medium", "any", "oneshot", takes(3, lambda i: rip(0.45 + 0.05 * i, i)), seed=31)
add("fabric.rip_long", "any", "oneshot", takes(3, lambda i: rip(1.0 + 0.15 * i, i)), seed=32)
# a padded blow: the soft heavy hit, lowpassed, with a punch's body under it
add("soft.thump", "any", "oneshot", takes(3, lambda i: mix(kn("impact_soft_heavy", i, lowpass=700, pitch=0.8 + 0.05 * i),
                                                          lvl(kn("impact_punch_medium", i, lowpass=500, pitch=0.7), -4.0), trim=True)), seed=33)
# stuffing: a breathy burst of air (noise, quick attack, soft decay) with the faint pat of a soft hit
add("stuffing.puff", "any", "oneshot", takes(3, lambda i: mix(noise(0.5, attack=0.02, decay=9.0 - i, lowpass=1600 + 300 * i, highpass=120),
                                                             at(kn("impact_soft_medium", i, lowpass=1200, pitch=1.2), 0.01, -10.0))), seed=34)
# a cloth swish: a swoosh dulled to fabric, over a band of air noise
add("cloth.swish", "any", "oneshot", takes(3, lambda i: mix(F(f"{M}SWSH_Swoosh_OS_0{1 + 2 * i}", lowpass=2400, pitch=0.85),
                                                           lvl(noise(0.35, attack=0.08, decay=8.0, highpass=300, lowpass=2000), -12.0), trim=True)), seed=35)
# a rope creaking under a load: slow, low wood ticks, looped
add("rope.creak", "any", "loop", takes(2, lambda i: cluster([f"{K}impact_wood_light_*", f"{K}impact_plank_medium_*"], 26, 4.0, decay=0.05,
                                                            pitch_range=[0.35 + 0.05 * i, 0.55], gain_range_db=[-6.0, -14.0], hit_seconds=0.18, lowpass=1800)), seed=36, crossfade=0.4)
# a chain: a jangle of small metal hits
add("chain.clank", "any", "oneshot", takes(3, lambda i: mix(kn("impact_metal_light", i, pitch=1.25),
                                                           at(cluster([f"{K}impact_metal_light_*", f"{K}impact_tin_medium_*"], 9 + 3 * i, 0.35, pitch_range=[1.3, 1.9],
                                                                      gain_range_db=[-4.0, -16.0], hit_seconds=0.08), 0.02, -3.0), trim=True)), seed=37)
# candy spilling: a patter of bright little plastic hits
add("candy.rattle", "any", "oneshot", takes(3, lambda i: cluster([f"{K}impact_generic_light_*", f"{K}impact_plate_light_*"], 18 + 6 * i, 0.7, decay=2.5,
                                                                pitch_range=[1.6, 2.4], gain_range_db=[-2.0, -18.0], hit_seconds=0.05, highpass=1500)), seed=38)
# sand pouring: hiss (band noise) and a fine rain of grains, looped
add("sand.pour", "any", "loop", [mix(noise(4.5, highpass=900, lowpass=6000), lvl(cluster([f"{K}impact_mining_*"], 220, 4.5, decay=0.01, pitch_range=[2.2, 3.0],
                                                                                    gain_range_db=[-14.0, -22.0], hit_seconds=0.03, highpass=2000), -2.0), gain_db=-3.0)], seed=39, crossfade=0.5)
# papier-mache cracking: the crumple, a short tear and a dry card knock
add("papier.crack", "any", "oneshot", takes(3, lambda i: mix(F(f"{M}PAPRHndl_PaperCrumple_OS_01", pitch=0.85 + 0.1 * i, max_seconds=0.35, fade_out=0.08),
                                                            at(F(f"{M}PAPRRip_PaperTear_OS_01", pitch=0.9, max_seconds=0.15, fade_out=0.04), 0.02, -5.0),
                                                            at(kn("impact_wood_light", i, pitch=1.3, lowpass=3000), 0.0, -6.0), trim=True)), seed=40)

SOURCES = {
    "kenney": dict(name="Impact Sounds", author="Kenney (kenney.nl)", url="https://kenney.nl/assets/impact-sounds", licence="CC0-1.0"),
    "meta": dict(name="Oculus Audio Pack 1", author="Oculus VR, LLC (Meta Platforms, Inc.)",
                 url="https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/", licence="CC-BY-4.0"),
}

if __name__ == "__main__":
    with open("sound_list.json", "w", encoding="utf-8") as f:
        json.dump({"version": 1, "sources": SOURCES, "sounds": SOUNDS}, f, indent=1)
        f.write("\n")
    print(f"{len(SOUNDS)} sounds, {sum(len(s['takes']) for s in SOUNDS)} takes")
