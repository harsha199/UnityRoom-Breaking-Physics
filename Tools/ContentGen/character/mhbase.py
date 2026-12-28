"""Reads the MakeHuman base mesh and its shape targets (CC0, see credits.json) with plain numpy: no Blender, no MakeHuman code.
Lengths come out in metres in Blender's axes (Z up, facing -Y, the character's left on +X)."""
import gzip
import json
import os

import numpy as np


class Base:
    def __init__(self, folder):
        self.dir = folder
        verts, uvs, faces, fuvs, groups = [], [], [], [], []
        group = ""
        with open(os.path.join(folder, "3dobjs", "base.obj")) as f:
            for line in f:
                p = line.split()
                if not p:
                    continue
                if p[0] == "v":
                    verts.append([float(x) for x in p[1:4]])
                elif p[0] == "vt":
                    uvs.append([float(x) for x in p[1:3]])
                elif p[0] == "g":
                    group = p[1] if len(p) > 1 else ""
                elif p[0] == "f":
                    a = [q.split("/") for q in p[1:]]
                    faces.append([int(q[0]) - 1 for q in a])
                    fuvs.append([int(q[1]) - 1 if len(q) > 1 and q[1] else 0 for q in a])
                    groups.append(group)
        self.raw = np.array(verts)
        self.uv = np.array(uvs)
        self.faces, self.fuv, self.fgroup = faces, fuvs, groups
        with open(os.path.join(folder, "mesh_metadata", "basemesh_vertex_groups.json")) as f:
            self.vgroups = {k: np.concatenate([np.arange(a, b + 1) for a, b in v]) for k, v in json.load(f).items()}

    def target(self, name):
        """The offsets of one shape target, by its path under targets/ without the ending."""
        out = np.zeros_like(self.raw)
        with gzip.open(os.path.join(self.dir, "targets", name + ".target.gz"), "rt") as f:
            for line in f:
                p = line.split()
                if len(p) == 4 and p[0][0] != "#":
                    out[int(p[0])] = [float(p[1]), float(p[2]), float(p[3])]
        return out

    def shape(self, weights):
        """The mesh with a {target: weight} recipe applied, still in MakeHuman's axes and decimetres."""
        v = self.raw.copy()
        for name, w in weights.items():
            if w:
                v += w * self.target(name)
        return v

    def joint(self, v, name):
        return v[self.vgroups["joint-" + name]].mean(axis=0)

    @staticmethod
    def to_blender(v):
        v = np.asarray(v, float) * 0.1
        return np.stack([v[..., 0], -v[..., 2], v[..., 1]], axis=-1)

    def weights(self, rig="default"):
        with open(os.path.join(self.dir, "rigs", "standard", f"weights.{rig}.json")) as f:
            return json.load(f)["weights"]

    def rig(self, rig="default"):
        with open(os.path.join(self.dir, "rigs", "standard", f"rig.{rig}.json")) as f:
            d = json.load(f)
        return d.get("bones", d)
