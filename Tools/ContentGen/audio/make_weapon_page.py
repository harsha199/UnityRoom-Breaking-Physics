#!/usr/bin/env python3
"""
The listening page: every weapon's swing, hit and break on one web page with a blind test, to choose the sounds before
they go into the game. Everything is made the way the game will play it (compare_weapons.py), mixed with the item's own
recording where there is one, and stored inside the page as MP3, so it is one file that works on a phone.

The words and the looks are in weapon_page.html; this fills in the sounds, the pictures and the closest pairs.

Run:  python3 Tools/ContentGen/audio/make_weapon_page.py [--out FILE]      (needs numpy, Pillow and ffmpeg)
"""
import argparse
import base64
import io
import json
import pathlib
import subprocess

import numpy as np
from PIL import Image

import compare_weapons as C
import make_weapon_voices as V

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
SR = V.SR
UNDER_BREAK = 0.5  # the weapon under the item's break (owner's choice)

ABOUT = {
    "baseball_bat": "Round, soft whoomp. Hollow wooden tock.", "iron_rod": "Clear whistle. Long clear ring.",
    "sledgehammer_01": "Huge slow whumm. Deep thud.", "frying_pan": "Wide flat wuff. Cast iron gong.",
    "crowbar_01": "Two thin tones. Two-tone ring.", "ornate_medieval_mace": "Torn, growling air. Crunch and a thick ring.",
    "ornate_war_hammer": "Low push with a sharp top. Hard crack.", "cross_pein_hammer": "Small quick flick. High tight tink.",
    "pipe_wrench": "Short, with a loose rattle. Dull clank.", "antique_katana_01": "Clean singing cut. Long thin blade ring.",
    "chef_knife": "Tiny light tss. Tiny tick.", "wooden_axe": "Heavy push. Dull thunk, no ring.",
    "wooden_handle_saber": "Higher, thinner and faster than the katana.", "machete": "Flapping flat steel. Slap with a buzz.",
    "stones": "Short rough flick. Hard dry knock.", "balls": "Baseball: snap, thin hiss, leather tock. Football: hollow foomp, rubbery bounce.",
    "bowling_ball": "Slow heavy heave. Deep thump, then it rolls.", V.SPRAY: "Valve click, then a hiss that gets weaker. Hollow tank clank.",
}



def join(*parts):
    """(sound, start in seconds, gain) on top of each other, rounded off if the sum is too loud."""
    end = max(int(SR * at) + len(x) for x, at, _ in parts)
    out = np.zeros(end)
    for x, at, gain in parts:
        out[int(SR * at):int(SR * at) + len(x)] += gain * x
    over = np.abs(out) > .8
    out[over] = np.sign(out[over]) * (.8 + .17 * np.tanh((np.abs(out[over]) - .8) / .17))
    out[-200:] *= np.linspace(1, 0, 200)
    return out


