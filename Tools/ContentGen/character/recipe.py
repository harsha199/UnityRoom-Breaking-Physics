"""Who the character is: the shape recipe (MakeHuman target weights) and a few measures. Change numbers here and rebuild."""

HEIGHT = 1.75  # m, standing, without shoes

# Macro targets are blended the way MakeHuman does it: every combination weighted by the product of its parts.
FEMALE = 1.0      # 1 woman, 0 man
MUSCLE = 0.62     # 0.5 average, 1 very strong
WEIGHT = 0.42     # 0.5 average
IDEAL = 0.35      # 0 ordinary proportions, 1 "ideal" ones
TALL = 0.30       # how much of the tall body's proportions (longer legs); the final height is set by scale
ETHNIC = {"caucasian": 0.52, "asian": 0.22, "african": 0.26}

# An original face: small moves away from the average, and not quite the same left and right.
FACE = {
    "head/head-oval": 0.45, "head/head-age-incr": 0.06, "head/head-fat-decr": 0.25, "head/head-scale-horiz-decr": 0.18,
    "chin/chin-width-decr": 0.42, "chin/chin-prominent-incr": 0.12, "chin/chin-triangle": 0.12,
    "nose/nose-scale-horiz-decr": 0.12, "nose/nose-hump-incr": 0.10, "nose/nose-point-width-decr": 0.25,
    "nose/nose-width3-decr": 0.10,
    "mouth/mouth-scale-horiz-incr": 0.12, "mouth/mouth-upperlip-volume-incr": 0.28,
    "mouth/mouth-lowerlip-volume-incr": 0.25, "mouth/mouth-cupidsbow-incr": 0.15,
    "cheek/l-cheek-bones-incr": 0.35, "cheek/r-cheek-bones-incr": 0.30,
    "cheek/l-cheek-volume-decr": 0.15, "cheek/r-cheek-volume-decr": 0.20,
    "eyes/l-eye-corner2-up": 0.18, "eyes/r-eye-corner2-up": 0.12,
    "eyes/l-eye-scale-incr": 0.34, "eyes/r-eye-scale-incr": 0.31, "eyes/l-eye-height2-incr": 0.12, "eyes/r-eye-height2-incr": 0.10,
    "eyebrows/eyebrows-trans-backward": 0.10,
    "neck/neck-scale-horiz-decr": 0.38, "neck/neck-scale-depth-decr": 0.15,
    "expression/units/caucasian/mouth-corner-puller": 0.06,
}
BODY = {
    "torso/torso-vshape-incr": 0.12, "torso/torso-muscle-dorsi-incr": 0.15,
    "stomach/stomach-tone-incr": 0.35, "hip/hip-scale-horiz-decr": 0.10,
    "breast/breast-trans-up": 0.15,
}


def macros():
    """{target: weight} for the macro shape."""
    out = {}
    genders = {"female": FEMALE, "male": 1.0 - FEMALE}
    muscle = {"averagemuscle": 1 - abs(MUSCLE - 0.5) * 2, "maxmuscle": max(0, MUSCLE - 0.5) * 2, "minmuscle": max(0, 0.5 - MUSCLE) * 2}
    weight = {"averageweight": 1 - abs(WEIGHT - 0.5) * 2, "maxweight": max(0, WEIGHT - 0.5) * 2, "minweight": max(0, 0.5 - WEIGHT) * 2}
    for g, gw in genders.items():
        if gw <= 0:
            continue
        for e, ew in ETHNIC.items():
            out[f"macrodetails/{e}-{g}-young"] = gw * ew
        for m, mw in muscle.items():
            for w, ww in weight.items():
                k = gw * mw * ww
                if k <= 0:
                    continue
                out[f"macrodetails/universal-{g}-young-{m}-{w}"] = k
                out[f"macrodetails/proportions/{g}-young-{m}-{w}-idealproportions"] = k * IDEAL
                out[f"macrodetails/height/{g}-young-{m}-{w}-maxheight"] = k * TALL
                if g == "female":
                    out[f"breast/female-young-{m}-{w}-averagecup-averagefirmness"] = 0.0
    return out


def full():
    d = macros()
    for part in (FACE, BODY):
        for k, w in part.items():
            d[k] = d.get(k, 0) + w
    return d
