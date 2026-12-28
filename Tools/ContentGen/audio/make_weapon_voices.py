#!/usr/bin/env python3
"""
One voice for each of the 18 weapons (sound plan, phase 2), synthesized with make_sfx.py's building blocks:
  <id>_air_body, <id>_air_bright   two seamless one-second loops, mixed live by speed and by the edge
  <id>_hit_<light|medium|heavy>_N  the weapon's own knock, played over the item's
  <blade>_slice_N                  a blade going through something
  thrown things: _release, _flight (loop), _land; the extinguisher: _valve_on, _valve_off, _hiss (loop), _sputter, _land

Swings: noise shaped around one pitch per loop. Thick things are low, thin ones high; a smooth bar or blade is narrow
(nearly a tone), a flat or flanged thing is broad and rough. Both loops are equally loud to the ear (A-weighting), so
mixing them changes the colour and never the level.
Hits: a struck bar or plate rings at pitches given by its shape, and the hand on the grip shortens the ring. The first
milliseconds are a real click from the CC0 hits (Impact Sounds by Kenney) in Audio/Recorded. The bowling ball's landing
and the hiss are recordings the game already has. Bass is moved up to where a phone's speaker can play it.
Between weapons: the same ear-weighted loudness first, then a little more for the heavy ones and less for the small, so
a sledgehammer is never quieter than a katana just because the ear is weaker for low sounds.

Run:  python3 Tools/ContentGen/audio/make_weapon_voices.py     (the output is the same every time)
It writes Assets/_Project/Audio/Weapons, and voices.json there: how each weapon mixes them. Setup Project turns that into
the game's WeaponVoice files. The owner picked these on the listening page (make_weapon_page.py): listen there again
before changing a recipe.
"""
import argparse
import json
import pathlib
import sys
import wave

import numpy as np

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1]))
import make_sfx as S  # noqa: E402

SR = S.SR
RECORDED = S.OUT.parent / "Recorded"
GAME = S.OUT.parent / "Weapons"
LOOP = 64 * 689  # 44,096 samples: whole ADPCM blocks, so the compressed loop has no gap
STRENGTHS = ("light", "medium", "heavy")


class Air:
    """How a weapon's air sounds: two bands (centre Hz, width in octaves), the bright one's share, roughness (Hz, depth), level."""
    def __init__(self, body, bright, share, rough=(0, 0.0), level=1.0):
        self.body, self.bright, self.share, self.rough, self.level = body, bright, share, rough, level


# id: (menu name, group, air)
SWUNG = {
    "baseball_bat":         ("Baseball Bat", "Smash", Air((360, 1.2), (1400, 1.5), .20)),
    "iron_rod":             ("Iron Rod", "Smash", Air((620, .15), (1250, .2), .45)),
    "sledgehammer_01":      ("Sledgehammer", "Smash", Air((190, 1.6), (700, 1.5), .15, level=1.25)),
    "frying_pan":           ("Frying Pan", "Smash", Air((560, .8), (1000, .8), .45, (110, .9))),
    "crowbar_01":           ("Crowbar", "Smash", Air((480, .3), (1900, .4), .45)),
    "ornate_medieval_mace": ("Medieval Mace", "Smash", Air((240, 1.2), (2000, 1.6), .45, (75, .8), 1.1)),
    "ornate_war_hammer":    ("War Hammer", "Smash", Air((250, 1.0), (2200, .8), .35, level=1.1)),
    "cross_pein_hammer":    ("Cross-Pein Hammer", "Smash", Air((800, .8), (2600, 1.0), .30, level=.8)),
    "pipe_wrench":          ("Pipe Wrench", "Smash", Air((420, 1.2), (3200, .5), .45, (45, .9))),
    "antique_katana_01":    ("Katana", "Cut", Air((1100, .25), (4200, .6), .60)),
    "chef_knife":           ("Chef's Knife", "Cut", Air((2600, .7), (7000, 1.2), .60, level=.65)),
    "wooden_axe":           ("Axe", "Cut", Air((270, 1.0), (1100, .7), .45, level=1.1)),
    "wooden_handle_saber":  ("Saber", "Cut", Air((1700, .3), (5600, .8), .55, level=.9)),
    "machete":              ("Machete", "Cut", Air((900, 1.3), (3000, 1.6), .60, (140, .6))),
}
BLADES = [w for w, (_, group, _) in SWUNG.items() if group == "Cut"]
THROWN = {"stones": "Stones", "baseball_01": "Baseball", "football": "Football", "bowling_ball": "Bowling Ball"}
SPRAY = "korean_fire_extinguisher_01"