def clips(s):
    """Every button's takes: 'weapon/button' -> list of sounds."""
    rec, out = V.recorded, {}
    wood = lambda k, t: rec(f"wood_hit_{k}_{t:02d}")
    glass = lambda t: rec(f"glass_break_heavy_{t:02d}")
    for w in V.SWUNG:
        out[f"{w}/swing"] = [C.swing(s, w, seed=t) for t in (1, 2)]
        out[f"{w}/tap"] = [C.swing(s, w, "tap", seed=3)]
        blow = lambda k, t: join((s[f"{w}_hit_{k}_{t}"], 0, .9), (wood(k, t), 0, .55 if k == "heavy" else .3))
        out[f"{w}/hit"] = [blow("heavy", t) for t in (1, 2, 3)]
        out[f"{w}/soft"] = [blow("light", 1)]
        out[f"{w}/break"] = [join((glass(t), 0, .9), (s[f"{w}_hit_heavy_{t}"], 0, UNDER_BREAK)) for t in (1, 2)]
        out[f"{w}/both"] = []
        for t in (1, 2, 3):
            air = C.swing(s, w, seed=10 + t, until_contact=True)
            air[-128:] *= np.linspace(1, 0, 128)    # the blow stops the weapon, and its air with it
            out[f"{w}/both"].append(join((air, 0, 1), (out[f"{w}/hit"][t - 1], len(air) / SR, 1)))
        if w in V.BLADES:
            out[f"{w}/cut"] = [join((rec(f"fabric_rip_short_any_{t:02d}"), .01, .5), (s[f"{w}_slice_{t}"], 0, .9)) for t in (1, 2)]

    for w in V.THROWN:
        full = V.FLIGHT[w][2]
        def throw(power, seconds, take):
            air = C.flight(s, w, full * power, seconds, take)
            air[:800] *= np.linspace(0, 1, 800)
            go, off = s[f"{w}_release"], len(s[f"{w}_release"]) / SR * .6
            hit = off + len(air) / SR
            parts = [(go, 0, .4 + .6 * power), (air, off, 1), (s[f"{w}_land_{take}"], hit, .35 + .65 * power)]
            if w == "football":                     # it keeps 60% of its speed at each bounce
                parts += [(s[f"{w}_land_{1 + (take + i) % 3}"], hit + d, (.35 + .65 * power) * g) for i, (d, g) in enumerate(((.42, .5), (.67, .28), (.82, .15)))]
            if w == "bowling_ball":
                parts.append((roll(power, 1.6), hit + .05, 1))
            return join(*parts)
        out[f"{w}/both"] = [throw(1, .42 if w != "bowling_ball" else .22, t) for t in (1, 2, 3)]
        out[f"{w}/tap"] = [throw(.35, .5 if w != "bowling_ball" else .15, 1)]
        out[f"{w}/swing"] = [join((s[f"{w}_release"], 0, 1), (C.flight(s, w, full, .45, t), .6 * len(s[f"{w}_release"]) / SR, 1)) for t in (4, 5)]
        out[f"{w}/hit"] = [s[f"{w}_land_{t}"] for t in (1, 2, 3)]
        out[f"{w}/break"] = [join((glass(t), 0, .9), (s[f"{w}_land_{t}"], 0, UNDER_BREAK)) for t in (1, 2)]
    out["bowling_ball/roll"] = [join((s["bowling_ball_land_1"], 0, .3), (roll(1, 2.4), .03, 1))]

    w = V.SPRAY
    on, off = s[f"{w}_valve_on"], s[f"{w}_valve_off"]
    out[f"{w}/both"] = [join((on, 0, 1), (.8 * fade(C.spray(s, np.linspace(1, .85, 90), t)), .05, 1), (off, 1.56, 1)) for t in (1, 2)]
    out[f"{w}/swing"] = out[f"{w}/both"]
    empty = fade(C.spray(s, np.linspace(.6, 0, 180), 3))
    out[f"{w}/empty"] = [join((on, 0, 1), (.8 * empty, .05, 1), (s[f"{w}_sputter"], 3.0, .5), (off, 4.6, 1))]
    fly = C.flight(s, w, 5.2, .35, 1)
    out[f"{w}/throw"] = [join((s[f"{w}_release"], 0, 1), (fly, .2, 1), (s[f"{w}_land_{t}"], .55, .9)) for t in (1, 2)]
    out[f"{w}/hit"] = [s[f"{w}_land_{t}"] for t in (1, 2, 3)]
    out[f"{w}/break"] = [join((glass(t), 0, .9), (s[f"{w}_land_{t}"], 0, UNDER_BREAK)) for t in (1, 2)]
    return out


WOOD = [
    {"id": "wood_chop", "name": "A chop that sticks", "about": "The edge bites into a log and stays there. Short: one knock.",
     "keys": [["axe", "Axe"], ["machete", "Machete"], ["katana", "Katana"], ["knife", "Knife"]]},
    {"id": "wood_split", "name": "Wood that breaks", "about": "It cracks, the fibres tear, and the pieces drop.",
     "keys": [["crack", "A crack opens"], ["piece", "A piece splits off"], ["through", "Breaks through"], ["bat", "Broken by a bat"]]},
    {"id": "wood_both", "name": "Chop until it breaks", "about": "Two chops that stick, then the one that goes through.", "keys": [["axe", "Play it"]]},
]


