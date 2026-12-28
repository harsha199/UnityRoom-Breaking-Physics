"""Where hair grows. One definition, used by the skin painting (dark roots) and the hair cards."""
import numpy as np

CENTRE = np.array([0.0, -0.022, 1.655])
# (degrees around the head from the face, degrees above the centre) along the edge of the hair
EDGE = [(0, 30.5), (12, 31.5), (24, 33), (36, 30), (47, 21), (56, 8), (64, -6), (69, -15), (74, -12), (80, 4), (88, 14), (98, 17), (110, 12), (120, 4), (127, -14), (134, -30), (144, -40), (158, -45), (180, -46)]


def angles(p):
    d = np.asarray(p, float) - CENTRE
    r = np.linalg.norm(d, axis=-1)
    az = np.degrees(np.arctan2(np.abs(d[..., 0]), -d[..., 1]))
    el = np.degrees(np.arcsin(np.clip(d[..., 2] / np.maximum(r, 1e-9), -1, 1)))
    return az, el, r


def inside(p):
    """Degrees above the hairline: positive where hair grows, 0 at its edge."""
    az, el, _ = angles(p)
    e = np.array(EDGE, float)
    return el - np.interp(az, e[:, 0], e[:, 1])
