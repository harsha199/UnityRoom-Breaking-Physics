# interiors.py - the cut-face ("interior") material of every kind of item, in one place (spec 6.1 step 7).
#
# A piece's interior is its last material slot, named Interior_<Kind>. model.json's "interior" field carries the
# kind in snake case ("carrot_cake"), which Unity maps to its own interior material (Task 6.1).
import re

import model_items

# The interior kind for each RealMaterial; food items name their own flesh in the catalogue.
FOR_REAL = {
    "Concrete": "Concrete", "Tile": "Porcelain", "Plywood": "Wood", "Pine": "Wood", "Oak": "Wood", "Glass": "Glass",
    "Porcelain": "Porcelain", "Terracotta": "Terracotta", "Marble": "Marble", "Sandstone": "Stone", "Steel": "Metal",
    "CastIron": "Metal", "Brass": "Metal", "Aluminium": "Metal", "ABS": "Plastic", "HDPE": "Plastic",
    "Polycarbonate": "Polycarbonate", "Fruit": "Apple", "Cake": "CarrotCake", "Watermelon": "WatermelonFlesh",
    "Pumpkin": "PumpkinFlesh", "PapierMache": "Cardboard", "BowlingResin": "Plastic", "Football": "Plastic",
    "Baseball": "Plastic", "Cardboard": "Cardboard", "Paper": "Paper", "Leather": "Plastic",
    "Electronics": "Electronics",
    # 4.1
    "Fabric": "Fabric", "Foam": "Foam", "Sand": "Sand", "Candy": "Candy",
}

# Kinds model_items does not make: plain colours (base colour, roughness), matched to each material's broken face.
_PLAIN = {
    "Terracotta": ((0.70, 0.38, 0.24), 0.9), "Marble": ((0.88, 0.87, 0.84), 0.45), "Stone": ((0.63, 0.58, 0.51), 0.95),
    "Concrete": ((0.58, 0.58, 0.56), 0.95), "Cardboard": ((0.64, 0.50, 0.34), 0.95), "Paper": ((0.95, 0.95, 0.93), 0.9),
    "Apple": ((0.95, 0.91, 0.72), 0.55), "Pear": ((0.96, 0.94, 0.80), 0.55), "Pomegranate": ((0.72, 0.07, 0.14), 0.35),
    "Banana": ((0.97, 0.93, 0.74), 0.6), "CarrotCake": ((0.80, 0.56, 0.30), 0.9),
    "ChocolateCake": ((0.30, 0.17, 0.10), 0.85),
    "Fabric": ((0.85, 0.83, 0.8), 0.95), "Foam": ((0.93, 0.88, 0.62), 0.95), "Sand": ((0.76, 0.66, 0.47), 1.0),
    "Candy": ((0.92, 0.55, 0.62), 0.25),
}


def kind_for(real, override=None):
    return override or FOR_REAL[real]


def material(M, kind):
    """The Interior_<kind> material (made once per file). M: a shapes.Materials."""
    try:
        return model_items.interior(M, kind)
    except KeyError:
        colour, rough = _PLAIN[kind]
        return M.make("Interior_" + kind, colour, roughness=rough)


def field(kind):
    """model.json's "interior" value: "CarrotCake" -> "carrot_cake"."""
    return re.sub(r"(?<!^)(?=[A-Z])", "_", kind).lower()