def wood_clips(s):
    """An axe in wood, and wood giving way, as the game mixes them (make_wood_sounds.py has the recordings)."""
    def bite(weapon, take):
        sound, pitch = V.CHOP[weapon]
        x = V.recorded(f"{sound.replace('.', '_')}_any_{take:02d}")
        return np.interp(np.arange(0, len(x) - 1, pitch), np.arange(len(x)), x)
    gives = lambda layer, t: V.recorded(f"wood_break_{layer}_{t:02d}")
    axe = "wooden_axe"
    split = lambda layer, t: join((gives(layer, t), 0, .95), (bite(axe, t), 0, .55))
    out = {f"wood_chop/{k}": [bite(w, t) for t in range(1, 1 + n)] for k, w, n in
           (("axe", axe, 6), ("machete", "machete", 5), ("katana", "antique_katana_01", 5), ("knife", "chef_knife", 5))}
    out["wood_split/crack"] = [split("light", t) for t in (1, 2, 3, 4)]
    out["wood_split/piece"] = [split("medium", t) for t in (1, 2, 3, 4)]
    out["wood_split/through"] = [split("heavy", t) for t in (1, 2, 3, 4)]
    out["wood_split/bat"] = [join((gives("heavy", t), 0, .9), (gives("light", t), 0, .5), (s[f"baseball_bat_hit_heavy_{t}"], 0, UNDER_BREAK)) for t in (1, 2, 3)]
    out["wood_both/axe"] = [join((bite(axe, t), 0, 1), (bite(axe, t + 3), .85, 1), (split("heavy", t), 1.7, 1)) for t in (1, 2, 3)]
    return out


NAMED = [["glass", "Glass"], ["ceramic", "Porcelain"], ["wood", "Wood"], ["metal", "Metal"], ["stone", "Stone"], ["electronics", "Electronics"], ["plastic", "Plastic"],
         ["paper", "Cardboard"], ["soft", "Leather, cake"], ["wet", "Fruit"], ["sand", "Sand"], ["cloth", "Cloth, foam"], ["candy", "Candy"]]
NEW = [["wet", "Fruit"], ["candy", "Candy"], ["sand", "Sand"], ["cloth", "Cloth, foam"]]
FALLS = [
    {"id": "mat_pan", "name": "One pan, 13 materials", "about": "The same hard hit with the Frying Pan. You hear the pan and what it hits.", "keys": NAMED},
    {"id": "mat_hammer", "name": "One hammer, 13 materials", "about": "The same with the Sledgehammer.", "keys": NAMED},
    {"id": "mat_new", "name": "Four new materials", "about": "New sounds, alone. Each plays a light, a medium and a hard hit.", "keys": NEW},
    {"id": "mat_burst", "name": "Fruit and candy that break", "about": "Hit with the bat until they burst.", "keys": [["wet", "Melon"], ["candy", "Candy"]]},
    {"id": "fall_glass", "name": "A bottle breaks and falls", "about": "The same break over four floors. Listen to the pieces landing.",
     "keys": [["wood", "On floorboards"], ["stone", "On stone"], ["metal", "On metal"], ["soft", "On a rubber mat"]]},
    {"id": "fall_big", "name": "Heavy things come down", "about": "Three big pieces land one after another, and small ones between them.",
     "keys": [["wood", "Wooden chair"], ["electronics", "Television"], ["stone", "Marble bust"], ["metal", "Metal cabinet"], ["wet", "Melon"]]},
]


def fall_clips(s):
    """The weapon, the material and the floor, as loud against each other as the game plays them (MaterialSounds.Land)."""
    rec = lambda kind, layer, t: V.recorded(f"{kind.replace('.', '_')}_{layer}_{t:02d}")
    level = lambda loud: .15 + .85 * loud
    pitched = lambda x, pitch: np.interp(np.arange(0, len(x) - 1, pitch), np.arange(len(x)), x)
    out = {}
    for card, weapon in (("mat_pan", "frying_pan"), ("mat_hammer", "sledgehammer_01")):
        for family, _ in NAMED:
            out[f"{card}/{family}"] = [join((s[f"{weapon}_hit_heavy_{t}"], 0, .8), (rec(f"{family}.hit", "heavy", t), 0, .9)) for t in (1, 2)]
    for family, _ in NEW:
        out[f"mat_new/{family}"] = [join((rec(f"{family}.hit", "light", t), 0, .7), (rec(f"{family}.hit", "medium", t), .55, .85), (rec(f"{family}.hit", "heavy", t), 1.2, 1)) for t in (1, 2)]
    for family in ("wet", "candy"):
        out[f"mat_burst/{family}"] = [join((rec(f"{family}.break", "heavy", t), 0, .9), (rec(f"{family}.break", "light", t), 0, .7), (s[f"baseball_bat_hit_heavy_{t}"], 0, UNDER_BREAK)) for t in (1, 2)]

    HARD = {"wood": .7, "stone": .9, "metal": 1., "soft": .3}

    def fall(family, floor, weight, take):
        """It breaks, three big pieces come down, and the small ones between them."""
        rng = np.random.default_rng(100 * take + len(family) + 10 * len(floor))
        dull = .45 + .55 * HARD[floor]
        big, under = ("medium", "light") if weight < 1 else ("heavy", "medium")
        parts = [(rec(f"{family}.break", "heavy", take), 0, .8), (rec(f"{family}.break", "light", take), 0, .6)]
        for i, at in enumerate((.46, .62, .83)):
            loud = (.75, .6, .5)[i]
            parts.append((pitched(rec(f"{family}.hit", big, 1 + (take + i) % 3), (.85, 1., 1.15)[i]), at, level(loud * dull)))
            parts.append((rec(f"{floor}.hit", under, 1 + (take + i) % 3), at, level(loud * .6 * HARD[floor])))
        for _ in range(9):
            parts.append((pitched(rec(f"{family}.debris", "any", 1 + rng.integers(4)), rng.uniform(.9, 1.25)), rng.uniform(.4, 1.25), .7 * level(dull * rng.uniform(.1, .6))))
        return join(*parts)
    for floor, _ in FALLS[4]["keys"]:
        out[f"fall_glass/{floor}"] = [fall("glass", floor, .5, t) for t in (1, 2, 3)]
    for family, _ in FALLS[5]["keys"]:
        out[f"fall_big/{family}"] = [fall(family, "wood", 3, t) for t in (1, 2)]
    return out


