using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>What a broken material leaves on the visor: one main thing and sometimes a second.</summary>
    public struct VisorRule
    {
        /// <summary>False for a material whose pieces leave nothing on a visor (steel, plastic).</summary>
        public bool any;
        public VisorItemKind kind;
        public bool hasSecond;
        public VisorItemKind second;
    }

    /// <summary>
    /// The maths of the safety visor (spec §6.14), with no scene in it: where a flying piece crosses the camera, where that
    /// lands on the screen, which pieces a heavy break may send at the camera, and what each material leaves behind.
    /// </summary>
    public static class VisorHits
    {
        /// <summary>A piece whose path crosses the camera inside this many seconds hits the visor.</summary>
        public const float Window = 0.2f;

        /// <summary>Breaks further away than this never reach the visor (m).</summary>
        public const float Range = 3f;

        /// <summary>A heavy break this close sends a few pieces at the camera on purpose (m).</summary>
        public const float HeavyRange = 2f;

        public const int MaxSent = 3;

        /// <summary>The middle of the view is kept clear: a disc of this fraction of the screen height.</summary>
        public const float CentreRadiusFraction = 0.12f;

        /// <summary>Pieces are aimed this far out from the centre of the view, as a fraction of its height.</summary>
        public const float EdgeAimFraction = 0.2f;

        /// <summary>A candy closing on the camera slower than this (m/s) just falls short: a lob leaves nothing.</summary>
        public const float MinCandySpeed = 2f;

        /// <summary>The visor covers the face: a candy crossing the camera within this many metres of the view axis hits it.</summary>
        public const float FaceRadius = 0.12f;

        /// <summary>A drifting tuft of cotton or a feather this close to the camera (m) lands on the visor.</summary>
        public const float StuffingReach = 0.15f;

        /// <summary>How long a tuft clings before it starts to slide off (s), and how long the slide takes.</summary>
        public const float StuffingClingMin = 1.5f, StuffingClingMax = 3f, StuffingDrift = 1f;

        public static bool InRange(float distance) => distance <= Range;

        /// <summary>
        /// Does the path p0 + v t, for t in [0, window], cross the plane 'nearPlane' metres in front of the camera, heading at
        /// it, within 'radius' metres of the view axis? If so: when (t), and where (hitPoint).
        /// </summary>
        public static bool PathCrossesCamera(Vector3 p0, Vector3 v, Vector3 camPos, Vector3 camForward, float nearPlane, float window, float radius,
            out float t, out Vector3 hitPoint)
        {
            t = 0f;
            hitPoint = p0;
            Vector3 forward = camForward.normalized;
            float depth = Vector3.Dot(p0 - camPos, forward);   // how far in front of the camera it is now
            float closing = -Vector3.Dot(v, forward);           // how fast that distance shrinks
            if (closing <= 1e-4f || depth < nearPlane) return false;
            t = (depth - nearPlane) / closing;
            if (t > window) return false;
            hitPoint = p0 + v * t;
            Vector3 off = hitPoint - camPos;
            Vector3 lateral = off - forward * Vector3.Dot(off, forward);
            return lateral.magnitude <= radius;
        }

        /// <summary>Where a point in the world lands on the screen, in pixels from the bottom left.</summary>
        public static Vector2 ScreenPoint(Camera cam, Vector3 hitPoint)
        {
            Vector3 local = cam.transform.InverseTransformPoint(hitPoint);
            float depth = Mathf.Max(local.z, 1e-4f);
            float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = (float)Screen.width / Screen.height;
            return new Vector2((local.x / (depth * halfH * aspect) * 0.5f + 0.5f) * Screen.width, (local.y / (depth * halfH) * 0.5f + 0.5f) * Screen.height);
        }

        /// <summary>The point on the camera's near plane that a screen position looks through.</summary>
        public static Vector3 NearPlanePoint(Camera cam, Vector2 screen)
        {
            float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = (float)Screen.width / Screen.height;
            float x = (screen.x / Screen.width * 2f - 1f) * halfH * aspect, y = (screen.y / Screen.height * 2f - 1f) * halfH;
            return cam.transform.position + cam.transform.rotation * new Vector3(x, y, 1f) * cam.nearClipPlane;
        }

        /// <summary>
        /// Up to 'max' pieces whose flight is already within 'spreadHalfAngle' degrees of the way to the camera: the ones that
        /// can be turned toward it without leaving the break's natural spread. Nearest to the camera's direction first.
        /// </summary>
        public static int PickTowardCamera(IReadOnlyList<Vector3> pieceVelocities, Vector3 breakPoint, Vector3 camPos, float spreadHalfAngle, int max, List<int> picked)
        {
            picked.Clear();
            Vector3 toCam = (camPos - breakPoint).normalized;
            var angles = new List<float>(max);
            for (int i = 0; i < pieceVelocities.Count; i++)
            {
                Vector3 v = pieceVelocities[i];
                if (v.sqrMagnitude < 0.01f) continue; // not going anywhere: there is nothing to turn
                float angle = Vector3.Angle(v, toCam);
                if (angle > spreadHalfAngle) continue;
                int at = angles.Count;
                while (at > 0 && angles[at - 1] > angle) at--;
                if (at >= max) continue;
                angles.Insert(at, angle);
                picked.Insert(at, i);
                if (angles.Count > max) { angles.RemoveAt(max); picked.RemoveAt(max); }
            }
            return picked.Count;
        }

        /// <summary>'velocity' turned toward 'target' as far as 'maxDegrees' allows, at the same speed.</summary>
        public static Vector3 Redirect(Vector3 velocity, Vector3 from, Vector3 target, float maxDegrees)
        {
            float speed = velocity.magnitude;
            if (speed < 1e-4f) return velocity;
            Vector3 have = velocity / speed, want = (target - from).normalized;
            float angle = Vector3.Angle(have, want);
            if (angle < 1e-3f) return want * speed;
            if (angle <= maxDegrees) return want * speed;
            Vector3 axis = Vector3.Cross(have, want).normalized;
            return Quaternion.AngleAxis(maxDegrees, axis) * have * speed;
        }

        public static bool InCentre(Vector2 screen)
        {
            Vector2 c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            return (screen - c).magnitude < CentreRadiusFraction * Screen.height;
        }

        /// <summary>
        /// A spot toward the edge of the view on the side 'around' (radians) points to: where a piece sent at the camera is
        /// aimed, so it lands out of the way of the crosshair (spec §6.14, "mostly toward the edges").
        /// </summary>
        public static Vector2 EdgePoint(float around, float fraction)
        {
            float h = Screen.height;
            Vector2 c = new Vector2(Screen.width * 0.5f, h * 0.5f);
            float r = h * fraction;
            return c + new Vector2(Mathf.Cos(around) * r * 1.4f, Mathf.Sin(around) * r); // a wider view has more edge sideways
        }

        /// <summary>What a broken thing made of 'm' leaves on the visor. The table is in the spec (§6.14).</summary>
        public static VisorRule RuleFor(RealMaterial m, out VisorItemKind kind)
        {
            VisorRule rule = default;
            switch (m)
            {
                case RealMaterial.Glass:
                    rule = Two(VisorItemKind.GlassShard, VisorItemKind.Scratch); break;
                case RealMaterial.Porcelain:
                case RealMaterial.Terracotta:
                case RealMaterial.Marble:
                case RealMaterial.Sandstone:
                case RealMaterial.Concrete:
                case RealMaterial.Tile:
                    rule = Two(VisorItemKind.Chip, VisorItemKind.DustSmudge); break;
                case RealMaterial.Plywood:
                case RealMaterial.Pine:
                case RealMaterial.Oak:
                    rule = Two(VisorItemKind.Splinter, VisorItemKind.DustSmudge); break;
                case RealMaterial.Fruit:
                case RealMaterial.Cake:
                    rule = One(VisorItemKind.Juice); break;
                case RealMaterial.Watermelon:
                case RealMaterial.Pumpkin:
                    rule = Two(VisorItemKind.Juice, VisorItemKind.Seed); break;
                case RealMaterial.Electronics:
                    rule = One(VisorItemKind.Spark); break;
            }
            kind = rule.kind;
            return rule;
        }

        static VisorRule One(VisorItemKind kind) => new VisorRule { any = true, kind = kind };
        static VisorRule Two(VisorItemKind kind, VisorItemKind second) => new VisorRule { any = true, kind = kind, hasSecond = true, second = second };

        /// <summary>Seconds a thing stays on the visor before it has gone.</summary>
        public static float Lifetime(VisorItemKind kind)
        {
            switch (kind)
            {
                case VisorItemKind.GlassShard: return 1.5f;
                case VisorItemKind.Scratch: return 3f;
                case VisorItemKind.Chip: return 0.3f;
                case VisorItemKind.DustSmudge: return 1.5f;
                case VisorItemKind.Splinter: return 1.5f;
                case VisorItemKind.Juice: return 2f;
                case VisorItemKind.Seed: return 2.5f;
                case VisorItemKind.Powder: return 2f;
                case VisorItemKind.WaterDrop: return 2f;
                case VisorItemKind.Candy: return 0.25f; // it bounces off
                case VisorItemKind.Stuffing: return StuffingClingMax + StuffingDrift; // the longest; each tuft picks its own
                default: return 0.15f; // Spark
            }
        }

        /// <summary>The picture an item is drawn with.</summary>
        public static VisorShape ShapeOf(VisorItemKind kind)
        {
            switch (kind)
            {
                case VisorItemKind.GlassShard:
                case VisorItemKind.Chip:
                case VisorItemKind.Splinter: return VisorShape.Shard;
                case VisorItemKind.Scratch: return VisorShape.Star;
                case VisorItemKind.DustSmudge:
                case VisorItemKind.Powder:
                case VisorItemKind.Stuffing: return VisorShape.Smudge;
                case VisorItemKind.Spark: return VisorShape.Spark;
                default: return VisorShape.Drop; // Juice, Seed, WaterDrop, Candy
            }
        }

        /// <summary>Juice and water make a soft splat when they land; everything else is a tick.</summary>
        public static bool Splats(VisorItemKind kind) => kind == VisorItemKind.Juice || kind == VisorItemKind.WaterDrop;
    }
}
