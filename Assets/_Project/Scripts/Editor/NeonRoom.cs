using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
#if RAGEROOM_URP
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Builds the test room's look into the open scene (Tools > Rage Room > 2 calls it): walls, floor and ceiling as
    /// tiles with real-size textures; the neon (tubes that glow, and the lights that come from them); a caged work
    /// light; spray paint; haze; light probes; the wet floor's reflections; fog; and the camera's post-processing.
    ///
    /// Built for phones:
    /// - 9 live lights (a work light, eight neon lamps; the hanging lamp over the dining table adds one), one with shadows (a spot light: one shadow map; a point light would need six).
    /// - Floor and ceiling tiles of 1 m and wall tiles of 2 x 1.5 m, so at most 4 lights reach any tile. URP's Forward
    ///   renderer lights each object with at most 4 extra lights by default; on a bigger tile one would be dropped and
    ///   leave a visible seam. (Forward+ has no such limit; the tiles cost nothing there.)
    /// - One reflection probe, baked once to a file rather than rendered live.
    /// - Post-processing URP does in one pass (colour grade, vignette, grain), plus bloom.
    ///
    /// Positions are in the room's space: the floor is at y = 0, the walls' inner faces at x = +/- 7 and z = +/- 5, the
    /// ceiling at y = 3. The steel throwing wall is at +z.
    /// </summary>
    internal static class NeonRoom
    {
        /// <summary>Which faces of a box a mesh has: Right = +x, Left = -x, Top = +y, Bottom = -y, Front = +z, Back = -z.</summary>
        [System.Flags]
        internal enum Faces { None = 0, Right = 1, Left = 2, Top = 4, Bottom = 8, Front = 16, Back = 32, All = 63 }

        // What each kind of object takes part in. Solid surfaces block and bounce light when you bake, show up in
        // reflections and are batched; glowing things show in reflections but stay out of the bake (their lights do
        // that); haze is just drawn.
        internal const StaticEditorFlags Solid = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic
            | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
        internal const StaticEditorFlags Furniture = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic
            | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
        internal const StaticEditorFlags Glowing = StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic
            | StaticEditorFlags.ReflectionProbeStatic;
        /// <summary>4.3: glowing and part of the bake, so the neon's glow bounces into the room.</summary>
        internal const StaticEditorFlags Emitting = Glowing | StaticEditorFlags.ContributeGI;
        internal const StaticEditorFlags Haze = StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic;

        // ---- Fixtures --------------------------------------------------------------------------------------------

        sealed class Tube
        {
            public string name, material, glow; // glow: the haze card on the wall behind it (none for a hanging tube)
            public Vector3 from, to;
            public Vector3 wall;                // the way the wall behind it faces, into the room (zero: hanging)
            public float face;                  // where that wall's face is along its axis (0: the room's own wall, 7 or 5 m out)
        }

        /// <summary>The room's inside faces: x = +/-7, z = +/-5 (14 x 10 m); the steel throwing wall's face is at z = 4.9.</summary>
        const float HalfWidth = 7f, HalfDepth = 5f, SteelFace = 4.9f;

        static readonly Tube[] Tubes =
        {
            new Tube { name = "Neon: red line over the steel wall", material = RoomLook.NeonRed, glow = RoomLook.GlowRed,
                from = new Vector3(-2.3f, 2.75f, 4.86f), to = new Vector3(2.3f, 2.75f, 4.86f), wall = Vector3.back, face = SteelFace },
            new Tube { name = "Neon: blue bar over the glassware", material = RoomLook.NeonBlue,
                from = new Vector3(-1.2f, 2.45f, 3.5f), to = new Vector3(1.2f, 2.45f, 3.5f) },
            new Tube { name = "Neon: magenta line over the kitchen", material = RoomLook.NeonMagenta, glow = RoomLook.GlowMagenta,
                from = new Vector3(-6.4f, 2.5f, 4.96f), to = new Vector3(-3.8f, 2.5f, 4.96f), wall = Vector3.back },
            new Tube { name = "Neon: magenta upright (west wall)", material = RoomLook.NeonMagenta, glow = RoomLook.GlowMagenta,
                from = new Vector3(-6.96f, 0.5f, -0.2f), to = new Vector3(-6.96f, 2.5f, -0.2f), wall = Vector3.right },
            new Tube { name = "Neon: magenta upright (west wall)", material = RoomLook.NeonMagenta, glow = RoomLook.GlowMagenta,
                from = new Vector3(-6.96f, 0.5f, 1.4f), to = new Vector3(-6.96f, 2.5f, 1.4f), wall = Vector3.right },
            new Tube { name = "Neon: cyan line over the weapon rack", material = RoomLook.NeonCyan, glow = RoomLook.GlowCyan,
                from = new Vector3(-1.3f, 2.45f, -4.96f), to = new Vector3(1.3f, 2.45f, -4.96f), wall = Vector3.forward },
            new Tube { name = "Neon: cyan line over the gallery", material = RoomLook.NeonCyan, glow = RoomLook.GlowCyan,
                from = new Vector3(6.96f, 2.6f, -0.9f), to = new Vector3(6.96f, 2.6f, 1.2f), wall = Vector3.left },
            new Tube { name = "Blacklight tube (south wall)", material = RoomLook.Blacklight, glow = RoomLook.GlowViolet,
                from = new Vector3(3.4f, 2.75f, -4.96f), to = new Vector3(6.4f, 2.75f, -4.96f), wall = Vector3.forward },
            new Tube { name = "Neon: blue line over the office", material = RoomLook.NeonBlue, glow = RoomLook.GlowBlue,
                from = new Vector3(3.8f, 2.6f, 4.96f), to = new Vector3(6.2f, 2.6f, 4.96f), wall = Vector3.back },
            // The garage bay (x 7.2 to 13.2, z -3.2 to 3.2): red over the roll-up door, magenta and cyan down its sides.
            new Tube { name = "Neon: red line over the garage door", material = RoomLook.NeonRed, glow = RoomLook.GlowRed,
                from = new Vector3(13.16f, 2.7f, -2.6f), to = new Vector3(13.16f, 2.7f, 2.6f), wall = Vector3.left, face = 13.2f },
            new Tube { name = "Neon: magenta line in the garage", material = RoomLook.NeonMagenta, glow = RoomLook.GlowMagenta,
                from = new Vector3(8f, 2.5f, 3.16f), to = new Vector3(12.6f, 2.5f, 3.16f), wall = Vector3.back, face = 3.2f },
            new Tube { name = "Neon: cyan line in the garage", material = RoomLook.NeonCyan, glow = RoomLook.GlowCyan,
                from = new Vector3(8f, 0.5f, -3.16f), to = new Vector3(12.6f, 0.5f, -3.16f), wall = Vector3.forward, face = 3.2f },
        };

        const float TubeDiameter = 0.028f;
        const float CeilingHeight = 3f;
        static readonly Vector3 RingCentre = new Vector3(0f, 1.4f, 4.865f);
        const float RingRadius = 0.78f;

        sealed class Lamp
        {
            public string name, colour; // colour: the neon material it shines like
            public Vector3 position;
            public float intensity, range;
        }

        /// <summary>
        /// The light the neon gives: one light per colour, placed where it does its work (the red in front of the target
        /// and the toilet, the blue right over the glassware...) rather than strung along each tube. Ranges are kept
        /// short, so each lights its own part of the room (pools of colour, darkness between) and, with the work light,
        /// no tile is within reach of more than 4 (the closest call is 9 cm out of range).
        /// </summary>
        static readonly Lamp[] Lamps =
        {
            new Lamp { name = "Light: red (steel wall and target)", colour = RoomLook.NeonRed, position = new Vector3(0f, 1.5f, 3.7f), intensity = 3.84f, range = 5.5f },
            new Lamp { name = "Light: blue (glassware)", colour = RoomLook.NeonBlue, position = new Vector3(0f, 2.4f, 3.2f), intensity = 4.16f, range = 5.5f },
            new Lamp { name = "Light: magenta (kitchen)", colour = RoomLook.NeonMagenta, position = new Vector3(-5.2f, 1.9f, 3.8f), intensity = 3f, range = 5.5f },
            new Lamp { name = "Light: magenta (dining)", colour = RoomLook.NeonMagenta, position = new Vector3(-6f, 1.6f, 0.6f), intensity = 3f, range = 5.5f },
            new Lamp { name = "Light: cyan (weapon rack)", colour = RoomLook.NeonCyan, position = new Vector3(0f, 1.9f, -4f), intensity = 3.52f, range = 5.5f },
            new Lamp { name = "Light: cyan (gallery)", colour = RoomLook.NeonCyan, position = new Vector3(6f, 2.2f, 0.2f), intensity = 3.52f, range = 5.5f },
            new Lamp { name = "Light: blacklight (living)", colour = RoomLook.Blacklight, position = new Vector3(4.9f, 2.3f, -3.6f), intensity = 3.52f, range = 5.5f },
            new Lamp { name = "Light: blue (office)", colour = RoomLook.NeonBlue, position = new Vector3(5.2f, 2.3f, 3.9f), intensity = 3.84f, range = 5.5f },
            // The garage bay (4.4), one by each of its tubes.
            new Lamp { name = "Light: red (garage door)", colour = RoomLook.NeonRed, position = new Vector3(12.6f, 2.4f, 0f), intensity = 3.52f, range = 5.5f },
            new Lamp { name = "Light: magenta (garage)", colour = RoomLook.NeonMagenta, position = new Vector3(10.3f, 2.4f, 2.8f), intensity = 3.52f, range = 5.5f },
            new Lamp { name = "Light: cyan (garage)", colour = RoomLook.NeonCyan, position = new Vector3(10.3f, 0.7f, -2.8f), intensity = 3.52f, range = 5.5f },
        };

        /// <summary>The caged LED work light hanging over the middle of the smash zone: neutral light to judge colours by.</summary>
        static readonly Vector3 WorkLightPosition = new Vector3(0f, 2.62f, -0.7f);

        sealed class Decal
        {
            public string name, material;
            public Vector3 position, wall; // wall: the way the wall faces; decals sit 1.5 cm off it
            public Vector2 size;
        }

        static readonly Decal[] Decals =
        {
            // HERE is painted where RAGE was, in the same neon style, on the bare west wall of the bedroom end
            new Decal { name = "Spray paint: HERE", material = RoomLook.PaintHere, position = new Vector3(-6.985f, 1.6f, -3.2f), wall = Vector3.right, size = new Vector2(2f, 1f) },
            new Decal { name = "Spray paint: SMASH", material = RoomLook.PaintSmash, position = new Vector3(6.985f, 1.8f, -3.9f), wall = Vector3.left, size = new Vector2(2f, 1f) },
            new Decal { name = "Spray paint: BREAK", material = RoomLook.PaintBreak, position = new Vector3(5f, 1.5f, -4.985f), wall = Vector3.forward, size = new Vector2(3f, 1.5f) },
            new Decal { name = "Spray paint: target", material = RoomLook.PaintTarget, position = new Vector3(0f, 1.4f, 4.885f), wall = Vector3.back, size = new Vector2(1.5f, 1.5f) },
        };

        // ---- Room shell ------------------------------------------------------------------------------------------

        /// <summary>
        /// A wall, floor or ceiling: one collider box (what things hit and what sounds), with the face you see, the
        /// one facing 'inward', split into tiles of about tileWidth (across) by tileHeight (up a wall).
        /// </summary>
        internal static GameObject Shell(string name, Transform parent, Vector3 centre, Vector3 size, Vector3 inward,
            Material material, float tileWidth, float tileHeight)
        {
            var shell = new GameObject(name);
            shell.transform.SetParent(parent, false);
            shell.transform.localPosition = centre;
            shell.AddComponent<BoxCollider>().size = size;
            GameObjectUtility.SetStaticEditorFlags(shell, Solid);

            int across = MajorAxis(inward);
            int a = (across + 1) % 3, b = (across + 2) % 3;
            int countA = Mathf.Max(1, Mathf.RoundToInt(size[a] / (a == 1 ? tileHeight : tileWidth)));
            int countB = Mathf.Max(1, Mathf.RoundToInt(size[b] / (b == 1 ? tileHeight : tileWidth)));
            float lengthA = size[a] / countA, lengthB = size[b] / countB;
            Faces face = FaceOf(inward);
            for (int i = 0; i < countA; i++)
            for (int j = 0; j < countB; j++)
            {
                var tile = new GameObject($"Tile {i + 1}-{j + 1}");
                tile.transform.SetParent(shell.transform, false);
                Vector3 position = Vector3.zero;
                position[across] = Mathf.Sign(inward[across]) * size[across] * 0.5f;
                position[a] = -size[a] * 0.5f + (i + 0.5f) * lengthA;
                position[b] = -size[b] * 0.5f + (j + 0.5f) * lengthB;
                tile.transform.localPosition = position;
                Vector3 tileSize = Vector3.zero;
                tileSize[a] = lengthA;
                tileSize[b] = lengthB;
                AddMesh(tile, BoxMesh($"{name} ({tile.name})", tile.transform, tileSize, face), material);
                GameObjectUtility.SetStaticEditorFlags(tile, Solid);
            }
            return shell;
        }

        /// <summary>
        /// Gives a furniture box (a pedestal, the desk...) its look: a box mesh of its size with real-size texture
        /// coordinates. 'grain' runs wood grain along the box's length.
        /// </summary>
        internal static void Furnish(GameObject box, Vector3 size, Material material, bool grain)
        {
            AddMesh(box, BoxMesh(box.name, box.transform, size, Faces.All, grain), material);
            GameObjectUtility.SetStaticEditorFlags(box, Furniture);
        }

        static MeshRenderer AddMesh(GameObject go, Mesh mesh, Material material)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        /// <summary>
        /// A box centred on 'owner' (size along its local axes; a size of 0 on one axis makes a flat face), with only
        /// the faces asked for. Texture coordinates are world positions in metres, measured across each face as you
        /// look at it (up is up on walls; on floors and ceilings, +z is up), so neighbouring pieces line up without
        /// seams and a material's Tiling sets how big its texture is in the room. With 'grain', faces on which the box
        /// is longest upright get their texture turned, so wood grain runs along a post rather than across it.
        /// Comes with lightmap UVs, for Generate Lighting.
        /// </summary>
        internal static Mesh BoxMesh(string name, Transform owner, Vector3 size, Faces faces, bool grain = false)
        {
            var vertices = new List<Vector3>(24);
            var normals = new List<Vector3>(24);
            var tangents = new List<Vector4>(24);
            var uv = new List<Vector2>(24);
            var triangles = new List<int>(36);
            int longest = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            Vector3 lengthWorld = owner.TransformDirection(Axis(longest));

            for (int f = 0; f < 6; f++)
            {
                if ((faces & (Faces)(1 << f)) == 0) continue;
                int k = f / 2, a = (k + 1) % 3, b = (k + 2) % 3;
                Vector3 normal = Axis(k) * (f % 2 == 0 ? 1f : -1f);
                Vector3 centre = normal * (size[k] * 0.5f);
                Vector3 halfA = Axis(a) * (size[a] * 0.5f), halfB = Axis(b) * (size[b] * 0.5f);
                Vector3[] corners = { centre - halfA - halfB, centre - halfA + halfB, centre + halfA + halfB, centre + halfA - halfB };
                if (Vector3.Dot(Vector3.Cross(Axis(b), Axis(a)), normal) < 0f)
                    System.Array.Reverse(corners, 1, 3); // clockwise as seen from the front: Unity's front faces

                // The face as you look at it, in the world: u to your right, v up.
                Vector3 facing = -owner.TransformDirection(normal);
                Vector3 up = Mathf.Abs(facing.y) > 0.7f ? Vector3.forward : Vector3.up;
                Vector3 uWorld = Vector3.Cross(up, facing).normalized;
                Vector3 vWorld = Vector3.Cross(facing, uWorld);
                if (grain && Mathf.Abs(Vector3.Dot(vWorld, lengthWorld)) > 0.9f)
                {
                    Vector3 turned = uWorld;
                    uWorld = vWorld;
                    vWorld = -turned;
                }
                Vector3 tangent = owner.InverseTransformDirection(uWorld);
                float handedness = Vector3.Dot(Vector3.Cross(normal, tangent), owner.InverseTransformDirection(vWorld)) < 0f ? -1f : 1f;

                int start = vertices.Count;
                foreach (Vector3 corner in corners)
                {
                    Vector3 world = owner.TransformPoint(corner);
                    vertices.Add(corner);
                    normals.Add(normal);
                    tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, handedness));
                    uv.Add(new Vector2(Vector3.Dot(world, uWorld), Vector3.Dot(world, vWorld)));
                }
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            var mesh = new Mesh { name = name };
            mesh.vertices = vertices.ToArray();
            mesh.normals = normals.ToArray();
            mesh.tangents = tangents.ToArray();
            mesh.uv = uv.ToArray();
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            Unwrapping.GenerateSecondaryUVSet(mesh);
            return mesh;
        }

        // ---- Neon, lights, paint and haze ------------------------------------------------------------------------

        /// <summary>The neon tubes and their light, the work light, the spray paint and the dust hanging in the air.</summary>
        internal static void Fixtures(Transform room)
        {
            Transform neon = Group(room, "Neon");
            foreach (Tube tube in Tubes) MakeTube(neon, tube);
            TargetRing(neon);

            Transform lights = Group(room, "Lights");
            foreach (Lamp lamp in Lamps)
            {
                Light light = NewLight(lights, lamp.name, lamp.position, LightType.Point, RoomLook.ColourOf(lamp.colour), lamp.intensity, lamp.range);
                light.shadows = LightShadows.None; // a shadowed point light renders six shadow maps: too slow for a phone
                // 4.3: baked. Each lights its whole area with soft bounce at no cost on the phone; moving things get it
                // through the light probes. If the bake fails, RoomBake makes them live (Realtime) instead.
                light.lightmapBakeType = LightmapBakeType.Baked;
            }
            foreach (Transform child in lights)
            {
                Light neonLight = child.GetComponent<Light>();
                if (neonLight == null) continue;
                neonLight.range *= 1.35f;     // 4.3.1: the pools of colour meet, no black gaps between them
                neonLight.intensity *= 1.3f;
            }
            CeilingPanels(room);
            WorkLight(room);

            Transform paint = Group(room, "Spray Paint");
            foreach (Decal decal in Decals) MakeDecal(paint, decal);
            DustInTheAir(room);
        }

        /// <summary>The room's sound (spec §6.9): its reverb and its quiet hum, from <see cref="RoomSounds.Airs"/>. The room is 14 x 10 x 3 m.</summary>
        internal static void Acoustics(Transform room) => RoomSounds.GiveAir(room, "neon_room", new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(14f, 3f, 10f)));

        static void MakeTube(Transform parent, Tube tube)
        {
            Vector3 direction = tube.to - tube.from;
            float length = direction.magnitude;
            direction /= length;
            // A cylinder primitive is 2 m long along its y axis.
            GameObject glass = Piece(tube.name, parent, PrimitiveType.Cylinder, (tube.from + tube.to) * 0.5f, AlongY(direction),
                new Vector3(TubeDiameter, length * 0.5f, TubeDiameter), RoomLook.Get(tube.material), Emitting);
            glass.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            if (tube.wall == Vector3.zero)
            {
                // Hanging: two wires up to the ceiling.
                foreach (float t in new[] { 0.06f, 0.94f })
                {
                    Vector3 at = Vector3.Lerp(tube.from, tube.to, t);
                    float drop = CeilingHeight - at.y;
                    Piece("Wire", parent, PrimitiveType.Cylinder, at + Vector3.up * (drop * 0.5f), Quaternion.identity,
                        new Vector3(0.006f, drop * 0.5f, 0.006f), RoomLook.Get(RoomLook.BlackMetal), Furniture);
                }
                return;
            }

            // Two brackets holding it off the wall, and the glow of the haze around it, painted on the wall behind.
            float gap = TubeDistanceFromWall(tube);
            foreach (float t in new[] { 0.08f, 0.92f })
            {
                Vector3 at = Vector3.Lerp(tube.from, tube.to, t) - tube.wall * (gap * 0.5f);
                Vector3 scale = new Vector3(0.025f, 0.025f, 0.025f);
                scale[MajorAxis(tube.wall)] = gap;
                Piece("Bracket", parent, PrimitiveType.Cube, at, Quaternion.identity, scale, RoomLook.Get(RoomLook.BlackMetal), Furniture);
            }
            Material glow = Card(tube.glow);
            if (glow == null) return;
            Vector3 onWall = (tube.from + tube.to) * 0.5f - tube.wall * (gap - 0.01f);
            float across = 0.7f; // the glow's height (for an upright tube, its width)
            if (Mathf.Abs(direction.y) < 0.5f) across = Mathf.Min(across, 2f * (CeilingHeight - 0.02f - onWall.y)); // not into the ceiling
            GameObject card = Piece("Glow on the wall", parent, PrimitiveType.Quad, onWall,
                Quaternion.LookRotation(-tube.wall, Vector3.Cross(-tube.wall, direction)), new Vector3(length + 0.5f, across, 1f),
                glow, Haze);
            card.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>
        /// A card's material (paint, glow, a light shaft), or null if its texture isn't in the project: without it the
        /// card would be a flat glowing rectangle, so it's left out until the texture is there.
        /// </summary>
        static Material Card(string name)
        {
            Material material = RoomLook.Get(name);
            return material != null && material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null ? material : null;
        }

        /// <summary>How far a wall tube's centre is from its wall (the room's inner faces are at x = +/-7, z = +/-5).</summary>
        static float TubeDistanceFromWall(Tube tube)
        {
            int axis = MajorAxis(tube.wall);
            float face = tube.face > 0f ? tube.face : axis == 0 ? HalfWidth : HalfDepth;
            return face - Mathf.Abs(tube.from[axis]);
        }

        /// <summary>A neon ring round the target painted on the steel wall.</summary>
        static void TargetRing(Transform parent)
        {
            var ring = new GameObject("Neon: red ring round the target");
            ring.transform.SetParent(parent, false);
            ring.transform.localPosition = RingCentre;
            MeshRenderer renderer = AddMesh(ring, Torus("Neon ring", RingRadius, TubeDiameter * 0.5f), RoomLook.Get(RoomLook.NeonRed));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(ring, Emitting);
        }

        /// <summary>A ring in the xy plane (facing +/- z): radius to the middle of the tube, and the tube's own radius.</summary>
        internal static Mesh Torus(string name, float radius, float tubeRadius, int segments = 64, int sides = 8)
        {
            var vertices = new Vector3[(segments + 1) * (sides + 1)];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i <= segments; i++)
            {
                float around = 2f * Mathf.PI * i / segments;
                var outward = new Vector3(Mathf.Cos(around), Mathf.Sin(around), 0f);
                for (int j = 0; j <= sides; j++)
                {
                    float roll = 2f * Mathf.PI * j / sides;
                    Vector3 n = outward * Mathf.Cos(roll) + Vector3.forward * Mathf.Sin(roll);
                    int v = i * (sides + 1) + j;
                    vertices[v] = outward * radius + n * tubeRadius;
                    normals[v] = n;
                    uv[v] = new Vector2((float)i / segments, (float)j / sides);
                }
            }
            var triangles = new int[segments * sides * 6];
            int t = 0;
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i * (sides + 1) + j, b = a + sides + 1, c = b + 1, d = a + 1;
                triangles[t++] = a; triangles[t++] = b; triangles[t++] = c;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = d;
            }
            var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// A caged LED lamp on a cable, with the one shadow-casting light in the room (a spot pointing down) and two
        /// crossed cards for the cone of light it makes in the haze.
        /// </summary>
        static void WorkLight(Transform room)
        {
            Transform lamp = Group(room, "Work Light (caged LED)");
            lamp.localPosition = WorkLightPosition;
            Material black = RoomLook.Get(RoomLook.BlackMetal);
            GameObject led = Piece("LED", lamp, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), Quaternion.identity,
                new Vector3(0.2f, 0.035f, 0.2f), RoomLook.Get(RoomLook.WarmLed), Glowing);
            led.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -0.12f : 0.12f, z = i < 2 ? -0.12f : 0.12f;
                Piece("Cage", lamp, PrimitiveType.Cube, new Vector3(x, -0.02f, z), Quaternion.identity, new Vector3(0.008f, 0.12f, 0.008f), black, Furniture);
            }
            Piece("Cage", lamp, PrimitiveType.Cube, new Vector3(0f, -0.08f, 0f), Quaternion.identity, new Vector3(0.25f, 0.008f, 0.008f), black, Furniture);
            Piece("Cage", lamp, PrimitiveType.Cube, new Vector3(0f, -0.08f, 0f), Quaternion.identity, new Vector3(0.008f, 0.008f, 0.25f), black, Furniture);
            float cable = CeilingHeight - WorkLightPosition.y - 0.04f;
            Piece("Cable", lamp, PrimitiveType.Cylinder, new Vector3(0f, 0.04f + cable * 0.5f, 0f), Quaternion.identity,
                new Vector3(0.006f, cable * 0.5f, 0.006f), black, Furniture);

            Light light = NewLight(lamp, "Light: caged work light", new Vector3(0f, -0.01f, 0f), LightType.Spot,
                RoomLook.ColourOf(RoomLook.WarmLed), 3f, 4f);
            light.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // shine straight down
            light.spotAngle = 130f;
            light.innerSpotAngle = 80f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            // 4.2.1: no haze card: on a phone it read as a see-through rectangle, not light in the air.
        }

        /// <summary>
        /// 4.3.1: six LED panels in the ceiling, two rows of three, each a baked area light. They light the whole room evenly
        /// with soft shadows and bounce, so every wall and item reads; the neon stays the colour on top. Baked, they cost
        /// nothing on the phone; moving things get their light through the probes.
        /// </summary>
        static void CeilingPanels(Transform room)
        {
            Transform panels = Group(room, "Ceiling Panels (LED)");
            Material led = RoomLook.Get(RoomLook.WarmLed);
            var size = new Vector2(1.2f, 0.6f);
            var spots = new List<Vector2>();
            for (int ix = 0; ix < 3; ix++)
            for (int iz = 0; iz < 2; iz++)
                spots.Add(new Vector2(-4.5f + ix * 4.5f, -2.2f + iz * 4.4f));
            spots.Add(new Vector2(10.3f, -1.8f)); // two over the garage, either side of the car
            spots.Add(new Vector2(10.3f, 1.8f));
            foreach (Vector2 spot in spots)
            {
                var at = new Vector3(spot.x, CeilingHeight - 0.02f, spot.y);
                GameObject panel = Piece("LED panel", panels, PrimitiveType.Cube, at, Quaternion.identity,
                    new Vector3(size.x, 0.02f, size.y), led, Glowing);
                panel.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var light = new GameObject("Light: ceiling panel").AddComponent<Light>();
                light.transform.SetParent(panels, false);
                light.transform.localPosition = at + Vector3.down * 0.03f;
                light.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // shines straight down
                light.type = LightType.Rectangle;
                light.areaSize = size;
                light.color = new Color(1f, 0.95f, 0.88f);
                light.intensity = 14f;
                light.range = 12f;
                light.lightmapBakeType = LightmapBakeType.Baked;
            }
        }

        static Light NewLight(Transform parent, string name, Vector3 position, LightType type, Color colour, float intensity, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = position;
            light.type = type;
            light.color = colour;
            light.intensity = intensity;
            light.range = range;
            // Mixed: lit live (so swings and flying debris catch the neon), and Generate Lighting bakes its bounce.
            light.lightmapBakeType = LightmapBakeType.Mixed;
            return light;
        }

        static void MakeDecal(Transform parent, Decal decal)
        {
            Material paint = Card(decal.material);
            if (paint == null) return;
            GameObject quad = Piece(decal.name, parent, PrimitiveType.Quad, decal.position,
                Quaternion.LookRotation(-decal.wall, Vector3.up), // faces into the room, upright
                new Vector3(decal.size.x, decal.size.y, 1f), paint, Glowing);
            quad.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>
        /// Fine dust drifting through the whole room. It's lit by the room's lights and added on top, so it shows
        /// only where light falls: a sparkle in the neon, nothing in the dark. 160 particles, always on.
        /// </summary>
        static void DustInTheAir(Transform room)
        {
            var dust = new GameObject("Dust in the air");
            dust.transform.SetParent(room, false);
            dust.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            var system = dust.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.prewarm = true; // already hanging there when the scene starts
            main.playOnAwake = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.005f, 0.03f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.004f, 0.012f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.97f, 0.92f, 1f));
            main.gravityModifier = 0f;
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.enabled = true;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(12f); // 160 alive on average

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(13.2f, 2.6f, 9.2f);
            shape.randomDirectionAmount = 1f;

            ParticleSystem.NoiseModule noise = system.noise; // a slow, lazy drift
            noise.enabled = true;
            noise.strength = new ParticleSystem.MinMaxCurve(0.03f);
            noise.frequency = 0.25f;
            noise.scrollSpeed = new ParticleSystem.MinMaxCurve(0.05f);
            noise.quality = ParticleSystemNoiseQuality.Low;

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0.8f, 0.8f), new GradientAlphaKey(0f, 1f) });
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(fade);

            var renderer = dust.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = FxContent.MoteMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // ---- Probes, atmosphere, camera, post-processing -----------------------------------------------------------

        /// <summary>
        /// Last, once everything else is in place: light probes (how moving things pick up baked light), fog and
        /// ambient light, the colour grade, and the room's reflections, baked to a file.
        /// </summary>
        internal static void FinishLighting(Transform room)
        {
            AddLightProbes(room);
            Atmosphere();
            PostProcessing(room);
            // One box-projected probe per room: the garage's walls are not where the main room's are.
            BakeReflections(AddReflectionProbe(room, ReflectionProbeName, new Vector3(0f, 1.5f, 0f), new Vector3(14.2f, 3.2f, 10.2f)));
            BakeReflections(AddReflectionProbe(room, GarageProbeName, new Vector3(10.2f, 1.5f, 0f), new Vector3(6.2f, 3.2f, 6.6f)));
        }

        static void AddLightProbes(Transform room)
        {
            var group = new GameObject("Light Probes").AddComponent<LightProbeGroup>();
            group.transform.SetParent(room, false);
            var positions = new List<Vector3>();
            // 4.3: a 1 m grid over the whole floor at debris, chest and swing height (420 probes, about 40 KB):
            // baked neon reaches moving things only through these, so they must sit where the light changes.
            float[] heights = { 0.3f, 1.2f, 2.3f };
            for (int ix = 0; ix < 14; ix++)
            foreach (float y in heights)
            for (int iz = 0; iz < 10; iz++)
                positions.Add(new Vector3(-6.5f + ix, y, -4.5f + iz));
            // The garage bay (4.4): the car's parts are moving bodies, lit only by these.
            for (int ix = 0; ix < 6; ix++)
            foreach (float y in heights)
            for (int iz = 0; iz < 6; iz++)
                positions.Add(new Vector3(7.7f + ix, y, -2.75f + iz * 1.1f));
            group.probePositions = positions.ToArray();
        }

        static void Atmosphere()
        {
            RenderSettings.skybox = null;                                 // a closed room: no sky
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.3f, 0.29f, 0.34f);  // 4.3.1: brighter fill, nothing falls to black
            RenderSettings.fog = true;                                    // a light haze for depth
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.06f, 0.05f, 0.08f);
            RenderSettings.fogDensity = 0.02f;
            Lightmapping.lightingSettings = RoomLook.Lighting();
        }

        internal const string GarageProbeName = "Reflections (garage)";

        /// <summary>
        /// One probe for the whole room. Box projection makes its reflections line up with the walls, so the neon
        /// shows in the wet floor where it should. It captures the room once (Custom mode, saved to a file).
        ///
        /// Its box reaches 10 cm past the walls, floor and ceiling, with a 5 cm blend distance. Where URP blends probes
        /// (Probe Blending on, or the GPU Resident Drawer, which always blends), a surface within the blend distance of
        /// the box's edge takes part of its reflection from the sky instead, and this room has no sky: with a box
        /// exactly the room's size, the floor, right on its edge, would reflect nothing.
        /// </summary>
        internal const string ReflectionProbeName = "Reflections (wet floor, glass, steel)";

        static ReflectionProbe AddReflectionProbe(Transform room, string name, Vector3 centre, Vector3 size)
        {
            var probe = new GameObject(name).AddComponent<ReflectionProbe>();
            probe.transform.SetParent(room, false);
            probe.transform.localPosition = centre;
            probe.mode = ReflectionProbeMode.Custom;
            probe.size = size;                        // the inside of the room and 10 cm more all round
            probe.blendDistance = 0.05f;
            probe.boxProjection = true;
            probe.resolution = 256;
            probe.hdr = true;                         // reflected neon stays brighter than white, so it blooms too
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probe.nearClipPlane = 0.05f;
            probe.farClipPlane = 25f;
            return probe;
        }

        internal static void BakeReflections(ReflectionProbe probe)
        {
            RageRoomSetup.EnsureFolder(RoomLook.Folder);
            BakeReflections(probe, probe.gameObject.name == GarageProbeName ? RoomLook.GarageReflectionsPath : RoomLook.ReflectionsPath);
        }

        /// <summary>Captures what a Custom probe sees into a cubemap at this path.</summary>
        internal static void BakeReflections(ReflectionProbe probe, string path)
        {
            Cubemap cubemap = null;
            // Shaders still compiling in the background would be captured as Unity's cyan stand-ins: wait for the real ones.
            bool asyncShaders = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            bool baked;
            try { baked = Lightmapping.BakeReflectionProbe(probe, path); }
            finally { ShaderUtil.allowAsyncCompilation = asyncShaders; }
            if (baked)
            {
                cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                if (cubemap == null)
                {
                    AssetDatabase.ImportAsset(path);
                    cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                }
            }
            if (cubemap != null)
            {
                probe.customBakedTexture = cubemap;
                return;
            }
            probe.mode = ReflectionProbeMode.Baked; // Generate Lighting bakes Baked probes
            Debug.LogWarning("Rage Room: couldn't bake the room's reflections just now, so the floor, glass and steel reflect " +
                             "nothing yet. Window > Rendering > Lighting > Generate Lighting will bake them.");
        }

        /// <summary>
        /// The player's camera: HDR (neon brighter than white), post-processing, SMAA (smooth edges without TAA's
        /// smearing on fast swings), dithering (no banding in dark gradients), and black where there's nothing.
        /// </summary>
        internal static void SetUpCamera(Camera camera)
        {
            camera.allowHDR = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.farClipPlane = 40f; // the room is 14 m across; a short range keeps depth precise for the wall decals
#if RAGEROOM_URP
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.Medium;
            data.dithering = true;
#endif
        }

        static void PostProcessing(Transform room)
        {
#if RAGEROOM_URP
            VolumeProfile profile = RoomLook.PostProcessing();
            if (profile == null) return;
            var volume = new GameObject("Colour Grade (post-processing)").AddComponent<Volume>();
            volume.transform.SetParent(room, false);
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            volume.gameObject.AddComponent<BrightnessApplier>();
#endif
        }

        // ---- Helpers ------------------------------------------------------------------------------------------------

        static Transform Group(Transform parent, string name)
        {
            Transform group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        /// <summary>A visual-only primitive (its collider removed): fixtures are never hit, they're out of reach.</summary>
        static GameObject Piece(string name, Transform parent, PrimitiveType type, Vector3 position, Quaternion rotation,
            Vector3 scale, Material material, StaticEditorFlags flags)
        {
            GameObject piece = GameObject.CreatePrimitive(type);
            piece.name = name;
            Object.DestroyImmediate(piece.GetComponent<Collider>());
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = position;
            piece.transform.localRotation = rotation;
            piece.transform.localScale = scale;
            piece.GetComponent<MeshRenderer>().sharedMaterial = material;
            GameObjectUtility.SetStaticEditorFlags(piece, flags);
            return piece;
        }

        /// <summary>A rotation that turns the y axis (a cylinder's length) onto 'direction'.</summary>
        static Quaternion AlongY(Vector3 direction)
        {
            Vector3 side = Mathf.Abs(direction.y) > 0.9f ? Vector3.forward : Vector3.up;
            return Quaternion.LookRotation(Vector3.Cross(direction, side).normalized, direction);
        }

        static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;

        static int MajorAxis(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            return x >= y && x >= z ? 0 : y >= z ? 1 : 2;
        }

        static Faces FaceOf(Vector3 inward)
        {
            int axis = MajorAxis(inward);
            bool positive = inward[axis] > 0f;
            return axis == 0 ? (positive ? Faces.Right : Faces.Left)
                 : axis == 1 ? (positive ? Faces.Top : Faces.Bottom)
                 : (positive ? Faces.Front : Faces.Back);
        }
    }
}
