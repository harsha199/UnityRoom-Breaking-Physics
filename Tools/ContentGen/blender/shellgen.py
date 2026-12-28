# shellgen.py - collision shells for scanned items: one convex hull, or 2-6 convex parts when one hull would be
# far too fat (a chair, a table, a desk lamp). Spec 6.1 step 5: each part <= 255 polygons.
#
# Method: k-means on the surface vertices for k = 1..6; each cluster's hull is a part. A bigger k is taken only
# when it cuts the total hull volume by at least a quarter (GAIN), so near-convex items (plates, cups, vases) keep
# one hull and the extra parts go where they change how the item collides.
import bmesh
import numpy as np

import breaklib as bl
import shapes as S

MAX_PARTS = 6
GAIN = 0.75
SAMPLE = 8000


def _hull_volume(pts):
    if len(pts) < 4:
        return 0.0
    bm = bmesh.new()
    vs = [bm.verts.new(tuple(p)) for p in pts]
    try:
        bmesh.ops.convex_hull(bm, input=vs, use_existing_faces=False)
        v = abs(bm.calc_volume(signed=False))
    except Exception:
        v = 0.0
    bm.free()
    return v


def _kmeans(P, k, rng, iters=30):
    """Labels for P in k clusters (k-means++ start, Lloyd iterations)."""
    centres = [P[rng.integers(len(P))]]
    for _ in range(1, k):
        d2 = np.min(((P[:, None, :] - np.array(centres)[None]) ** 2).sum(2), axis=1)
        centres.append(P[rng.choice(len(P), p=d2 / d2.sum())] if d2.sum() > 0 else P[rng.integers(len(P))])
    C = np.array(centres)
    labels = np.zeros(len(P), dtype=int)
    for _ in range(iters):
        labels = np.argmin(((P[:, None, :] - C[None]) ** 2).sum(2), axis=1)
        newC = np.array([P[labels == i].mean(0) if (labels == i).any() else C[i] for i in range(k)])
        if np.allclose(newC, C):
            break
        C = newC
    return labels


def plan(inside, surface, max_parts=MAX_PARTS, seed=0):
    """[point arrays], one per convex part, for the best k (see top of file). Clusters are found on points INSIDE
    the item (so a part's hull stands for the solid it covers); each surface point joins its nearest cluster, so
    the hulls still reach the true surface."""
    rng = np.random.default_rng(seed)
    Q = np.asarray(inside, dtype=np.float64)
    P = np.asarray(surface, dtype=np.float64)
    if len(Q) > SAMPLE:
        Q = Q[rng.choice(len(Q), SAMPLE, replace=False)]
    whole = np.vstack([Q, P])
    best = [whole]
    best_vol = _hull_volume(whole)
    for k in range(2, max_parts + 1):
        if len(Q) < 8 * k:
            break
        trial, trial_vol = None, None
        for restart in range(3):
            labels = _kmeans(Q, k, rng)
            C = np.array([Q[labels == i].mean(0) for i in range(k) if (labels == i).any()])
            if len(C) < 2:
                continue
            ql = np.argmin(((Q[:, None, :] - C[None]) ** 2).sum(2), axis=1)
            pl = np.argmin(((P[:, None, :] - C[None]) ** 2).sum(2), axis=1)
            groups = [np.vstack([Q[ql == i], P[pl == i]]) for i in range(len(C))]
            groups = [g for g in groups if len(g) >= 4]
            if len(groups) < 2:
                continue
            vol = sum(_hull_volume(g) for g in groups)
            if trial_vol is None or vol < trial_vol:
                trial, trial_vol = groups, vol
        if trial is not None and trial_vol < GAIN * best_vol:
            best, best_vol = trial, trial_vol
    return best


def decompose(ob, base_name, max_parts=MAX_PARTS, seed=0):
    """Shell objects for ob: '<base_name>' for one part, '<base_name>_<i>' for several. ob should be closed (its
    inside is sampled); an open mesh falls back to its surface."""
    rng = np.random.default_rng(seed)
    surface = bl.coords(ob)
    inside = bl.volume_samples(ob, 1500, rng) if bl.open_edges(ob) == 0 else np.zeros((0, 3))
    if len(inside) < 64:
        inside = bl.surface_samples(ob, 3000, rng)
    groups = plan(inside, surface, max_parts, seed)
    if len(groups) == 1:
        return [S.hull_shell(base_name, groups[0])]
    groups.sort(key=lambda g: (-g[:, 2].mean(), g[:, 0].mean()))
    return [S.hull_shell(f"{base_name}_{i}", g) for i, g in enumerate(groups)]
