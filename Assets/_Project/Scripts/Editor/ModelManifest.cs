using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>An item's <c>&lt;item&gt;.model.json</c> (version 1, written by the Blender content pipeline).</summary>
    [System.Serializable]
    internal sealed class ModelManifest
    {
        /// <summary>The project folder holding the manifest and its models (set when loaded, not part of the file).</summary>
        [System.NonSerialized] public string folder = "";

#pragma warning disable 0649 // filled by JsonUtility
        public int version;
        public string id = "";
        public string displayName = "";
        public string source = "";
        public string licence = "";
        /// <summary>breakable, weapon, fixture or throwable.</summary>
        public string kind = "";
        /// <summary>The material preset (Prefabs' Breakable profile), e.g. Glass, Wood_Heavy.</summary>
        public string material = "";
        /// <summary>The RealMaterial name, e.g. Glass, Oak, Steel.</summary>
        public string realMaterial = "";
        public float massKg;
        /// <summary>[lightest, heaviest] real example, kg.</summary>
        public float[] massRange = new float[0];
        public Vector3 boundsMin, boundsMax;
        public string bodyClass = "";
        public bool rolls;
        public float rollRadius;
        public float dragCd;
        public float dragArea;
        public bool flutters;
        /// <summary>Names of the collision hull objects in &lt;item&gt;.fbx.</summary>
        public string[] shell = new string[0];
        /// <summary>The fractured model's file name (breakables only).</summary>
        public string pieces = "";
        /// <summary>The break graph's file name (breakables only).</summary>
        public string graph = "";
        public string interior = "";
        /// <summary>none, wall, ceiling or hook.</summary>
        public string anchor = "";
        public int phoneTextureMax;
        /// <summary>
        /// Optional calibration of how strong its glue is (Breakable.strengthMultiplier; 0 or absent = 1). The glue model
        /// spreads a blow over the joints between pre-cut pieces, so a wide, thin plate cut into coarse pieces comes out
        /// stronger than real glass of that thickness, which fails by bending under a point load. Set from tests that
        /// pin real behaviour (Tests_AK_GlassFloor).
        /// </summary>
        public float strength;
        /// <summary>Optional: Breakable.crackArrest (0 or absent: cracks run right through).</summary>
        public float crackArrest;
        /// <summary>Optional: Breakable.breaksWholeAt (0 or absent: no such rule).</summary>
        public float breaksWholeAt;
        /// <summary>Optional: Breakable.breaksAfterBlows (0 or absent: no such rule).</summary>
        public int breaksAfterBlows;
        public Weapon weapon = new Weapon();
        /// <summary>A weapon's parts of different materials (head and handle), each an object in &lt;item&gt;.fbx.</summary>
        public MassPart[] massParts = new MassPart[0];
        /// <summary>4.1: how a soft item is made (cloth, pillow, rope, dented surface, hanging item). Empty kind: not soft.</summary>
        public Soft soft = new Soft();

        /// <summary>Optional: on wheels, how fast walking into it moves it, m/s (RealBody.wheeledSpeed; 0 or absent: it isn't on wheels).</summary>
        public float wheeledSpeed;
        /// <summary>Optional: a machine whose wheels turn together (GearTrain). No wheels: not a machine.</summary>
        public Machine machine = new Machine();

        /// <summary>A gear train. Directions and places are in the item's frame (Unity axes, metres).</summary>
        [System.Serializable]
        internal sealed class Machine
        {
            /// <summary>Degrees a second a knock gives the driving shaft for every m/s; and how many of them it loses every second.</summary>
            public float joltSpin, slowing;
            /// <summary>Radius of the road wheels fixed to the driving shaft, m (0: it doesn't run on them).</summary>
            public float roadWheelRadius;
            /// <summary>How fast it walks by itself on those wheels, m/s (0: it only rolls when pushed).</summary>
            public float walkSpeed;
            public Wheel[] wheels = new Wheel[0];
            public Swing[] swings = new Swing[0];
            /// <summary>Optional: it is a clock, and goes (RealClock).</summary>
            public Clock clock = new Clock();
        }

        /// <summary>
        /// A clock's hands: the wheels they are (a hand is never the first wheel, so 0 = not a clock) and where they pointed when
        /// they were modelled, in degrees clockwise from 12. Its pendulum: the swing it is, and how far it swings to each side.
        /// </summary>
        [System.Serializable]
        internal sealed class Clock
        {
            public int hour, minute, second, pendulum;
            public float hourAt, minuteAt, secondAt, swing;
        }

        /// <summary>A part that swings with a wheel (GearTrain.Swing): an object in &lt;item&gt;.fbx, and the pieces it becomes.</summary>
        [System.Serializable]
        internal sealed class Swing
        {
            public string part = "";
            public int[] pieces = new int[0];
            public Vector3 centre, axis;
            /// <summary>The wheel that swings it, and the swing earlier in the list that carries it (-1: none).</summary>
            public int drivenBy, carriedBy;
            /// <summary>Degrees from the modelled pose, at even steps through one turn of the wheel.</summary>
            public float[] angles = new float[0];
        }

        /// <summary>One wheel: an object in &lt;item&gt;.fbx, and the piece it becomes.</summary>
        [System.Serializable]
        internal sealed class Wheel
        {
            public string part = "";
            public int piece;
            public Vector3 centre, axis;
            public int teeth;
            /// <summary>The wheel that turns it, earlier in the list; -1 = it is on the driving shaft.</summary>
            public int drivenBy;
            public bool sameShaft;
            /// <summary>The machine stands on it.</summary>
            public bool onFloor;
        }

        [System.Serializable]
        internal sealed class MassPart
        {
            public string name = "";
            public string material = "";
            public Vector3 boundsMin, boundsMax;
        }

        /// <summary>How a weapon is held and where it hits, in the model's own space (+Y is its length).</summary>
        [System.Serializable]
        internal sealed class Weapon
        {
            public string group = "";
            public string kind = "";
            public Vector3 grip, sweetSpot;
            /// <summary>A blade's cutting edge: where it starts, where it ends, and the way it faces (spine to edge). Zero for a blunt weapon.</summary>
            public Vector3 edgeFrom, edgeTo, edgeDirection;
            public string thumbnail = "";

            /// <summary>The manifest gave this weapon an edge.</summary>
            internal bool HasEdge => edgeDirection.sqrMagnitude > 1e-6f && (edgeTo - edgeFrom).sqrMagnitude > 1e-6f;
        }

        /// <summary>
        /// A soft item (4.1). Cloth uses areal density, not the material table's: curtains 0.3 kg/m², sheets 0.15,
        /// towels 0.4, a pillow's shell 0.2. <c>hangPoint</c> is where a rope or chain holds a hanging item (local);
        /// <c>surfaceMesh</c> names the mesh that dents and slits on a <c>surface</c> item (a sofa seat, a mattress).
        /// </summary>
        [System.Serializable]
        internal sealed class Soft
        {
            public string kind = "";
            public Vector3 size;
            public float kgPerSquareMetre;
            public string fabric = "";
            public string stuffing = "";
            public Vector3 hangPoint;
            public string surfaceMesh = "";
        }
#pragma warning restore 0649

        internal static readonly string[] SoftKinds = { "cloth", "pillow", "rope", "surface", "hang" };
        internal static readonly string[] Stuffings = { "cotton", "feathers", "sand", "none" };

        public const int Version = 1;
        internal const string Breakable = "breakable", WeaponKind = "weapon", Fixture = "fixture", Throwable = "throwable";

        internal bool Breaks => kind == Breakable;
        internal bool IsMachine => machine != null && machine.wheels != null && machine.wheels.Length > 0;
        internal bool IsClock => IsMachine && machine.clock != null && machine.clock.hour > 0;
        internal bool HasSoft => soft != null && !string.IsNullOrEmpty(soft.kind);
        internal Vector3 Size => boundsMax - boundsMin;
        internal RealMaterial Real => System.Enum.TryParse(realMaterial, false, out RealMaterial r) ? r : RealMaterial.Porcelain;
        internal BodyClass Class => System.Enum.TryParse(bodyClass, false, out BodyClass c) ? c : BodyClass.Default;

        /// <summary>
        /// Reads and checks a manifest. Broken input gives an error message naming the problem, never an exception;
        /// <paramref name="m"/> is null then.
        /// </summary>
        internal static bool TryRead(string json, out ModelManifest m, out string error)
        {
            m = null;
            if (string.IsNullOrWhiteSpace(json)) { error = "the manifest is empty"; return false; }
            ModelManifest read;
            try { read = JsonUtility.FromJson<ModelManifest>(json); }
            catch (System.ArgumentException e) { error = "the manifest is not valid JSON (" + e.Message + ")"; return false; }
            error = read == null ? "the manifest is empty" : read.Problem();
            if (error != null) return false;
            m = read;
            return true;
        }

        string Problem()
        {
            if (version != Version) return $"version {version} (this kit reads version {Version})";
            if (string.IsNullOrEmpty(id)) return "it has no id";
            if (kind != Breakable && kind != WeaponKind && kind != Fixture && kind != Throwable) return $"unknown kind \"{kind}\"";
            if (string.IsNullOrEmpty(material)) return "it names no material preset";
            if (!System.Enum.TryParse(realMaterial, false, out RealMaterial _)) return $"unknown real material \"{realMaterial}\"";
            if (!System.Enum.TryParse(bodyClass, false, out BodyClass _)) return $"unknown body class \"{bodyClass}\"";
            if (massRange == null || massRange.Length != 2 || !(massRange[0] > 0f) || !(massRange[1] >= massRange[0]) || float.IsInfinity(massRange[1]))
                return "massRange must be [lightest, heaviest] in kg, both above 0";
            Vector3 size = Size;
            if (!(size.x > 0f && size.y > 0f && size.z > 0f)) return "boundsMax must be above boundsMin on every axis";
            if (!(dragCd >= 0f) || !(dragArea >= 0f) || !(rollRadius >= 0f)) return "drag and rolling values must not be negative";
            if (Breaks && (string.IsNullOrEmpty(pieces) || string.IsNullOrEmpty(graph))) return "a breakable needs its pieces and graph files";
            if (massParts != null)
                foreach (MassPart part in massParts)
                {
                    if (part == null || string.IsNullOrEmpty(part.name)) return "a mass part has no name";
                    if (!System.Enum.TryParse(part.material, false, out RealMaterial _)) return $"mass part {part.name}: unknown material \"{part.material}\"";
                }
            if (!(wheeledSpeed >= 0f)) return "wheeledSpeed must not be negative";
            if (IsMachine)
            {
                if (!Breaks) return "only a breakable can be a machine";
                if (!(machine.joltSpin >= 0f) || !(machine.slowing >= 0f) || !(machine.roadWheelRadius >= 0f) || !(machine.walkSpeed >= 0f)) return "the machine's values must not be negative";
                for (int i = 0; i < machine.wheels.Length; i++)
                {
                    Wheel w = machine.wheels[i];
                    if (w == null || string.IsNullOrEmpty(w.part)) return $"wheel {i} names no part";
                    if (!(w.axis.sqrMagnitude > 0.5f)) return $"wheel {i} ({w.part}) has no axis";
                    if (w.drivenBy >= i || w.drivenBy < -1) return $"wheel {i} ({w.part}) must be driven by one before it in the list, or -1";
                    if (w.drivenBy >= 0 && !w.sameShaft && (w.teeth <= 0 || machine.wheels[w.drivenBy].teeth <= 0))
                        return $"wheel {i} ({w.part}) meshes with {machine.wheels[w.drivenBy].part}, so both need teeth";
                }
                for (int i = 0; machine.swings != null && i < machine.swings.Length; i++)
                {
                    Swing s = machine.swings[i];
                    if (s == null || string.IsNullOrEmpty(s.part) || s.pieces == null || s.pieces.Length == 0) return $"swinging part {i} names no part or no pieces";
                    if (!(s.axis.sqrMagnitude > 0.5f) || s.angles == null || s.angles.Length < 2) return $"swinging part {i} ({s.part}) needs an axis and its angles";
                    if (s.drivenBy < 0 || s.drivenBy >= machine.wheels.Length) return $"swinging part {i} ({s.part}) must be swung by one of the wheels";
                    if (s.carriedBy >= i || s.carriedBy < -1) return $"swinging part {i} ({s.part}) must be carried by one before it in the list, or -1";
                }
                if (IsClock)
                {
                    Clock c = machine.clock;
                    int last = machine.wheels.Length - 1;
                    if (c.hour > last || c.minute < 1 || c.minute > last || c.second < 1 || c.second > last) return "a clock's hands must be among its wheels, after the first";
                    if (machine.swings == null || c.pendulum < 0 || c.pendulum >= machine.swings.Length) return "a clock's pendulum must be one of its swinging parts";
                }
                if (machine.walkSpeed > 0f && !System.Array.Exists(machine.wheels, w => w.onFloor)) return "a machine that walks by itself needs wheels on the floor";
            }
            if (HasSoft)
            {
                if (System.Array.IndexOf(SoftKinds, soft.kind) < 0)
                    return $"unknown soft kind \"{soft.kind}\" (one of {string.Join(", ", SoftKinds)})";
                if (System.Array.IndexOf(Stuffings, soft.stuffing) < 0)
                    return $"unknown stuffing \"{soft.stuffing}\" (one of {string.Join(", ", Stuffings)})";
                if (!(soft.kgPerSquareMetre >= 0f)) return "soft kgPerSquareMetre must not be negative";
            }
            return null;
        }
    }
}
