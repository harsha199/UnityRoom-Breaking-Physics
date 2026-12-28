# quality_gate.py - the 4.3 prop quality bar (plan Task 5.1), checked on the real FBX files the kit ships.
#
#   blender -b --factory-startup --python quality_gate.py -- <kit>/Assets/Models [--only id,id] [--json out.json]
#
# AI02 every opaque prop material carries a colour texture and a normal map (glass and other see-through ones exempt)
# AI03 a modelled hand-sized prop (longest side 8-35 cm) has >= 2,000 triangles; every prop's colour texture gives
#      >= 1024 px per metre on its surface if hand-sized, >= 450 if larger, none under 8 cm (scans and modelled alike)
# AI04 no item over 30,000 triangles
# Prints one line per failure and "GATE <n> items, <k> failures"; exits 1 on any failure.
import bpy, json, math, os, sys

argv = sys.argv[sys.argv.index("--") + 1:]
ROOT = argv[0]
ONLY = set(argv[argv.index("--only") + 1].split(",")) if "--only" in argv else None
OUT = argv[argv.index("--json") + 1] if "--json" in argv else None
KINDS = {"breakable", "throwable", "weapon"}
# flat or thin by nature: more triangles would not change what you see (model_items.NO_REFINE, flutters)
# a scan's own material as Poly Haven publishes it: a glowing bulb, a CRT carrying its colour in the material
AS_PUBLISHED = {"Chandelier_02_bulb", "Television_01"}
TRI_EXEMPT = {"chef_knife", "phone_base", "paper_sheet",
              "watermelon", "pumpkin", "aquarium_plant",   # blade-cuttable: a cut may slice at most 2,000 (qa_model.CUT_TRIS)
              "aquarium_castle"}                           # seen only through the tank glass


def material_maps(m):
    """(colour image, normal image, see-through) for a Principled material as the FBX importer rebuilt it."""
    if not m or not m.use_nodes: return None, None, False
    p = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if p is None: return None, None, False
    def img(sock):
        for l in sock.links:
            n = l.from_node
            if n.type == "TEX_IMAGE": return n.image
            if n.type == "NORMAL_MAP":
                for l2 in n.inputs["Color"].links:
                    if l2.from_node.type == "TEX_IMAGE": return l2.from_node.image
        return None
    see_through = p.inputs["Alpha"].default_value < 0.99 or bool(p.inputs["Alpha"].links) or p.inputs["Transmission Weight"].default_value > 0.5
    return img(p.inputs["Base Color"]), img(p.inputs["Normal"]), see_through


def density(obs):
    """Colour-texture pixels per metre over the surface: sqrt(uv area * w * h / surface area), area-weighted."""
    num = den = 0.0
    for o in obs:
        me = o.data
        if not me.uv_layers: continue
        uv = me.uv_layers.active.data
        me.calc_loop_triangles()
        for t in me.loop_triangles:
            mat = me.materials[t.material_index] if t.material_index < len(me.materials) else None
            col, _, see = material_maps(mat)
            if see or col is None or col.size[0] == 0: continue
            a = (o.matrix_world @ me.vertices[t.vertices[1]].co - o.matrix_world @ me.vertices[t.vertices[0]].co).cross(
                 o.matrix_world @ me.vertices[t.vertices[2]].co - o.matrix_world @ me.vertices[t.vertices[0]].co).length / 2
            u0, u1, u2 = (uv[i].uv for i in t.loops)
            ua = abs((u1.x - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (u1.y - u0.y)) / 2
            if a <= 1e-9: continue
            num += a * math.sqrt(ua * col.size[0] * col.size[1] / a); den += a
    return num / den if den else None


def main():
    rows, fails = [], []
    for group in ("Modelled", "PolyHaven"):
        base = os.path.join(ROOT, group)
        if not os.path.isdir(base): continue
        for item in sorted(os.listdir(base)):
            mj = os.path.join(base, item, item + ".model.json")
            fbx = os.path.join(base, item, item + ".fbx")
            if (ONLY and item not in ONLY) or not os.path.exists(mj) or not os.path.exists(fbx): continue
            meta = json.load(open(mj))
            if meta.get("kind") not in KINDS: continue
            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=fbx)
            shells = set(meta.get("shell") or [])
            parts = {p["name"] for p in (meta.get("massParts") or [])}
            obs = [o for o in bpy.data.objects if o.type == "MESH" and o.name.split(".")[0] not in shells | parts]
            tris = 0; lo = [1e9] * 3; hi = [-1e9] * 3
            for o in obs:
                o.data.calc_loop_triangles(); tris += len(o.data.loop_triangles)
                for v in o.data.vertices:
                    w = o.matrix_world @ v.co
                    for k in range(3): lo[k] = min(lo[k], w[k]); hi[k] = max(hi[k], w[k])
            longest = max(hi[k] - lo[k] for k in range(3))
            def fail(code, msg): fails.append(f"{code} {item}: {msg}")
            for o in obs:
                for m in o.data.materials:
                    col, nor, see = material_maps(m)
                    if see or (m and m.name in AS_PUBLISHED): continue
                    if col is None: fail("AI02", f"{m.name if m else 'no material'} has no colour texture")
                    if nor is None: fail("AI02", f"{m.name if m else 'no material'} has no normal map")
            if group == "Modelled" and 0.08 <= longest <= 0.35 and tris < 2000 and item not in TRI_EXEMPT:
                fail("AI03", f"{tris} triangles for a hand-sized prop ({longest:.2f} m)")
            px = density(obs)
            bar = 1024 if 0.08 <= longest <= 0.35 else (450 if longest > 0.35 else 0)  # a 2K map spans a 2 m bed at ~460
            if px is not None and px < bar:
                fail("AI03", f"{px:.0f} px/m colour texture (bar {bar})")
            if tris > 30000: fail("AI04", f"{tris} triangles")
            rows.append({"id": item, "tris": tris, "longest": round(longest, 3), "pxPerM": round(px) if px else None})
    for f in fails: print("FAIL", f)
    print(f"GATE {len(rows)} items, {len(fails)} failures")
    if OUT: json.dump({"items": rows, "failures": fails}, open(OUT, "w"), indent=1)
    sys.exit(1 if fails else 0)


main()
