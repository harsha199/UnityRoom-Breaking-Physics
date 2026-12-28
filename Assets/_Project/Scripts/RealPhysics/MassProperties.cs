using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Mass, volume, centre of mass and principal inertia of a solid, computed from its closed mesh (spec §6.13:
    /// "a bottle is a glass shell; a hammer's weight sits in its head"). The editor computes these when it builds a
    /// prefab and stores them; only cut halves are computed at runtime. Nothing here allocates.
    /// </summary>
    [System.Serializable]
    public struct MassProperties
    {
        /// <summary>kg.</summary>
        public float mass;

        /// <summary>m³.</summary>
        public float volume;

        /// <summary>Local space, metres.</summary>
        public Vector3 centerOfMass;

        /// <summary>Principal moments of inertia, kg·m², about the axes given by <see cref="inertiaTensorRotation"/>.</summary>
        public Vector3 inertiaTensor;

        /// <summary>Rotates the principal axes into local space (as <c>Rigidbody.inertiaTensorRotation</c>).</summary>
        public Quaternion inertiaTensorRotation;

        /// <summary>The smallest principal moment given to a Rigidbody: PhysX rejects zero.</summary>
        const float MinInertia = 1e-10f;

        /// <summary>
        /// Mass properties of the solid bounded by a closed, outward-wound triangle mesh at a uniform density.
        /// Uses Eberly's polyhedral mass properties (signed tetrahedra from a reference point). An inside-out mesh is
        /// read the right way round; a mesh with no volume returns zero mass.
        /// </summary>
        public static MassProperties FromMesh(Vector3[] vertices, int[] triangles, float density)
        {
            if (vertices == null || triangles == null || triangles.Length < 3 || vertices.Length == 0) return Empty();
            var sum = new Integrals(vertices[triangles[0]]);
            for (int t = 0; t + 2 < triangles.Length; t += 3) sum.Add(vertices[triangles[t]], vertices[triangles[t + 1]], vertices[triangles[t + 2]]);
            return sum.Finish(density);
        }

        /// <summary>
        /// As <see cref="FromMesh(Vector3[], int[], float)"/>, for a mesh held as lists with its triangles in several
        /// submeshes (a blade cut's halves, spec §6.3: their caps are a submesh of their own).
        /// </summary>
        public static MassProperties FromMesh(List<Vector3> vertices, List<List<int>> submeshes, float density)
        {
            if (vertices == null || submeshes == null || vertices.Count == 0) return Empty();
            Integrals sum = default;
            bool started = false;
            for (int s = 0; s < submeshes.Count; s++)
            {
                List<int> t = submeshes[s];
                if (t == null) continue;
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    if (!started) { sum = new Integrals(vertices[t[i]]); started = true; }
                    sum.Add(vertices[t[i]], vertices[t[i + 1]], vertices[t[i + 2]]);
                }
            }
            return started ? sum.Finish(density) : Empty();
        }

        /// <summary>
        /// Eberly's polyhedral mass integrals, summed over signed tetrahedra from a reference point <c>o</c> (the first
        /// vertex: this keeps precision for pieces far from their object's origin).
        /// </summary>
        internal struct Integrals
        {
            readonly Vector3 o;
            double i0, i1, i2, i3, i4, i5, i6, i7, i8, i9;

            public Integrals(Vector3 origin)
            {
                o = origin;
                i0 = i1 = i2 = i3 = i4 = i5 = i6 = i7 = i8 = i9 = 0.0;
            }

            public void Add(Vector3 p0, Vector3 p1, Vector3 p2)
            {
                double x0 = p0.x - o.x, y0 = p0.y - o.y, z0 = p0.z - o.z;
                double x1 = p1.x - o.x, y1 = p1.y - o.y, z1 = p1.z - o.z;
                double x2 = p2.x - o.x, y2 = p2.y - o.y, z2 = p2.z - o.z;
                double a1 = x1 - x0, b1 = y1 - y0, c1 = z1 - z0, a2 = x2 - x0, b2 = y2 - y0, c2 = z2 - z0;
                double d0 = b1 * c2 - b2 * c1, d1 = a2 * c1 - a1 * c2, d2 = a1 * b2 - a2 * b1;
                Sub(x0, x1, x2, out double f1x, out double f2x, out double f3x, out double g0x, out double g1x, out double g2x);
                Sub(y0, y1, y2, out double f1y, out double f2y, out double f3y, out double g0y, out double g1y, out double g2y);
                Sub(z0, z1, z2, out double f1z, out double f2z, out double f3z, out double g0z, out double g1z, out double g2z);
                i0 += d0 * f1x;
                i1 += d0 * f2x; i2 += d1 * f2y; i3 += d2 * f2z;
                i4 += d0 * f3x; i5 += d1 * f3y; i6 += d2 * f3z;
                i7 += d0 * (y0 * g0x + y1 * g1x + y2 * g2x);
                i8 += d1 * (z0 * g0y + z1 * g1y + z2 * g2y);
                i9 += d2 * (x0 * g0z + x1 * g1z + x2 * g2z);
            }

            /// <summary>Adds another part's sums (both measured from the same origin): a mesh kept in bands is re-measured band by band.</summary>
            public void Add(in Integrals other)
            {
                i0 += other.i0; i1 += other.i1; i2 += other.i2; i3 += other.i3; i4 += other.i4;
                i5 += other.i5; i6 += other.i6; i7 += other.i7; i8 += other.i8; i9 += other.i9;
            }

            /// <summary>The signed volume so far, m³ (positive for an outward-wound closed mesh).</summary>
            public double SignedVolume => i0 / 6.0;

            public MassProperties Finish(float density)
            {
                double v0 = i0 / 6.0;
                double v1 = i1 / 24.0, v2 = i2 / 24.0, v3 = i3 / 24.0;
                double v4 = i4 / 60.0, v5 = i5 / 60.0, v6 = i6 / 60.0;
                double v7 = i7 / 120.0, v8 = i8 / 120.0, v9 = i9 / 120.0;
                if (v0 < 0.0) // wound inside out: every integral flips sign
                {
                    v0 = -v0; v1 = -v1; v2 = -v2; v3 = -v3; v4 = -v4; v5 = -v5; v6 = -v6; v7 = -v7; v8 = -v8; v9 = -v9;
                }
                if (v0 <= 1e-15) return Empty();

                double vol = v0;
                double cx = v1 / vol, cy = v2 / vol, cz = v3 / vol;
                // The tensor about the centre of mass, at unit density. Products of inertia carry the minus sign.
                double xx = v5 + v6 - vol * (cy * cy + cz * cz);
                double yy = v4 + v6 - vol * (cz * cz + cx * cx);
                double zz = v4 + v5 - vol * (cx * cx + cy * cy);
                double xy = -(v7 - vol * cx * cy);
                double yz = -(v8 - vol * cy * cz);
                double xz = -(v9 - vol * cz * cx);
                var centre = new Vector3((float)(cx + o.x), (float)(cy + o.y), (float)(cz + o.z));
                return FromTensor(vol * density, vol, centre, xx * density, yy * density, zz * density, xy * density, yz * density, xz * density);
            }
        }

        /// <summary>A solid box of <paramref name="size"/> (metres) centred on the origin, at a uniform density.</summary>
        public static MassProperties FromBox(Vector3 size, float density)
        {
            float v = Mathf.Abs(size.x * size.y * size.z), m = v * density;
            if (m <= 0f) return Empty();
            float xx = size.x * size.x, yy = size.y * size.y, zz = size.z * size.z;
            return new MassProperties
            {
                mass = m,
                volume = v,
                centerOfMass = Vector3.zero,
                inertiaTensor = new Vector3(m / 12f * (yy + zz), m / 12f * (xx + zz), m / 12f * (xx + yy)),
                inertiaTensorRotation = Quaternion.identity,
            };
        }

        /// <summary>The mass properties of several parts as one rigid body (parallel-axis theorem on the full tensors).</summary>
        public static MassProperties Combine(IReadOnlyList<MassProperties> parts)
        {
            if (parts == null || parts.Count == 0) return Empty();
            double mass = 0, volume = 0, cx = 0, cy = 0, cz = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                MassProperties p = parts[i];
                if (p.mass <= 0f) continue;
                mass += p.mass;
                volume += p.volume;
                cx += p.mass * (double)p.centerOfMass.x;
                cy += p.mass * (double)p.centerOfMass.y;
                cz += p.mass * (double)p.centerOfMass.z;
            }
            if (mass <= 0) return Empty();
            cx /= mass; cy /= mass; cz /= mass;

            double xx = 0, yy = 0, zz = 0, xy = 0, yz = 0, xz = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                MassProperties p = parts[i];
                if (p.mass <= 0f) continue;
                // R diag(I) Rᵀ: each principal axis contributes I_k · a_k a_kᵀ.
                Quaternion q = Valid(p.inertiaTensorRotation);
                AddOuter(q * Vector3.right, p.inertiaTensor.x, ref xx, ref yy, ref zz, ref xy, ref yz, ref xz);
                AddOuter(q * Vector3.up, p.inertiaTensor.y, ref xx, ref yy, ref zz, ref xy, ref yz, ref xz);
                AddOuter(q * Vector3.forward, p.inertiaTensor.z, ref xx, ref yy, ref zz, ref xy, ref yz, ref xz);
                // Parallel axis: m (|d|² E − d dᵀ).
                double dx = p.centerOfMass.x - cx, dy = p.centerOfMass.y - cy, dz = p.centerOfMass.z - cz;
                double m = p.mass;
                xx += m * (dy * dy + dz * dz);
                yy += m * (dx * dx + dz * dz);
                zz += m * (dx * dx + dy * dy);
                xy -= m * dx * dy;
                yz -= m * dy * dz;
                xz -= m * dx * dz;
            }
            return FromTensor(mass, volume, new Vector3((float)cx, (float)cy, (float)cz), xx, yy, zz, xy, yz, xz);
        }

        /// <summary>The same shape and balance at a different total mass: the moments scale with it.</summary>
        public MassProperties WithMass(float kg)
        {
            if (mass <= 0f) return this;
            MassProperties scaled = this;
            float k = kg / mass;
            scaled.mass = kg;
            scaled.inertiaTensor = inertiaTensor * k;
            return scaled;
        }

        /// <summary>Moment of inertia about the line through <paramref name="pivot"/> along <paramref name="axis"/> (local space).</summary>
        public float MomentAbout(Vector3 pivot, Vector3 axis)
        {
            Vector3 n = axis.normalized;
            Vector3 local = Quaternion.Inverse(Valid(inertiaTensorRotation)) * n;
            float about = inertiaTensor.x * local.x * local.x + inertiaTensor.y * local.y * local.y + inertiaTensor.z * local.z * local.z;
            Vector3 d = centerOfMass - pivot;
            float along = Vector3.Dot(d, n);
            float perpendicularSq = Mathf.Max(0f, d.sqrMagnitude - along * along);
            return about + mass * perpendicularSq;
        }

        /// <summary>Gives the body this mass, centre of mass and inertia (which turns off Unity's automatic values).</summary>
        public const float MinBodyMass = 0.002f; // kg

        public void ApplyTo(Rigidbody body)
        {
            if (body == null || mass <= 0f) return;
            body.mass = Mathf.Max(mass, MinBodyMass);
            body.centerOfMass = centerOfMass;
            body.inertiaTensor = new Vector3(Mathf.Max(inertiaTensor.x, MinInertia), Mathf.Max(inertiaTensor.y, MinInertia), Mathf.Max(inertiaTensor.z, MinInertia));
            body.inertiaTensorRotation = Valid(inertiaTensorRotation);
        }

        // ---- internals ----

        static MassProperties Empty() => new MassProperties { inertiaTensorRotation = Quaternion.identity };

        /// <summary>A zero quaternion (a default struct) becomes identity; anything else is normalised.</summary>
        static Quaternion Valid(Quaternion q)
        {
            float n = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (n < 1e-6f) return Quaternion.identity;
            return new Quaternion(q.x / n, q.y / n, q.z / n, q.w / n);
        }

        static void AddOuter(Vector3 a, float moment, ref double xx, ref double yy, ref double zz, ref double xy, ref double yz, ref double xz)
        {
            xx += moment * (double)a.x * a.x;
            yy += moment * (double)a.y * a.y;
            zz += moment * (double)a.z * a.z;
            xy += moment * (double)a.x * a.y;
            yz += moment * (double)a.y * a.z;
            xz += moment * (double)a.x * a.z;
        }

        static void Sub(double w0, double w1, double w2, out double f1, out double f2, out double f3, out double g0, out double g1, out double g2)
        {
            double temp0 = w0 + w1;
            f1 = temp0 + w2;
            double temp1 = w0 * w0;
            double temp2 = temp1 + w1 * temp0;
            f2 = temp2 + w2 * f1;
            f3 = w0 * temp1 + w1 * temp2 + w2 * f2;
            g0 = f2 + w0 * (f1 + w0);
            g1 = f2 + w1 * (f1 + w1);
            g2 = f2 + w2 * (f1 + w2);
        }

        /// <summary>Diagonalises the symmetric tensor with cyclic Jacobi rotations and packs the result.</summary>
        static MassProperties FromTensor(double mass, double volume, Vector3 centre, double xx, double yy, double zz, double xy, double yz, double xz)
        {
            System.Span<double> a = stackalloc double[9];
            System.Span<double> v = stackalloc double[9];
            a[0] = xx; a[1] = xy; a[2] = xz;
            a[3] = xy; a[4] = yy; a[5] = yz;
            a[6] = xz; a[7] = yz; a[8] = zz;
            v.Clear();
            v[0] = 1; v[4] = 1; v[8] = 1;

            // Converged when the off-diagonal is below 1e-9 of the trace, so tiny shards converge as well as busts.
            double scale = System.Math.Abs(xx) + System.Math.Abs(yy) + System.Math.Abs(zz);
            for (int sweep = 0; sweep < 32 && scale > 0; sweep++)
            {
                double off = System.Math.Abs(a[1]) + System.Math.Abs(a[2]) + System.Math.Abs(a[5]);
                if (off < 1e-9 * scale) break;
                Rotate(a, v, 0, 1);
                Rotate(a, v, 0, 2);
                Rotate(a, v, 1, 2);
            }

            return new MassProperties
            {
                mass = (float)mass,
                volume = (float)volume,
                centerOfMass = centre,
                inertiaTensor = new Vector3((float)a[0], (float)a[4], (float)a[8]),
                inertiaTensorRotation = FromColumns(v),
            };
        }

        /// <summary>One Jacobi rotation that zeroes a[p,q]; the eigenvector matrix v accumulates it (det stays +1).</summary>
        static void Rotate(System.Span<double> a, System.Span<double> v, int p, int q)
        {
            double apq = a[p * 3 + q];
            if (apq == 0.0) return;
            double app = a[p * 3 + p], aqq = a[q * 3 + q];
            double theta = (aqq - app) / (2.0 * apq);
            double t = (theta >= 0.0 ? 1.0 : -1.0) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1.0));
            double c = 1.0 / System.Math.Sqrt(t * t + 1.0), s = t * c;
            for (int k = 0; k < 3; k++)
            {
                if (k == p || k == q) continue;
                double akp = a[k * 3 + p], akq = a[k * 3 + q];
                a[k * 3 + p] = a[p * 3 + k] = c * akp - s * akq;
                a[k * 3 + q] = a[q * 3 + k] = s * akp + c * akq;
            }
            a[p * 3 + p] = app - t * apq;
            a[q * 3 + q] = aqq + t * apq;
            a[p * 3 + q] = a[q * 3 + p] = 0.0;
            for (int k = 0; k < 3; k++)
            {
                double vkp = v[k * 3 + p], vkq = v[k * 3 + q];
                v[k * 3 + p] = c * vkp - s * vkq;
                v[k * 3 + q] = s * vkp + c * vkq;
            }
        }

        /// <summary>The rotation whose matrix has these columns (row-major m[r*3+c]); the matrix must be a proper rotation.</summary>
        static Quaternion FromColumns(System.Span<double> m)
        {
            double m00 = m[0], m01 = m[1], m02 = m[2], m10 = m[3], m11 = m[4], m12 = m[5], m20 = m[6], m21 = m[7], m22 = m[8];
            double trace = m00 + m11 + m22, x, y, z, w;
            if (trace > 0.0)
            {
                double s = System.Math.Sqrt(trace + 1.0) * 2.0;
                w = 0.25 * s; x = (m21 - m12) / s; y = (m02 - m20) / s; z = (m10 - m01) / s;
            }
            else if (m00 > m11 && m00 > m22)
            {
                double s = System.Math.Sqrt(1.0 + m00 - m11 - m22) * 2.0;
                w = (m21 - m12) / s; x = 0.25 * s; y = (m01 + m10) / s; z = (m02 + m20) / s;
            }
            else if (m11 > m22)
            {
                double s = System.Math.Sqrt(1.0 + m11 - m00 - m22) * 2.0;
                w = (m02 - m20) / s; x = (m01 + m10) / s; y = 0.25 * s; z = (m12 + m21) / s;
            }
            else
            {
                double s = System.Math.Sqrt(1.0 + m22 - m00 - m11) * 2.0;
                w = (m10 - m01) / s; x = (m02 + m20) / s; y = (m12 + m21) / s; z = 0.25 * s;
            }
            double n = System.Math.Sqrt(x * x + y * y + z * z + w * w);
            return new Quaternion((float)(x / n), (float)(y / n), (float)(z / n), (float)(w / n));
        }
    }
}