# Flight: (Hz, octaves), roughness; the speed (m/s) of a full throw.
FLIGHT = {
    "stones": ((900, 1.0), (24, .9), 24.0), "baseball_01": ((3000, .5), (0, 0), 24.0),
    "football": ((560, .8), (11, .7), 20.0), "bowling_ball": ((250, .45), (0, 0), 4.0), SPRAY: ((300, .9), (7, .8), 5.2),
}

# What a blade biting into wood plays (make_wood_sounds.py): the recordings and how fast they run. A small blade bites higher.
CHOP = {"wooden_axe": ("weapon.chop", 1.0), "machete": ("weapon.nick", .9), "wooden_handle_saber": ("weapon.nick", 1.0),
        "antique_katana_01": ("weapon.nick", 1.08), "chef_knife": ("weapon.nick", 1.3)}


# ------------------------------------------------------------------------------------------------ what the ear hears

def ear(f):
    """A-weighting, as a gain: how strongly the ear hears a pitch."""
    f = np.maximum(f, 1.0)
    return 1.2589 * 12194 ** 2 * f ** 4 / ((f ** 2 + 20.6 ** 2) * np.sqrt((f ** 2 + 107.7 ** 2) * (f ** 2 + 737.9 ** 2)) * (f ** 2 + 12194 ** 2))


def heard(x):
    """Loudness of a sound (RMS, ear-weighted)."""
    spectrum = np.abs(np.fft.rfft(x)) * ear(np.fft.rfftfreq(len(x), 1 / SR))
    return np.sqrt(2 * np.sum(spectrum ** 2)) / len(x)


# ------------------------------------------------------------------------------------------------ loops

def loop(rng, centre, octaves, rough=(0, 0.0)):
    """Noise around one pitch that runs round: shaped in the frequency domain, so the last sample meets the first."""
    spectrum = np.fft.rfft(rng.standard_normal(LOOP))
    f = np.maximum(np.fft.rfftfreq(LOOP, 1 / SR), 1.0)
    x = np.fft.irfft(spectrum * np.exp(-0.5 * (np.log2(f / centre) / (octaves / 2)) ** 2), LOOP)
    if octaves < 0.5:  # a narrow band swells and fades on its own; half-flatten it so no swing falls into a hole
        envelope = np.abs(np.fft.ifft(np.fft.fft(x) * np.where(np.fft.fftfreq(LOOP) > 0, 2, 0)))
        x = x / np.sqrt(envelope + 0.15 * np.max(envelope))
    beats, depth = rough
    if beats:  # torn air: whole beats per loop, with soft edges
        phase = 2 * np.pi * beats * np.arange(LOOP) / LOOP
        x = x * (1 - depth * (0.5 + 0.5 * np.tanh(3 * np.sin(phase))))
    x = x / np.std(x)
    return np.tanh(x / 1.8)             # rounds the rare spikes off: more loudness for the same peak


def equal(loops, levels=None):
    """All the loops (by name) at one loudness for the ear, times their weapon's level; the highest peak of all is -1 dB."""
    loops = {k: x / heard(x) * (levels or {}).get(k, 1.0) for k, x in loops.items()}
    peak = max(np.max(np.abs(x)) for x in loops.values())
    return {k: 0.89 * x / peak for k, x in loops.items()}


