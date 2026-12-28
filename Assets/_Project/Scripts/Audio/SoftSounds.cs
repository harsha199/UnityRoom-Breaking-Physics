using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The sounds of the soft things (spec §6.9, Part 2), played through <see cref="ImpactAudio"/> from the
    /// <see cref="SoftSoundBank"/> in Resources (or one set with <see cref="Bank"/>). A blade's tear arrives tick by tick
    /// (<see cref="ClothThreads.Ripped"/>); the pieces of one cut are added up and play as one rip, sized by the whole tear,
    /// once the cloth has been quiet for <see cref="RipMergeSeconds"/>.
    /// </summary>
    public static class SoftSounds
    {
        /// <summary>The bank's name in a Resources folder.</summary>
        public const string ResourceName = "SoftSounds";

        /// <summary>A tear shorter than this (m) is a short rip; from <see cref="LongFrom"/> it is a long one.</summary>
        public const float ShortBelow = 0.15f;
        public const float LongFrom = 0.5f;

        /// <summary>A tear this long (m) rips at full volume; a tiny one at about a third.</summary>
        public const float RipLoudAt = 1f;

        /// <summary>Tear ticks closer together than this (s, game time) are one rip.</summary>
        public const float RipMergeSeconds = 0.05f;

        /// <summary>Tear ticks further apart than this (m) are separate rips.</summary>
        public const float RipMergeDistance = 0.6f;

        /// <summary>Sand pouring at this rate (kg/s) is at full volume.</summary>
        public const float FullPourKgPerSecond = 1f;

        /// <summary>Blows of these impulses (N·s) are at full volume.</summary>
        public const float ThumpLoudImpulse = 10f, ClankLoudImpulse = 3f, CrackLoudImpulse = 4f;

        /// <summary>A cloth swishes when its fastest point rises past this speed (m/s), at most once per <see cref="SwishSpacing"/> s.</summary>
        public const float SwishSpeed = 3f;
        public const float SwishSpacing = 0.5f;

        static SoftSoundBank s_bank;
        static bool s_looked;

        /// <summary>The recordings: the bank in Resources unless one was set here.</summary>
        public static SoftSoundBank Bank
        {
            get
            {
                if (s_bank == null && !s_looked)
                {
                    s_looked = true;
                    s_bank = Resources.Load<SoftSoundBank>(ResourceName);
                }
                return s_bank;
            }
            set { s_bank = value; s_looked = true; }
        }

        static readonly Dictionary<object, int> s_pours = new Dictionary<object, int>();
        static readonly System.Action<Vector3, float> s_onRipped = OnRipped;
        static bool s_pending;
        static Vector3 s_pendingAt, s_lastAt;
        static float s_pendingLength, s_lastRipTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForPlaySession()
        {
            s_bank = null;
            s_looked = false;
            s_pours.Clear();
            s_pending = false;
        }

        /// <summary>Listens to blade tears (the cloth world calls this when it starts). Safe to call more than once.</summary>
        internal static void Listen()
        {
            ClothThreads.Ripped -= s_onRipped;
            ClothThreads.Ripped += s_onRipped;
        }

        internal static void StopListening()
        {
            ClothThreads.Ripped -= s_onRipped;
            s_pending = false;
        }

        static void OnRipped(Vector3 at, float length)
        {
            float now = Time.time;
            if (s_pending && (now - s_lastRipTime > RipMergeSeconds || (at - s_lastAt).sqrMagnitude > RipMergeDistance * RipMergeDistance))
                FlushRip();
            if (!s_pending)
            {
                s_pending = true;
                s_pendingAt = at;
                s_pendingLength = 0f;
            }
            s_pendingLength += length;
            s_lastAt = at;
            s_lastRipTime = now;
        }

        /// <summary>Plays a tear that has gone quiet. The cloth world calls this every frame with the game time.</summary>
        internal static void Tick(float now)
        {
            if (s_pending && now - s_lastRipTime > RipMergeSeconds) FlushRip();
        }

        static void FlushRip()
        {
            s_pending = false;
            Rip(s_pendingAt, s_pendingLength);
        }

        /// <summary>The rip of a tear this long (m): short under 0.15 m, medium under 0.5 m, long from there; longer is louder.</summary>
        public static void Rip(Vector3 at, float tearLength)
        {
            SoftSoundBank bank = Bank;
            if (bank == null || tearLength <= 0f) return;
            SoundSet set = tearLength < ShortBelow ? bank.ripShort : tearLength < LongFrom ? bank.ripMedium : bank.ripLong;
            ImpactAudio.Play(set, at, Mathf.Clamp01(0.35f + 0.65f * tearLength / RipLoudAt));
        }

        /// <summary>A blow to something padded (a mattress, a cushion, the punching bag).</summary>
        public static void Thump(Vector3 at, float impulse, float mass)
        {
            SoftSoundBank bank = Bank;
            if (bank == null) return;
            float weight = Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(mass / 10f)); // a heavy bag answers a little fuller
            ImpactAudio.Play(bank.thump, at, SoundChoice.Volume(impulse, ThumpLoudImpulse) * weight);
        }

        /// <summary>Stuffing bursting out: amount 0 to 1.</summary>
        public static void Puff(Vector3 at, float amount01)
        {
            SoftSoundBank bank = Bank;
            if (bank != null && amount01 > 0f) ImpactAudio.Play(bank.puff, at, Mathf.Clamp01(amount01));
        }

        /// <summary>Cloth whipping through the air at this speed (m/s).</summary>
        public static void Swish(Vector3 at, float speed)
        {
            SoftSoundBank bank = Bank;
            if (bank != null && speed > 1f) ImpactAudio.Play(bank.swish, at, Mathf.Clamp01((speed - 1f) / 7f));
        }

        /// <summary>A rope creaking under a load: a loop for the owner (update or release it through ImpactAudio). -1 if none.</summary>
        public static int CreakLoop(object owner, Vector3 at)
        {
            SoftSoundBank bank = Bank;
            return bank != null ? ImpactAudio.RequestLoop(owner, bank.creak, at, 0.6f, 1f) : -1;
        }

        /// <summary>A chain struck or yanked.</summary>
        public static void Clank(Vector3 at, float impulse)
        {
            SoftSoundBank bank = Bank;
            if (bank != null) ImpactAudio.Play(bank.clank, at, SoundChoice.Volume(impulse, ClankLoudImpulse));
        }

        /// <summary>Candy spilling: louder for more sweets.</summary>
        public static void Rattle(Vector3 at, int count)
        {
            SoftSoundBank bank = Bank;
            if (bank != null && count > 0) ImpactAudio.Play(bank.rattle, at, Mathf.Clamp01(0.3f + 0.05f * count));
        }

        /// <summary>
        /// Sand pouring at this rate (kg/s), called while it flows: the owner's loop follows the flow, and at 0 kg/s it is
        /// released. Returns the loop's handle, or -1 when silent.
        /// </summary>
        public static int PourLoop(object owner, Vector3 at, float kgPerSecond)
        {
            if (owner == null) return -1;
            SoftSoundBank bank = Bank;
            if (bank == null || kgPerSecond <= 0f)
            {
                if (s_pours.TryGetValue(owner, out int old))
                {
                    ImpactAudio.ReleaseLoop(old);
                    s_pours.Remove(owner);
                }
                return -1;
            }
            float volume = Mathf.Sqrt(Mathf.Clamp01(kgPerSecond / FullPourKgPerSecond)); // sounds even as the flow doubles
            int handle = ImpactAudio.RequestLoop(owner, bank.pour, at, volume, 1f);
            if (handle < 0) return -1;
            ImpactAudio.UpdateLoop(handle, at, volume, 1f);
            s_pours[owner] = handle;
            return handle;
        }

        /// <summary>Papier-mâché cracking (the piñata).</summary>
        public static void Crack(Vector3 at, float impulse)
        {
            SoftSoundBank bank = Bank;
            if (bank != null) ImpactAudio.Play(bank.crack, at, SoundChoice.Volume(impulse, CrackLoudImpulse));
        }
    }
}