def fade(x, n=600):
    x = x.copy()
    x[:n] *= np.linspace(0, 1, n)
    x[-n:] *= np.linspace(1, 0, n)
    return x


def roll(power, seconds):
    """The recording the game already has, slowing down."""
    x = V.recorded("bowling_roll_any_01")
    v = power * np.linspace(1, .15, int(seconds * 60))
    return fade(C.live([x], [.7 * v], .7 + .3 * v))


def mp3(x):
    pcm = (np.clip(x, -1, 1) * 32767).astype("<i2").tobytes()
    run = subprocess.run(["ffmpeg", "-v", "error", "-f", "s16le", "-ar", str(SR), "-ac", "1", "-i", "-", "-map_metadata", "-1",
                          "-c:a", "libmp3lame", "-b:a", "112k", "-f", "mp3", "-"], input=pcm, capture_output=True, check=True)
    return base64.b64encode(run.stdout).decode()


def picture(model):
    found = sorted((ROOT / "Assets" / "Models").glob(f"*/{model}/{model}_thumb.png"))
    image = Image.open(found[0]).convert("RGBA").resize((144, 144), Image.LANCZOS)
    data = io.BytesIO()
    image.save(data, "WEBP", quality=80)
    return "data:image/webp;base64," + base64.b64encode(data.getvalue()).decode()


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--out", type=pathlib.Path, default=ROOT / "Builds" / "ListeningPage" / "weapon_sounds.html")
    out = p.parse_args().out
    sounds = V.make()
    V.check(sounds)
    swings, hits = C.all_pairs(sounds)

    menu = [(w, n, g, w) for w, (n, g, _) in V.SWUNG.items()]
    menu += [("stones", "Stones", "Throw", "stone_a"), ("balls", "Balls", "Throw", "baseball_01"), ("bowling_ball", "Bowling Ball", "Throw", "bowling_ball"),
             (V.SPRAY, "Fire Extinguisher", "Spray", V.SPRAY)]
    assert len(menu) == 18
    every = {**clips(sounds), **wood_clips(sounds), **fall_clips(sounds)}
    for name, takes in every.items():
        for x in takes:
            assert np.max(np.abs(x)) <= .98 and np.max(np.abs(x)) > .02, name
    data = {
        "weapons": [{"id": w, "name": n, "group": g, "about": ABOUT[w], "pic": picture(m)} for w, n, g, m in menu],
        "wood": WOOD,
        "falls": FALLS,
        "ball": {"football": picture("football")},
        "near": {"swing": [(a, b, round(d, 1)) for d, a, b in swings[:5]], "hit": [(a, b, round(d, 1)) for d, a, b in hits[:5]]},
        "names": C.NAMES,
        "sounds": {name: [mp3(x) for x in takes] for name, takes in every.items()},
    }
    page = (HERE / "weapon_page.html").read_text(encoding="utf-8").replace("/*DATA*/null", json.dumps(data, separators=(",", ":")).replace("</", "<\\/"))
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(page, encoding="utf-8")
    print(f"{out}: {sum(map(len, every.values()))} sounds, {len(page) / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