def loudest(x, window=0.03):
    """The ear-weighted loudness of the loudest 30 ms."""
    n = int(SR * window)
    return max(heard(x[i:i + n]) for i in range(0, max(1, len(x) - n), n // 3))


HIT_LEVEL = {"sledgehammer_01": 1.15, "wooden_axe": 1.0, "chef_knife": .55, "cross_pein_hammer": .8}
HIT_LOUDNESS = 0.2  # a heavy blow's loudest 30 ms, ear-weighted


def balanced(x, level=1.0):
    """A blow at the common loudness. Low ones run out of peak first, so they are squeezed a little to get there."""
    want = HIT_LOUDNESS * level
    x = 0.89 * x / np.max(np.abs(x))
    for _ in range(8):
        have = loudest(x)
        if have >= want:
            return x * want / have
        x = np.tanh(1.25 * x)
        x = 0.89 * x / np.max(np.abs(x))
    return x


# ------------------------------------------------------------------------------------------------ hits

def recorded(name):
    with wave.open(str(RECORDED / f"{name}.wav")) as w:
        assert w.getframerate() == SR and w.getsampwidth() == 2, name
        x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(float) / 32768
        return x.reshape(-1, w.getnchannels()).mean(1)


def fade_end(x, share):
    """The last part of a sound led down to nothing, so it never stops with a tick."""
    n = int(len(x) * share)
    x[len(x) - n:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, n))
    return x


def finish(x, peak=.89, fade=.04):
    """make_sfx's finish, without the silence behind the sound (its filter would put a faint echo of the start there)."""
    loud = np.nonzero(np.abs(x) > 0.001 * np.max(np.abs(x)))[0]
    n = min(len(x), int(loud[-1]) + 1)
    x = S.finish(np.append(x[:n], np.zeros(int(SR * .1))), peak)[:n]
    return fade_end(x, min(1, SR * fade / len(x)))


def click(kind, strength, take, length=0.006, lo=None, hi=None):
    """The first milliseconds of a real CC0 knock: the contact itself, without that thing's own ring."""
    x = S.band(recorded(f"{kind}_hit_{strength}_{take:02d}"), lo, hi) if lo or hi else recorded(f"{kind}_hit_{strength}_{take:02d}")
    n = int(SR * length)
    x = x[:n] * np.linspace(1, 0, n) ** 1.5
    return x / np.max(np.abs(x))


def ring(rng, modes, length):
    """
    A struck thing: (Hz, seconds to fall to 37%, strength) for each pitch it rings at. A blow starts them all together.
    Each take is hit in a slightly different place: the pitches stay, their strengths move.
    """
    t = S.times(length)
    out = sum(a * S.uni(rng, .75, 1.25) * np.sin(2 * np.pi * f * t + S.uni(rng, 0, .4)) * np.exp(-t / tau) for f, tau, a in modes)
    return fade_end(out * np.minimum(1, t / .0004), .5)


def body(rng, high, low, tau, drive=1.6):
    """The weight behind a blow. Driven a little, so a phone speaker plays its harmonics where it cannot play the bass."""
    x = S.thump(tau * 6, high * S.uni(rng, .96, 1.04), low, tau * 0.35, tau, 0.0012)
    return fade_end(np.tanh(drive * x) / np.tanh(drive), .5)


def hit(weapon, strength, take, rng):
    k = STRENGTHS.index(strength)       # a harder blow is heavier, brighter and rings a little longer
    heavy, hard, long = (.55, .8, 1.0)[k], (.55, .8, 1.0)[k], (.8, .9, 1.0)[k]
    c = lambda kind, length=.006, lo=None, hi=None: click(kind, strength, take, length, lo, hi)
    n = lambda tau, lo, hi: S.burst(rng, tau * 8, tau, lo, hi)
    r = lambda length, *modes: ring(rng, [(f, t * long, a * (1 if i == 0 else hard)) for i, (f, t, a) in enumerate(modes)], length)

    if weapon == "baseball_bat":        # hollow wooden "tock"
        parts = [(c("wood", .010), 0, .7), (r(.30, (560, .040, 1), (1180, .022, .55), (2010, .010, .25)), 0, .9), (body(rng, 230, 165, .035), 0, .55 * heavy)]
    elif weapon == "iron_rod":          # long clear ring of a thin bar, one metre long
        parts = [(c("metal", .004, 1500), 0, .5), (r(1.0, (795, .30, 1), (1187, .26, .8), (1658, .22, .6), (2207, .17, .45), (2834, .12, .3)), 0, 1.0)]
    elif weapon == "sledgehammer_01":   # deep thud, a very short tick of steel
        parts = [(c("metal", .008, None, 3000), 0, .35), (body(rng, 210, 82, .085, 3.0), 0, 1.0), (n(.018, 120, 700), 0, .6), (r(.25, (1240, .032, 1), (2050, .018, .5)), 0, .42)]
    elif weapon == "ornate_war_hammer": # hard crack, short steel
        parts = [(c("stone", .008), 0, .9), (n(.006, 1200, 9000), 0, .9), (r(.28, (2130, .050, 1), (3420, .034, .7), (5150, .02, .4)), 0, .50), (body(rng, 260, 130, .045, 2.2), 0, .7 * heavy)]
    elif weapon == "ornate_medieval_mace":  # crunch of the flanges one after another, thick ring
        bites = [(n(.007, 700, 5000), float(t), float(a)) for t, a in zip(np.cumsum(rng.uniform(.006, .013, 5)), (.8, .7, .55, .4, .3))]
        parts = [(c("metal", .008), 0, .7), (r(.65, (820, .115, 1), (1370, .090, .8), (2260, .060, .5)), 0, .60), (body(rng, 220, 120, .05, 2.2), 0, .7 * heavy)] + bites
    elif weapon == "frying_pan":        # cast iron "gong": one clear low note, its pairs beating slowly
        parts = [(c("metal", .005, None, 4000), 0, .35), (r(1.0, (440, .33, 1), (446, .33, .7), (905, .24, .55), (1490, .16, .40), (1502, .16, .3), (2210, .09, .2)), 0, 1.0)]
    elif weapon == "cross_pein_hammer": # high tight "tink"
        parts = [(c("metal", .003, 2500), 0, .7), (r(.32, (3750, .030, 1), (5900, .020, .5)), 0, .8), (r(.1, (520, .014, 1)), 0, .45), (body(rng, 330, 240, .012), 0, .35 * heavy)]
    elif weapon == "pipe_wrench":       # dull clank, then the loose jaw
        jaw = [(r(.05, (3400, .010, 1), (4300, .007, .6)), float(t), float(a)) for t, a in zip(np.cumsum(rng.uniform(.020, .032, 4)), (.55, .42, .3, .18))]
        parts = [(c("metal", .007, None, 5000), 0, .6), (r(.32, (640, .045, 1), (1130, .034, .8), (1720, .022, .5)), 0, .85)] + jaw
    elif weapon == "crowbar_01":        # two tones, bar and hook, shorter than the rod
        parts = [(c("metal", .005, 800), 0, .6), (r(.60, (1010, .110, 1), (1420, .100, .95), (3220, .035, .3)), 0, .95)]
    elif weapon == "antique_katana_01": # long thin blade
        parts = [(c("metal", .003, 3000), 0, .55), (r(1.0, (1850, .27, 1), (1862, .27, .6), (3120, .21, .7), (4720, .14, .5), (6600, .08, .3)), 0, .9)]
    elif weapon == "wooden_handle_saber":   # higher and shorter than the katana
        parts = [(c("metal", .003, 4000), 0, .6), (r(.60, (2900, .105, 1), (4650, .085, .75), (7050, .05, .5)), 0, .9)]
    elif weapon == "machete":           # flat slap, then the thin steel buzzes
        t = S.times(.5)
        buzz = r(.5, (520, .075, 1), (760, .070, .8), (1130, .060, .7), (1580, .045, .5)) * (0.35 + 0.65 * np.abs(np.sin(np.pi * 92 * t)))
        parts = [(c("wood", .004), 0, .4), (n(.011, 600, 3500), 0, .9), (buzz, 0, .9)]
    elif weapon == "wooden_axe":        # thunk: the head bites, the wooden handle knocks, no ring
        parts = [(c("wood", .012), 0, .8), (n(.014, 500, 2200), 0, .9), (r(.2, (430, .035, 1), (690, .026, .8)), 0, .9), (body(rng, 200, 110, .05, 2.6), 0, .6 * heavy)]
    elif weapon == "chef_knife":        # tiny tick
        parts = [(c("metal", .002, 4000), 0, .6), (r(.09, (5800, .012, 1), (8200, .008, .7)), 0, .8), (n(.0025, 3000, 12000), 0, .4)]
    else:
        raise KeyError(weapon)
    level = (.45, .68, 1.0)[k]
    return balanced(finish(S.mix(1.0, parts), .89, .04), HIT_LEVEL.get(weapon, 1.0)) * level


def slice_(weapon, rng):
    """A blade through something: a short hiss whose pitch slides down, long and thin for a long thin blade."""
    top, low, length = {"antique_katana_01": (6500, 3000, .17), "wooden_handle_saber": (8500, 4300, .13), "machete": (4200, 1500, .12),
                        "wooden_axe": (1700, 650, .09), "chef_knife": (9500, 6500, .06)}[weapon]
    n, out = int(SR * length), 0
    t = np.arange(n) / n
    for i in range(6):                  # six bands, one after another: the slide
        centre = top * (low / top) ** (i / 5)
        x = S.noise(rng, length, centre / 1.35, centre * 1.35)[:n]
        out = out + x * np.exp(-0.5 * ((t - (.12 + .14 * i)) / .11) ** 2)
    return finish(out * np.minimum(1, t / .03), .7, .02)


# ------------------------------------------------------------------------------------------------ thrown and sprayed

def release(weapon, rng):
    """The arm and the thing leaving it: rises fast, gone in a moment."""
    centre, octaves, length, peak, level = {
        "stones": (1300, 1.4, .13, .45, .8), "baseball_01": (2300, .9, .10, .55, .8), "football": (560, .8, .20, .35, .9),
        "bowling_ball": (250, .5, .42, .60, 1.0), SPRAY: (280, 1.4, .36, .55, 1.0)}[weapon]
    n = int(SR * length)
    t = np.arange(n) / n
    x = np.resize(loop(rng, centre, octaves, (60, .8) if weapon == "stones" else (0, 0)), n)
    x = x * np.where(t < peak, (t / peak) ** 2, ((1 - t) / (1 - peak)) ** 1.5)
    x = x / np.max(np.abs(x))
    if weapon == "baseball_01":         # fingers snap off the leather
        x = S.mix(length + .03, [(x, 0, 1), (S.burst(rng, .012, .002, 1800, 8000), length * peak, .7)])
    if weapon == "football":            # hollow "foomp"
        x = S.mix(length + .1, [(x, 0, .7), (body(rng, 420, 330, .035), length * .25, .5)])
    return balanced(finish(x, .89, .02), .7 * level)


def land(weapon, take, rng):
    if weapon == "stones":              # hard dry knock, then a crumb or two
        crumbs = [(S.burst(rng, .02, .003, 1800, 7000), S.uni(rng, .05, .2), S.uni(rng, .08, .2)) for _ in range(3)]
        x = S.mix(.4, [(click("stone", "heavy", take, .06), 0, .9), (ring(rng, [(1250, .011, 1), (2350, .007, .7)], .1), 0, .7), (body(rng, 260, 170, .018), 0, .4)] + crumbs)
    elif weapon == "baseball_01":       # leather "tock"
        x = S.mix(.3, [(S.burst(rng, .06, .008, 300, 2000), 0, .8), (ring(rng, [(780, .016, 1), (1330, .008, .4)], .12), 0, .9), (click("soft", "heavy", take, .03), 0, .5)])
    elif weapon == "football":          # rubber skin and the air inside
        x = S.mix(.5, [(S.burst(rng, .05, .006, 200, 1500), 0, .5), (body(rng, 250, 185, .06, 1.8), 0, .8), (ring(rng, [(410, .075, 1), (655, .05, .5), (930, .03, .25)], .4), 0, .7)])
    elif weapon == "bowling_ball":      # the recording the game already has
        return balanced(finish(recorded(f"bowling_thump_any_{take:02d}")[: SR], .89, .05), 1.15)
    else:                               # hollow steel tank
        x = S.mix(1.0, [(click("metal", "heavy", take, .02), 0, .6), (body(rng, 230, 140, .06, 2.4), 0, .7), (S.burst(rng, .2, .03, 250, 900), 0, .5),
                        (ring(rng, [(610, .21, 1), (742, .20, .9), (1015, .15, .8), (1385, .12, .6), (1960, .08, .4)], 1.0), 0, .7)])
    return balanced(finish(x, .89, .04))


def valve(on, rng):
    """The lever: two clicks down, one back up."""
    tick = lambda f, a: (S.mix(.08, [(ring(rng, [(f, .007, 1), (f * 1.62, .004, .6)], .06), 0, 1), (S.burst(rng, .01, .0012, 2500), 0, .8)]), a)
    parts = [(tick(1900, 0)[0], 0, .7), (tick(2600, 0)[0], .035, 1)] if on else [(tick(1500, 0)[0], 0, 1)]
    return finish(S.mix(.13, parts), .5, .02)


def hiss():
    """The recorded hiss as a seamless second: its end is folded into its start."""
    x, fold = recorded("extinguisher_hiss_any_01"), 64 * 100
    start = (len(x) - LOOP - fold) // 2
    assert start >= 0, f"the hiss is too short ({len(x) / SR:.2f} s)"
    x = x[start:start + LOOP + fold]
    ramp = np.linspace(0, np.pi / 2, fold)
    y = x[:LOOP].copy()
    y[:fold] = x[:fold] * np.sin(ramp) + x[LOOP:] * np.cos(ramp)
    return y


def sputter(rng):
    """The last gas, spitting: drops of hiss, further and further apart."""
    parts, at = [], 0.0
    while at < 1.35:
        parts.append((S.burst(rng, .09, S.uni(rng, .012, .03), 700, 6000, .003), at, S.uni(rng, .5, 1) * (1 - at / 1.7)))
        at += S.uni(rng, .035, .06) * (1 + 2.2 * at)
    return finish(S.mix(1.5, parts), .6, .03)


# ------------------------------------------------------------------------------------------------ all of them

def make():
    """Every sound by name. Each has its own seed, so changing one weapon leaves the others exactly as they were."""
    rng = lambda i, j=0: np.random.default_rng([62000, i, j])
    sounds, air_loops, levels = {}, {}, {}
    for i, (weapon, (_, _, air)) in enumerate(SWUNG.items()):
        for j, part in enumerate(("body", "bright")):
            air_loops[f"{weapon}_air_{part}"] = loop(rng(i, j), *getattr(air, part), air.rough)
            levels[f"{weapon}_air_{part}"] = air.level
        for s, strength in enumerate(STRENGTHS):
            for take in (1, 2, 3):
                sounds[f"{weapon}_hit_{strength}_{take}"] = hit(weapon, strength, take, rng(i, 10 + 10 * s + take))
        if weapon in BLADES:
            for take in (1, 2, 3):
                sounds[f"{weapon}_slice_{take}"] = slice_(weapon, rng(i, 50 + take))
    for i, weapon in enumerate((*THROWN, SPRAY), len(SWUNG)):
        band, rough, _ = FLIGHT[weapon]
        sounds[f"{weapon}_release"] = release(weapon, rng(i, 0))
        air_loops[f"{weapon}_flight"] = loop(rng(i, 1), *band, rough)
        for take in (1, 2, 3):
            sounds[f"{weapon}_land_{take}"] = land(weapon, take, rng(i, 10 + take))
    i = len(SWUNG) + len(THROWN)
    sounds[f"{SPRAY}_valve_on"], sounds[f"{SPRAY}_valve_off"] = valve(True, rng(i, 20)), valve(False, rng(i, 21))
    air_loops[f"{SPRAY}_hiss"] = hiss()
    sounds[f"{SPRAY}_sputter"] = sputter(rng(i, 22))
    sounds.update(equal(air_loops, levels))
    return sounds


def is_loop(name):
    return name.endswith(("_air_body", "_air_bright", "_flight", "_hiss"))


def check(sounds):
    for name, x in sounds.items():
        assert np.all(np.isfinite(x)) and np.max(np.abs(x)) <= 0.9, f"{name}: clips"
        if is_loop(name):
            seam, inside = abs(x[0] - x[-1]), np.max(np.abs(np.diff(x)))
            assert len(x) % 64 == 0 and seam <= inside, f"{name}: the loop clicks"
        else:
            assert len(x) / SR <= (1.6 if "sputter" in name else 1.05), f"{name}: {len(x) / SR:.2f} s is too long"
            assert np.argmax(np.abs(x)) / SR < 0.05 or "_hit_" not in name, f"{name}: starts late"
    for weapon in SWUNG:
        a, b = heard(sounds[f"{weapon}_air_body"]), heard(sounds[f"{weapon}_air_bright"])
        assert abs(20 * np.log10(a / b)) < 0.1, f"{weapon}: the two loops are not equally loud"


def voices():
    """voices.json: what the game needs to know to mix each voice (compare_weapons.py has the formulas)."""
    frames = json.loads((pathlib.Path(__file__).parent / "weapon_swings.json").read_text())
    out = []
    for w, (_, _, air) in SWUNG.items():
        chop, pitch = CHOP.get(w, ("", 1.0))
        out.append({"id": w, "weapon": w, "fullSpeed": max(f[0] for f in frames[w]["full"] if f[1] == 1), "brightShare": air.share, "chop": chop, "chopPitch": pitch})
    for w in FLIGHT:
        out.append({"id": w, "weapon": "balls" if w in ("baseball_01", "football") else w, "flightSpeed": FLIGHT[w][2]})
    return {"version": 1, "voices": out}


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--out", type=pathlib.Path, default=GAME)
    out = p.parse_args().out
    sounds = make()
    check(sounds)
    S.OUT = out
    seconds = sum(S.write(name, x) for name, x in sounds.items())
    (out / "voices.json").write_text(json.dumps(voices(), indent=1) + "\n", encoding="utf-8", newline="\n")
    print(f"{len(sounds)} sounds, {seconds:.0f} s; about {seconds * SR * 36 / 64 / 1e6:.1f} MB in the app (ADPCM)")


if __name__ == "__main__":
    main()
