"""Pictures from geometry: draws a mesh into its own texture, and turns heights painted in 3D into normal maps."""
import numpy as np
from scipy.ndimage import distance_transform_edt


def raster(uv, size):
    """uv [triangles, 3, 2] in 0..1, v up. Returns (triangle number or -1, barycentric weights) for every texel, row 0 on top."""
    ids = -np.ones((size, size), np.int32)
    bary = np.zeros((size, size, 3), np.float32)
    p = np.stack([uv[..., 0] * size - 0.5, (1 - uv[..., 1]) * size - 0.5], -1)
    lo = np.floor(p.min(1)).astype(int).clip(0, size - 1)
    hi = np.ceil(p.max(1)).astype(int).clip(0, size - 1)
    for k in range(len(p)):
        (x0, y0), (x1, y1), (x2, y2) = p[k]
        d = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(d) < 1e-9:
            continue
        ys, xs = np.mgrid[lo[k, 1]:hi[k, 1] + 1, lo[k, 0]:hi[k, 0] + 1]
        a = ((y1 - y2) * (xs - x2) + (x2 - x1) * (ys - y2)) / d
        b = ((y2 - y0) * (xs - x2) + (x0 - x2) * (ys - y2)) / d
        c = 1 - a - b
        m = (a >= -0.02) & (b >= -0.02) & (c >= -0.02)
        if m.any():
            y, x = ys[m], xs[m]
            free = ids[y, x] < 0
            better = free | (np.minimum(np.minimum(a[m], b[m]), c[m]) > bary[y, x].min(1))
            y, x = y[better], x[better]
            ids[y, x] = k
            bary[y, x] = np.stack([a[m], b[m], c[m]], 1)[better]
    return ids, bary


class Canvas:
    """A mesh drawn into its texture: interpolates anything given per corner or per vertex, and measures along the surface."""

    def __init__(self, v, t, uv, size):
        """uv per corner [triangles, 3, 2]."""
        self.size, self.v, self.t, self.uv = size, v, t, uv
        self.ids, self.bary = raster(uv, size)
        self.on = self.ids >= 0
        self.tri = self.ids[self.on]
        self.w = self.bary[self.on]
        self.p = self.at(v)
        n = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
        vn = np.zeros_like(v)
        for k in range(3):
            np.add.at(vn, t[:, k], n)
        self.vn = vn / np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-12)
        self.n = self.at(self.vn)
        self.n /= np.linalg.norm(self.n, axis=1, keepdims=True)
        e1, e2 = v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]
        d1, d2 = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
        det = d1[:, 0] * d2[:, 1] - d2[:, 0] * d1[:, 1]
        det = np.where(abs(det) < 1e-12, 1e-12, det)[:, None]
        self.pu = ((e1 * d2[:, 1:2] - e2 * d1[:, 1:2]) / det)[self.tri]        # metres per unit of u
        self.pv = ((e2 * d1[:, 0:1] - e1 * d2[:, 0:1]) / det)[self.tri]
        idx = distance_transform_edt(~self.on, return_distances=False, return_indices=True)
        self.near = (idx[0], idx[1])

    def at(self, per_vertex):
        x = per_vertex[self.t[self.tri]]
        return np.einsum("nk,nk...->n...", self.w, x)

    def corner(self, per_corner):
        return np.einsum("nk,nk...->n...", self.w, per_corner[self.tri])

    def image(self, values, fill=True):
        """Texel values back to a picture; the empty parts take their nearest neighbour, so edges don't bleed."""
        out = np.zeros((self.size, self.size) + values.shape[1:], np.float32)
        out[self.on] = values
        return out[self.near] if fill else out

    def slope(self, values):
        """How fast a number changes along the surface, per metre."""
        return np.linalg.norm(self.gradient(values), axis=1)

    def bumped(self, height):
        """The surface normal with a height in metres on top."""
        g = self.gradient(height)
        size = np.linalg.norm(g, axis=1, keepdims=True)
        g = g * np.minimum(1, 1.6 / np.maximum(size, 1e-6))
        n = self.n - g
        return n / np.linalg.norm(n, axis=1, keepdims=True)

    def gradient(self, values):
        im = self.image(values)
        gy, gx = np.gradient(im)
        hu, hv = gx[self.on] * self.size, -gy[self.on] * self.size
        r1, r2 = np.cross(self.pv, self.n), np.cross(self.n, self.pu)
        det = np.einsum("ij,ij->i", self.pu, r1)
        det = np.where(abs(det) < 1e-12, 1e-12, det)[:, None]
        return (hu[:, None] * r1 + hv[:, None] * r2) / det

    def tangent_normals(self, n, low):
        """World normals [texels, 3] as a tangent-space picture for the game mesh. low: dict(v, t, uv, normal, tangent, sign per corner)."""
        ids, bary = raster(low["uv"], self.size)
        full = self.image(n)
        on = ids >= 0
        k, w = ids[on], bary[on]
        w = np.clip(w, 0, 1)
        nn = np.einsum("nk,nkj->nj", w, low["normal"][k])
        tt = np.einsum("nk,nkj->nj", w, low["tangent"][k])
        s = low["sign"][k][:, :1]
        bb = np.cross(nn, tt) * s
        x = full[on]
        m = np.stack([tt, bb, nn], 1)
        ts = np.linalg.solve(np.transpose(m, (0, 2, 1)) + np.eye(3) * 1e-6, x[..., None])[..., 0]
        ts /= np.maximum(np.linalg.norm(ts, axis=1, keepdims=True), 1e-9)
        ts[:, 2] = np.maximum(ts[:, 2], 0.05)
        out = np.zeros((self.size, self.size, 3), np.float32)
        out[..., 2] = 1
        out[on] = ts
        i = distance_transform_edt(~on, return_distances=False, return_indices=True)
        return out[i[0], i[1]]


