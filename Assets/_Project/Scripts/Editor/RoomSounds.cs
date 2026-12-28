using System.Collections.Generic;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Tells a room's floors, walls and furniture what they sound like, from the names of the materials they are drawn with.
    /// Sound only (<see cref="SoundSurface"/>): what breaks, slides and bounces on them stays as it was.
    /// </summary>
    public static class RoomSounds
    {
        static readonly (string name, RealMaterial material)[] Names =
        {
            ("floor", RealMaterial.Pine), ("walnut", RealMaterial.Oak), ("oak", RealMaterial.Oak), ("wood", RealMaterial.Oak), ("slate", RealMaterial.Sandstone), ("stone", RealMaterial.Sandstone),
            ("brass", RealMaterial.Brass), ("iron", RealMaterial.CastIron), ("estoc", RealMaterial.Steel), ("cup", RealMaterial.Porcelain), ("plate", RealMaterial.Porcelain),
            ("cover", RealMaterial.Cardboard), ("paper", RealMaterial.Paper),
        };

        /// <summary>The real material a picture material stands for, by its name. False if the name says nothing.</summary>
        public static bool TryMaterial(string name, out RealMaterial material)
        {
            foreach ((string part, RealMaterial real) in Names)
                if (name != null && name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0) { material = real; return true; }
            material = default;
            return false;
        }

        /// <summary>
        /// Gives every solid, unmoving part of the room its sound, and a floor of boards its patches of stone. Parts that have
        /// one are brought up to date; things that move, break or have an ImpactSurface are left alone. Returns how many it did.
        /// </summary>
        public static int Give(GameObject room, Mesh stones)
        {
            Rect[] patches = Patches(stones);
            int given = 0;
            foreach (Collider solid in room.GetComponentsInChildren<Collider>(true))
            {
                if (solid.isTrigger || solid.GetComponentInParent<Rigidbody>(true) != null || solid.GetComponentInParent<Breakable>(true) != null || solid.GetComponentInParent<ImpactSurface>(true) != null) continue;
                var look = solid.GetComponent<MeshRenderer>();
                if (look == null || look.sharedMaterial == null || !TryMaterial(look.sharedMaterial.name, out RealMaterial material)) continue;
                var sound = solid.GetComponent<SoundSurface>();
                if (sound == null) sound = solid.gameObject.AddComponent<SoundSurface>();
                sound.material = material;
                sound.patches = material == RealMaterial.Pine ? patches : new Rect[0];
                sound.patchMaterial = RealMaterial.Sandstone;
                given++;
            }
            return given;
        }

        /// <summary>What a room sounds like when nothing happens in it, and what it does to every sound made there.</summary>
        internal sealed class Air
        {
            public string world;              // its id in Data/Worlds/worlds.json
            public string tone;               // the quiet loop, in Audio/Recorded/sounds.json
            public float toneVolume;          // at the default sliders
            public AudioReverbPreset preset;  // User = the numbers below, in Unity's units (hundredths of a dB, seconds)
            public int room, roomHF, reflections, reverb;
            public float decayTime, decayHFRatio, reflectionsDelay, reverbDelay;
        }

        /// <summary>Every room has one entry. A new world without one fails test S55.</summary>
        internal static readonly Air[] Airs =
        {
            new Air { world = "neon_room", tone = "room.tone", toneVolume = 0.25f, preset = AudioReverbPreset.Room },
            // A furnished study, 8.6 x 11.5 x 4.2 m: boards answer early and warm, books and rugs take the highs.
            new Air
            {
                world = "wooden_room", tone = "room.tone_wood", toneVolume = 0.12f, preset = AudioReverbPreset.User,
                room = -1000, roomHF = -1200, decayTime = 0.6f, decayHFRatio = 0.5f, reflections = -900, reflectionsDelay = 0.012f, reverb = -100, reverbDelay = 0.02f,
            },
        };

        /// <summary>
        /// Gives a room its reverb zone, which covers all of it and fades out just beyond, and its room tone, which plays
        /// without direction. Doing it again replaces them.
        /// </summary>
        public static void GiveAir(Transform room, string world, Bounds inside)
        {
            Air air = System.Array.Find(Airs, a => a.world == world);
            Transform old = room.Find("Acoustics");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var sound = new GameObject("Acoustics").transform;
            sound.SetParent(room, false);

            var zone = new GameObject("Reverb Zone");
            zone.transform.SetParent(sound, false);
            zone.transform.position = inside.center;
            var reverb = zone.AddComponent<AudioReverbZone>();
            reverb.reverbPreset = air.preset;
            reverb.minDistance = Mathf.CeilToInt(inside.extents.magnitude); // as far as the corners
            reverb.maxDistance = reverb.minDistance + 3f;
            if (air.preset == AudioReverbPreset.User)
            {
                reverb.room = air.room;
                reverb.roomHF = air.roomHF;
                reverb.decayTime = air.decayTime;
                reverb.decayHFRatio = air.decayHFRatio;
                reverb.reflections = air.reflections;
                reverb.reflectionsDelay = air.reflectionsDelay;
                reverb.reverb = air.reverb;
                reverb.reverbDelay = air.reverbDelay;
            }

            AudioClip[] tones = AudioContent.Recorded(air.tone, SoundChoice.Layer.Light).clips;
            if (tones == null || tones.Length == 0) return; // the recordings aren't in the project: a silent room, not an error
            var tone = new GameObject("Room Tone");
            tone.transform.SetParent(sound, false);
            var source = tone.AddComponent<AudioSource>();
            source.clip = tones[0];
            source.loop = true;
            source.playOnAwake = true;
            source.spatialBlend = 0f;
            source.volume = air.toneVolume;
            // The ambience slider scales it live; toneVolume is the loudness at the default sliders (master 1, ambience 0.7).
            tone.AddComponent<AmbienceSource>().baseVolume = air.toneVolume / GameSettings.DefaultAmbienceVolume;
        }

        /// <summary>The areas StoneFloor.Build's mesh covers, in the world (it is built in world coordinates, four corners a patch).</summary>
        public static Rect[] Patches(Mesh stones)
        {
            if (stones == null) return new Rect[0];
            Vector3[] v = stones.vertices;
            var list = new List<Rect>();
            for (int i = 0; i + 3 < v.Length; i += 4) list.Add(new Rect(v[i].x, v[i].z, v[i + 2].x - v[i].x, v[i + 2].z - v[i].z));
            return list.ToArray();
        }
    }
}
