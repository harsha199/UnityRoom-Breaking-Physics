using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace RageRoom
{
    /// <summary>What a line of the sound log is about. New ones go at the end.</summary>
    public enum SoundEvent { Session, Room, Output, Sliders, Sound, Dropped, Loop, Swing, Hit, Break, Landed, NeverFell, Vibration, Shake, Calm, Level }

    /// <summary>One line of the sound log. What 'id', 'a', 'b' and 'c' mean depends on the kind: see <see cref="SoundLog.Legend"/>.</summary>
    public struct SoundEntry
    {
        public SoundEvent kind;
        public int frame;
        public float time; // real seconds since the start
        public string name, weapon, material, floor, note;
        public Vector3 position;
        public float distance, loudness;
        public int voice, busy, id;
        public float a, b, c;
    }

    /// <summary>
    /// Writes down every sound next to the swings, hits, breaks, landings, vibration and shake it belongs to, because a test
    /// agent can't hear. Development builds and the editor only: in a release build the calls to it are not even compiled.
    /// It only looks. Lines go into a fixed block of memory and to a file when the app pauses or quits or the room changes, so
    /// writing never disturbs what is measured. <see cref="SoundCheck"/> reads the file and says what passed.
    /// </summary>
    public static class SoundLog
    {
        const string InEditor = "UNITY_EDITOR", InDevelopment = "DEVELOPMENT_BUILD";

        /// <summary>Lines kept between two writes: some ten minutes of breaking things.</summary>
        internal const int Capacity = 16384;
        const int FilesKept = 20;

        /// <summary>A sound this near (m) the thing last named, in the same frame, is that thing's.</summary>
        const float SameThing = 0.5f;

        internal const string Columns = "kind,frame,time,name,weapon,material,floor,x,y,z,distance,loudness,voice,busy,id,a,b,c,note";

        internal const string Legend =
            "# Sound log. time = real seconds, frame = Unity's frame number. weapon = the one in hand.\n" +
            "# Sound: a = volume set, b = pitch, c = 1 if placed round the head on headphones; busy = voices in use. Dropped: note = why.\n" +
            "# Loop: a rolling, flying or spraying sound starts. Sliders: a = effects, b = ambience (0..1).\n" +
            "# Swing: loudness = loudest whoosh, a = top tip speed (m/s), b = ms from top speed to loudest, c = longest frame (ms), voice = frames before a blow stopped it; note = the whoosh in the frame before a blow that stopped it > in that frame > in the next.\n" +
            "# Hit: loudness = strength, a = impulse (N s). Break: id = number, a = big pieces promised a sound. Landed, NeverFell: id = that break; a = 1 if heard.\n" +
            "# Output: a = sounds that had stopped, b = still silent, c = 1 if headphone sound is on, id = samples in a buffer, voice = buffers, distance = ms in one.\n" +
            "# Calm: loudness = volume, a = how deep (0..1), b = filter (Hz), c = how hard you play (0..1), voice = sounds playing, id = 1 when no fade between two is going on.\n" +
            "# Level: loudness = what comes out (dB), measured: 'hit' = the loudest moment after a hit (id = its frame), 'calm' = nothing but the background.\n";

        /// <summary>Where the files go. Null = the app's own folder; the editor uses Logs/Sound in the project.</summary>
        internal static string Folder;

        /// <summary>The last check in one line, for the readout. Empty until the first.</summary>
        public static string Verdict { get; private set; } = "";

        /// <summary>The whole report of the last check.</summary>
        public static string Report { get; private set; } = "";

        /// <summary>The file of this play session.</summary>
        public static string Path { get; private set; } = "";

        public static bool On => s_ring != null;

        static SoundEntry[] s_ring; // null = off
        static long s_written, s_saved, s_lost;
        static readonly Dictionary<Object, string> s_names = new Dictionary<Object, string>();
        static string[] s_materials;

        static string s_weapon = "";
        static string s_material, s_floor; // of the thing last named,
        static Vector3 s_where;            // here,
        static int s_aboutFrame = -1;      // in this frame

        struct SwingSoFar
        {
            public bool going, struck;
            public string weapon;
            public Vector3 tip;
            public float topSpeed, topTime, loudest, loudTime, longest, now;
            public float before, after, next; // a blow that stopped it: the frame before, its own and the one after
            public int cutFrame, frames; // frames before that blow
        }

        static SwingSoFar s_swing;
        static float s_effects, s_ambience;
        internal static int LastHitFrame { get; private set; } = -1;
        internal static float LastHitTime { get; private set; } = float.NegativeInfinity;

        /// <summary>Lines so far, and those lost because the memory was full before they were written.</summary>
        internal static long Count => s_written;
        internal static long Lost => s_lost;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Restart()
        {
            s_ring = Debug.isDebugBuild ? s_ring ?? new SoundEntry[Capacity] : null;
            s_written = s_saved = s_lost = 0;
            s_names.Clear();
            s_weapon = Path = Verdict = Report = "";
            s_aboutFrame = LastHitFrame = -1;
            LastHitTime = float.NegativeInfinity;
            s_swing = default;
            s_effects = s_ambience = -1f;
            if (s_ring == null || s_materials != null) return;
            var materials = (RealMaterial[])System.Enum.GetValues(typeof(RealMaterial));
            s_materials = new string[materials.Length];
            for (int i = 0; i < materials.Length; i++) s_materials[(int)materials[i]] = materials[i].ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void EnsureExists()
        {
            if (!On || SoundLogKeeper.Exists || !Application.isPlaying) return;
            var go = new GameObject("[Sound Log]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<SoundLogKeeper>();
        }

        // ---- what the game tells it ----

        /// <summary>The weapon now in hand.</summary>
        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Holding(string weapon) => s_weapon = weapon ?? "";

        /// <summary>The sounds that come now, here, are of this item (or of the scenery 'touched' if there is none).</summary>
        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void About(Breakable item, Collider touched, Vector3 point)
        {
            if (!On) return;
            string other = touched != null && SoundSurface.Of(touched).TryMaterial(point, out RealMaterial of) ? s_materials[(int)of] : null;
            if (item == null) { Name(other, null, point); return; }
            string own = item.TryMaterial(point, out RealMaterial made) ? s_materials[(int)made] : null;
            bool itself = touched != null && ReferenceEquals(Breakable.Of(touched), item);
            Name(own, itself ? null : other, point);
        }

        /// <summary>The same for a piece of an item landing on something.</summary>
        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void AboutPiece(Breakable item, int piece, Collider on, Vector3 point)
        {
            if (!On) return;
            string own = item != null && item.TryMaterial(piece, out RealMaterial made) ? s_materials[(int)made] : null;
            Name(own, on != null && SoundSurface.Of(on).TryMaterial(point, out RealMaterial floor) ? s_materials[(int)floor] : null, point);
        }

        static void Name(string material, string floor, Vector3 point)
        {
            s_material = material;
            s_floor = floor;
            s_where = point;
            s_aboutFrame = Time.frameCount;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Sound(AudioSource source, float distance, float loudness, int voice, int busy, bool clink, bool promised, bool took)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Sound, source.transform.position);
            e.name = NameOf(source.clip);
            e.distance = distance;
            e.loudness = loudness;
            e.voice = voice;
            e.busy = busy;
            e.a = source.volume;
            e.b = source.pitch;
            e.c = source.spatialize ? 1f : 0f;
            e.note = promised ? took ? "big piece, took a voice" : "big piece" : clink ? took ? "clink, took a voice" : "clink" : took ? "took a voice" : null;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Dropped(SoundSet set, Vector3 position, float distance, float loudness, string why, bool promised)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Dropped, position);
            e.name = NameOf(set.clips[0]);
            e.distance = distance;
            e.loudness = loudness;
            e.id = promised ? 1 : 0;
            e.note = why;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Loop(AudioSource source, float volume, int voice)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Loop, source.transform.position);
            e.name = NameOf(source.clip);
            e.loudness = volume;
            e.voice = voice;
            e.b = source.pitch;
            e.c = source.spatialize ? 1f : 0f;
        }

        /// <summary>A sound of the menus: it has no place.</summary>
        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Menu(AudioSource source)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Sound, Vector3.zero);
            e.name = NameOf(source.clip);
            e.loudness = e.a = source.volume;
            e.b = source.pitch;
            e.note = "menu";
        }

        /// <summary>
        /// A frame of a swing, after the sound was set. The tip's speed is measured here again, on its own, and the loudness is
        /// read back from what is playing (<see cref="ImpactAudio.SwingHeard"/>): so the check doesn't believe the thing it checks.
        /// </summary>
        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Air(Vector3 tip, bool striking)
        {
            if (!On) return;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime, heard = ImpactAudio.SwingHeard;
            float speed = s_swing.going && dt > 0f ? (tip - s_swing.tip).magnitude / dt : 0f;
            s_swing.going = true;
            s_swing.tip = tip;
            s_swing.now = heard;
            if (s_swing.cutFrame == Time.frameCount) s_swing.after = heard;
            else if (s_swing.cutFrame == Time.frameCount - 1) s_swing.next = heard;
            if (striking && !s_swing.struck)
            {
                s_swing.struck = true;
                s_swing.weapon = s_weapon;
            }
            if (!s_swing.struck) return; // winding up
            s_swing.longest = Mathf.Max(s_swing.longest, dt);
            if (s_swing.cutFrame == 0) s_swing.frames++;
            // In the frame of a blow that stops it, it came the last part of its way.
            if ((striking || s_swing.cutFrame == Time.frameCount) && speed > s_swing.topSpeed && speed < 80f)
            {
                s_swing.topSpeed = speed;
                s_swing.topTime = now - dt * 0.5f; // it is the speed of the way since the last frame
            }
            if (heard > s_swing.loudest)
            {
                s_swing.loudest = heard;
                s_swing.loudTime = now;
            }
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void AirEnds()
        {
            if (On && s_swing.struck && s_swing.topSpeed > 0f)
            {
                ref SoundEntry e = ref Next(SoundEvent.Swing, s_swing.tip);
                e.weapon = s_swing.weapon;
                e.time = s_swing.topTime;
                e.loudness = s_swing.loudest;
                e.a = s_swing.topSpeed;
                e.b = (s_swing.loudTime - s_swing.topTime) * 1000f;
                e.c = s_swing.longest * 1000f;
                e.voice = s_swing.frames;
                e.note = s_swing.cutFrame > 0 ? Number(s_swing.before) + ">" + Number(s_swing.after) + ">" + Number(s_swing.next) : null; // after the swing: a string more or less doesn't matter
            }
            s_swing = default;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Hit(in MeleeHit hit, bool thrown)
        {
            if (!On) return;
            if (hit.blocked && !thrown && s_swing.struck && s_swing.cutFrame == 0)
            {
                s_swing.before = s_swing.now;
                s_swing.cutFrame = Time.frameCount;
            }
            About(hit.breakable, hit.collider, hit.point);
            LastHitFrame = Time.frameCount;
            LastHitTime = Time.unscaledTime;
            ref SoundEntry e = ref Next(SoundEvent.Hit, hit.point);
            e.name = hit.breakable != null ? hit.breakable.itemId : null;
            e.loudness = hit.strength;
            e.a = hit.impulse;
            e.note = thrown ? "thrown" : hit.cut ? "cut" : hit.chopped ? "chopped" : hit.broke ? "broke" : hit.blocked ? "stopped" : null;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Broke(int number, Breakable item, BreakKind kind, Vector3 point, int promised)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Break, point);
            e.name = item.itemId;
            e.id = number;
            e.a = promised;
            e.note = kind == BreakKind.Shatter ? "shatter" : kind == BreakKind.Split ? "split" : kind == BreakKind.Chip ? "chip" : "crack";
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Landed(int number, bool heard, Vector3 point)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Landed, point);
            e.id = number;
            e.a = heard ? 1f : 0f;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void NeverFell(int number)
        {
            if (On) Next(SoundEvent.NeverFell, Vector3.zero).id = number;
        }

        /// <summary>A hit asked for a vibration. 'late' is why it doesn't start now, or null.</summary>
        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Vibration(float strength, string late)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Vibration, Vector3.zero);
            e.loudness = strength;
            e.note = late;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Shake(float amount)
        {
            if (On && amount > 0f) Next(SoundEvent.Shake, Vector3.zero).loudness = amount;
        }

        [Conditional(InEditor), Conditional(InDevelopment)]
        internal static void Output(in OutputReport output, string line, string why, int stopped, int silent)
        {
            if (!On) return;
            ref SoundEntry e = ref Next(SoundEvent.Output, Vector3.zero);
            AudioSettings.GetDSPBufferSize(out int samples, out int buffers);
            e.name = why;
            e.note = line;
            e.id = samples;
            e.voice = buffers;
            e.distance = samples * 1000f / Mathf.Max(1, output.sampleRate);
            e.a = stopped;
            e.b = silent;
            e.c = HeadphoneSound.On ? 1f : 0f;
        }

        // ---- what the keeper adds ----

        internal static void Room(string scene, int number)
        {
            ref SoundEntry e = ref Next(SoundEvent.Room, Vector3.zero);
            e.name = scene;
            e.id = number;
        }

        internal static void CalmNow()
        {
            float effects = VolumeBus.Gain(VolumeKind.Effects), ambience = VolumeBus.Gain(VolumeKind.Ambience);
            if (effects != s_effects || ambience != s_ambience)
            {
                ref SoundEntry s = ref Next(SoundEvent.Sliders, Vector3.zero);
                s.a = s_effects = effects;
                s.b = s_ambience = ambience;
            }
            if (!CalmSound.Look(out CalmSound.State now)) return;
            ref SoundEntry e = ref Next(SoundEvent.Calm, Vector3.zero);
            e.name = now.name;
            e.loudness = now.volume;
            e.voice = now.playing;
            e.id = now.settled ? 1 : 0;
            e.a = CalmSound.Depth;
            e.b = now.cutoff;
            e.c = PlayIntensity.Now;
        }

        internal static void Measured(string what, float decibels, int hitFrame)
        {
            ref SoundEntry e = ref Next(SoundEvent.Level, Vector3.zero);
            e.name = what;
            e.loudness = decibels;
            e.id = hitFrame;
        }

        // ---- the memory and the file ----

        static ref SoundEntry Next(SoundEvent kind, Vector3 position)
        {
            if (s_written - s_saved >= Capacity) { s_saved++; s_lost++; } // the oldest makes room
            ref SoundEntry e = ref s_ring[s_written++ % Capacity];
            bool about = s_aboutFrame == Time.frameCount && (position - s_where).sqrMagnitude <= SameThing * SameThing;
            e = new SoundEntry
            {
                kind = kind, frame = Time.frameCount, time = Time.unscaledTime, weapon = s_weapon, position = position,
                material = about ? s_material : null, floor = about ? s_floor : null, voice = -1,
            };
            return ref e;
        }

        // Asking Unity for a name makes a new string each time: each is asked for once.
        static string NameOf(Object asset)
        {
            if (asset == null) return null;
            if (!s_names.TryGetValue(asset, out string name)) s_names[asset] = name = asset.name;
            return name;
        }

        /// <summary>The lines not yet written, oldest first.</summary>
        internal static List<SoundEntry> Unsaved()
        {
            var list = new List<SoundEntry>();
            for (long i = s_saved; i < s_written; i++) list.Add(s_ring[i % Capacity]);
            return list;
        }

        internal static bool HalfFull => s_written - s_saved > Capacity / 2;

        /// <summary>Adds what is new to the file. It must never harm the game: a full disk is a warning.</summary>
        public static void Save()
        {
            if (!On || s_written == s_saved) return;
            try
            {
                var text = new StringBuilder((int)(s_written - s_saved) * 100);
                if (Path.Length == 0)
                {
                    string folder = Folder ?? System.IO.Path.Combine(Application.persistentDataPath, "SoundLogs");
                    Directory.CreateDirectory(folder);
                    DeleteOld(folder);
                    Path = System.IO.Path.Combine(folder, "sound-" + System.DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture) + ".csv");
                    text.Append(Legend).Append(Columns).Append('\n');
                }
                if (s_lost > 0) text.Append("# lost ").Append(s_lost).Append('\n');
                for (long i = s_saved; i < s_written; i++) Append(text, s_ring[i % Capacity]);
                File.AppendAllText(Path, text.ToString());
                s_saved = s_written;
            }
            catch (System.Exception e) when (e is IOException || e is System.UnauthorizedAccessException)
            {
                Debug.LogWarning("[Sound log] not written: " + e.Message);
            }
        }

        /// <summary>Writes, reads the whole file back and checks it. The report goes next to the file and into Unity's log.</summary>
        public static void SaveAndCheck()
        {
            Save();
            if (Path.Length == 0 || !File.Exists(Path)) return;
            CheckFile(Path);
        }

        /// <summary>Checks a file written before.</summary>
        public static string CheckFile(string file)
        {
            SoundCheck.Result result = SoundCheck.Run(Read(file, out long lost), lost);
            Verdict = result.Line;
            Report = result.ToString();
            File.WriteAllText(System.IO.Path.ChangeExtension(file, ".txt"), Report);
            Debug.Log("[Sound check] " + file + "\n" + Report);
            return Report;
        }

        static void DeleteOld(string folder)
        {
            string[] files = Directory.GetFiles(folder, "sound-*.csv");
            System.Array.Sort(files, System.StringComparer.Ordinal); // the date is in the name
            for (int i = 0; i <= files.Length - FilesKept; i++)
            {
                File.Delete(files[i]);
                File.Delete(System.IO.Path.ChangeExtension(files[i], ".txt"));
            }
        }

        static string Number(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);
        static string Clean(string text) => string.IsNullOrEmpty(text) ? "" : text.Replace(',', ';').Replace('\n', ' ').Replace('\r', ' ');

        static void Append(StringBuilder text, in SoundEntry e)
        {
            text.Append(e.kind.ToString()).Append(',').Append(e.frame).Append(',').Append(Number(e.time)).Append(',')
                .Append(Clean(e.name)).Append(',').Append(Clean(e.weapon)).Append(',').Append(e.material).Append(',').Append(e.floor).Append(',')
                .Append(Number(e.position.x)).Append(',').Append(Number(e.position.y)).Append(',').Append(Number(e.position.z)).Append(',')
                .Append(Number(e.distance)).Append(',').Append(Number(e.loudness)).Append(',').Append(e.voice).Append(',').Append(e.busy).Append(',').Append(e.id).Append(',')
                .Append(Number(e.a)).Append(',').Append(Number(e.b)).Append(',').Append(Number(e.c)).Append(',').Append(Clean(e.note)).Append('\n');
        }

        internal static List<SoundEntry> Read(string file, out long lost)
        {
            lost = 0;
            var list = new List<SoundEntry>();
            foreach (string line in File.ReadLines(file))
            {
                if (line.StartsWith("# lost ")) long.TryParse(line.Substring(7), out lost);
                string[] p = line.Split(',');
                if (line.StartsWith("#") || p.Length != 19 || !System.Enum.TryParse(p[0], out SoundEvent kind)) continue; // the legend, or a line cut short
                list.Add(new SoundEntry
                {
                    kind = kind, frame = (int)Value(p[1]), time = Value(p[2]), name = p[3], weapon = p[4], material = p[5], floor = p[6],
                    position = new Vector3(Value(p[7]), Value(p[8]), Value(p[9])), distance = Value(p[10]), loudness = Value(p[11]),
                    voice = (int)Value(p[12]), busy = (int)Value(p[13]), id = (int)Value(p[14]), a = Value(p[15]), b = Value(p[16]), c = Value(p[17]), note = p[18],
                });
            }
            return list;
        }

        static float Value(string text) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;
    }

    /// <summary>
    /// Goes with the sound log through every room: looks at the calm sound twice a second, measures what comes out after a hit
    /// and when only the background plays, and writes the file when the app pauses or quits or the room changes.
    /// </summary>
    [AddComponentMenu("")] // created automatically
    [DefaultExecutionOrder(1000)] // after everything that plays
    [DisallowMultipleComponent]
    public sealed class SoundLogKeeper : MonoBehaviour
    {
        const float Often = 0.5f, AfterHit = 0.25f, QuietFor = 1.5f;

        static SoundLogKeeper s_instance;
        internal static bool Exists => s_instance != null;

        readonly float[] _block = new float[1024];
        float _next, _loudest, _quietSince;
        int _hit = -1, _rooms;

        void Awake() => s_instance = this;
        void OnDestroy() { if (s_instance == this) s_instance = null; }
        void OnEnable() => SceneManager.activeSceneChanged += OnRoom;
        void OnDisable() => SceneManager.activeSceneChanged -= OnRoom;
        void Start() { if (_rooms == 0) Enter(SceneManager.GetActiveScene().name); }

        void OnRoom(Scene from, Scene to)
        {
            SoundLog.Save(); // a room is loading: nothing to disturb
            Enter(to.name);
        }

        void Enter(string scene) => SoundLog.Room(scene, ++_rooms);

        void OnApplicationPause(bool paused) { if (paused) SoundLog.SaveAndCheck(); }
        void OnApplicationQuit() => SoundLog.SaveAndCheck();

        void LateUpdate()
        {
            if (!SoundLog.On) return;
            float now = Time.unscaledTime;
            AfterAHit(now);
            ImpactAudio effects = ImpactAudio.Existing;
            if ((effects != null && effects.ActiveVoices > 0) || MenuState.AnyOpen) _quietSince = now;
            if (now < _next) return;
            _next = now + Often;
            SoundLog.CalmNow();
            if (now - _quietSince > QuietFor && CalmSound.Look(out CalmSound.State calm) && calm.settled) Tell("calm", Loudness(), -1);
            if (MenuState.AnyOpen && SoundLog.HalfFull) SoundLog.Save();
        }

        void AfterAHit(float now)
        {
            if (_hit >= 0 && (now - SoundLog.LastHitTime > AfterHit || SoundLog.LastHitFrame != _hit))
            {
                Tell("hit", _loudest, _hit);
                _hit = -1;
            }
            if (now - SoundLog.LastHitTime > AfterHit) return;
            if (_hit < 0) { _hit = SoundLog.LastHitFrame; _loudest = 0f; }
            _loudest = Mathf.Max(_loudest, Loudness());
        }

        static void Tell(string what, float power, int frame)
        {
            if (power > 0f) SoundLog.Measured(what, 10f * Mathf.Log10(power), frame); // 0 = no sound card, or Unity is muted
        }

        /// <summary>The power of what is coming out now, both ears together, over the last 1024 samples (about 20 ms).</summary>
        float Loudness()
        {
            float sum = 0f;
            for (int ear = 0; ear < 2; ear++)
            {
                AudioListener.GetOutputData(_block, ear);
                for (int i = 0; i < _block.Length; i++) sum += _block[i] * _block[i];
            }
            return sum / (2 * _block.Length);
        }
    }
}