# ---- noise in 3D ----

def _hash(i, seed):
    i = i.astype(np.int64)
    h = (i[..., 0] * 73856093) ^ (i[..., 1] * 19349663) ^ (i[..., 2] * 83492791) ^ (seed * 2654435761)
    h = (h ^ (h >> 13)) * 1274126177 & 0x7FFFFFFF
    h = (h ^ (h >> 16)) * 668265263 & 0x7FFFFFFF
    return (h ^ (h >> 15)) & 0xFFFFFF


def noise(p, cell, seed=0):
    """Smooth noise, about -1..1, features 'cell' metres across."""
    q = p / cell
    i = np.floor(q)
    f = (q - i).astype(np.float32)
    f = f * f * f * (f * (f * 6 - 15) + 10)
    out = 0
    for c in range(8):
        o = np.array([c & 1, c >> 1 & 1, c >> 2 & 1])
        w = np.prod(np.where(o, f, 1 - f), -1)
        out = out + w * (_hash(i + o, seed) / 0x7FFFFF - 1)
    return out


def fractal(p, cell, octaves=4, seed=0, gain=0.5):
    out, a, s = 0, 1.0, 0
    for k in range(octaves):
        out = out + a * noise(p, cell / 2 ** k, seed + k * 17)
        s += a
        a *= gain
    return out / s * 1.6


def cells(p, cell, seed=0):
    """Distances to the nearest and second nearest of scattered points, in cells, and a random number per cell."""
    q = p / cell
    i = np.floor(q)
    f = q - i
    d1 = np.full(len(p), 9.0)
    d2 = np.full(len(p), 9.0)
    who = np.zeros(len(p))
    for x in (-1, 0, 1):
        for y in (-1, 0, 1):
            for z in (-1, 0, 1):
                o = np.array([x, y, z])
                j = i + o
                r = np.stack([_hash(j, seed + s) for s in (1, 2, 3)], -1) / 0xFFFFFF
                d = np.linalg.norm(o + r - f, axis=1)
                nearer = d < d1
                d2 = np.where(nearer, d1, np.minimum(d2, d))
                who = np.where(nearer, r[:, 0], who)
                d1 = np.where(nearer, d, d1)
    return d1, d2, who


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def bell(x, width):
    return np.exp(-(x / width) ** 2)


def save(path, rgb, alpha=None):
    from PIL import Image
    a = np.clip(rgb, 0, 1)
    if a.ndim == 2:
        a = np.repeat(a[..., None], 3, -1)
    if alpha is not None:
        a = np.concatenate([a, np.clip(alpha, 0, 1)[..., None]], -1)
    Image.fromarray((a * 255 + 0.5).astype(np.uint8)).save(path, optimize=True)


def srgb(x):
    x = np.clip(x, 0, None)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * x ** (1 / 2.4) - 0.055)
