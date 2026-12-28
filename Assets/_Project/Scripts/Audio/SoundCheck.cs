using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Reads a sound log (<see cref="SoundLog"/>) and says what passed: the "done when" of the sound plan's phases 1, 3, 4 and 5.
    /// What was not played in that session is "not tried", never "passed". Used by the editor menu, at the end of every play
    /// session in a development build, and on the phone, where the readout shows the result.
    /// </summary>
    public static class SoundCheck
    {
        /// <summary>The brief: the loudest moment of a swing at most this long from its top speed (ms).</summary>
        internal const float InSync = 30f;
        /// <summary>A game slower than this (ms a frame) can't be in sync: such a swing is left out, and counted.</summary>
        internal const float SlowFrame = 34f;
        /// <summary>
        /// A blow that stops the weapon cuts the whoosh. In the frame of the blow the weapon still came part of the way: at most
        /// this share of the swing's loudest, or softer than the frame before (a swing stopped in its first two frames has nothing
        /// to compare with). In the next frame it is as good as gone.
        /// </summary>
        internal const float CutTo = 0.35f, GoneAt = 0.1f;
        /// <summary>A second hit on a thing this soon (s) after the first is under the first one's sound: things are heard once in 60 to 80 ms.</summary>
        internal const float OneBlow = 0.085f;
        /// <summary>Hits softer than this (strength) need not sound or be felt.</summary>
        internal const float Felt = 0.1f;
        /// <summary>The effects' voices: 18 one-shots, 6 loops and 2 for the swing.</summary>
        internal const int Voices = 26;
        internal const float Farthest = 30f;
        /// <summary>The calm sound under the hits (dB), and its fades (s).</summary>
        internal const float Under = 12f, FastestFade = 4f;

        public enum Outcome { Passed, Failed, NotTried }

        public struct Line
        {
            public string name, detail;
            public Outcome outcome;
        }

        public sealed class Result
        {
            public readonly List<Line> lines = new List<Line>();
            public readonly List<string> about = new List<string>();

            public int Count(Outcome outcome)
            {
                int n = 0;
                foreach (Line line in lines) if (line.outcome == outcome) n++;
                return n;
            }

            public Line this[string start] => lines.Find(l => l.name.StartsWith(start, System.StringComparison.Ordinal));

            /// <summary>The result in one line, with the names of what failed.</summary>
            public string Line
            {
                get
                {
                    var text = new StringBuilder("sound check: ").Append(Count(Outcome.Passed)).Append(" passed, ").Append(Count(Outcome.Failed)).Append(" failed, ").Append(Count(Outcome.NotTried)).Append(" not tried");
                    foreach (Line line in lines) if (line.outcome == Outcome.Failed) text.Append("; FAILED ").Append(line.name);
                    return text.ToString();
                }
            }

            public override string ToString()
            {
                var text = new StringBuilder(Line).Append('\n');
                foreach (Line line in lines)
                    text.Append(line.outcome == Outcome.Passed ? "PASS       " : line.outcome == Outcome.Failed ? "FAIL       " : "NOT TRIED  ").Append(line.name).Append(". ").Append(line.detail).Append('\n');
                foreach (string line in about) text.Append(line).Append('\n');
                return text.ToString();
            }
        }

        /// <summary>Counts what was right and keeps the first few that were not, with their time, to look them up in the file.</summary>
        sealed class Tally
        {
            public int good, bad, leftOut;
            readonly StringBuilder _first = new StringBuilder();

            public void Add(bool right, float time, string what)
            {
                if (right) { good++; return; }
                if (++bad <= 5) _first.Append(" [").Append(time.ToString("F2")).Append(" s: ").Append(what).Append(']');
            }

            public Line As(string name, string detail) => new Line
            {
                name = name, outcome = bad > 0 ? Outcome.Failed : good > 0 ? Outcome.Passed : Outcome.NotTried,
                detail = good + bad == 0 ? detail : good + " of " + (good + bad) + detail + _first,
            };
        }

        public static Result Run(List<SoundEntry> log, long lost = 0)
        {
            var result = new Result();
            Swings(log, result);
            Hits(log, result);
            Landings(log, result);
            VoicesAndPlaces(log, result);
            Outputs(log, result);
            Calm(log, result);
            Levels(log, result);
            Tell(log, lost, result);
            return result;
        }

        // Phase 1
        static void Swings(List<SoundEntry> log, Result result)
        {
            Tally sync = new Tally(), cut = new Tally();
            float worst = 0f, buffer = 0f, queued = 0f;
            int early = 0;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Output) { buffer = e.distance; queued = e.distance * Mathf.Max(0, e.voice - 1); }
                if (e.kind != SoundEvent.Swing) continue;
                if (e.c > SlowFrame) sync.leftOut++;
                else
                {
                    // Set in this frame, it is mixed with the next buffer.
                    float late = e.b + buffer;
                    if (Mathf.Abs(late) > Mathf.Abs(worst)) worst = late;
                    sync.Add(Mathf.Abs(late) <= InSync, e.time, e.weapon + " " + late.ToString("F0") + " ms");
                }
                string[] stop = (e.note ?? "").Split('>');
                if (stop.Length != 3) continue;
                float before = Number(stop[0]), after = Number(stop[1]), next = Number(stop[2]);
                if (e.voice < 2) early++;
                cut.Add((e.voice < 2 || after <= CutTo * e.loudness || after <= before) && next <= GoneAt * e.loudness, e.time, e.weapon + " " + before.ToString("F2") + ", " + after.ToString("F2") + ", " + next.ToString("F2"));
            }
            string slow = sync.leftOut > 0 ? $"; {sync.leftOut} left out, the game ran below 30 frames a second" : "";
            result.lines.Add(sync.As("1a Whoosh loudest within 30 ms of top speed", sync.good + sync.bad == 0 ? "No swings" + slow
                : $" swings, furthest {worst:F0} ms{slow}. The device's queue adds about {queued:F0} ms to every sound alike"));
            result.lines.Add(cut.As("1b A blow that stops the weapon cuts the whoosh", cut.good + cut.bad == 0 ? "No swing was stopped" : $" stopped swings: softer in the frame of the blow, gone in the next ({early} were stopped at once: only the next frame counts)"));
        }

        // Phase 3: hit, sound, vibration and shake in the same frame
        static void Hits(List<SoundEntry> log, Result result)
        {
            var sounds = new HashSet<int>();
            var vibrations = new Dictionary<int, string>();
            var shakes = new HashSet<int>();
            var muted = new HashSet<int>();
            foreach (SoundEntry e in log)
            {
                if ((e.kind == SoundEvent.Sound && e.note != "menu") || e.kind == SoundEvent.Loop) sounds.Add(e.frame);
                else if (e.kind == SoundEvent.Vibration) vibrations[e.frame] = e.note;
                else if (e.kind == SoundEvent.Shake) shakes.Add(e.frame);
                else if (e.kind == SoundEvent.Dropped && e.note == "slider at 0") muted.Add(e.frame);
            }
            Tally heard = new Tally(), felt = new Tally();
            int under = 0, late = 0, off = 0, brushed = 0;
            float lastHeard = float.NegativeInfinity;
            int lastFrame = -1;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Sound && e.note != "menu") lastHeard = e.time;
                if (e.kind != SoundEvent.Hit || muted.Contains(e.frame)) continue;
                if (e.loudness < Felt) { brushed++; continue; }
                bool now = sounds.Contains(e.frame), justBefore = !now && e.time - lastHeard <= OneBlow;
                if (justBefore) under++;
                string what = e.weapon + " on " + (string.IsNullOrEmpty(e.name) ? string.IsNullOrEmpty(e.material) ? "something" : e.material : e.name) + (e.note == "thrown" ? " (thrown)" : "");
                heard.Add(now || justBefore, e.time, what);
                if (e.frame == lastFrame) continue; // felt once a frame
                lastFrame = e.frame;
                bool vibrates = vibrations.TryGetValue(e.frame, out string why), shaken = e.note == "thrown" || shakes.Contains(e.frame);
                if (!string.IsNullOrEmpty(why)) { if (why.StartsWith("waits")) late++; else off++; }
                felt.Add(vibrates && shaken && now | justBefore, e.time, what + (vibrates ? "" : ", no vibration") + (shaken ? "" : ", no shake"));
            }
            result.lines.Add(heard.As("3a Every hit sounds in the frame it lands", heard.good + heard.bad == 0 ? "No hits" : $" hits{(under > 0 ? $", {under} of them under the sound of the hit just before" : "")}{(brushed > 0 ? $"; {brushed} more only brushed past" : "")}"));
            result.lines.Add(felt.As("3b Sound, vibration and shake start together", felt.good + felt.bad == 0 ? "No hits"
                : $" hits{(late > 0 ? $"; {late} vibrations waited for the one before" : "")}{(off > 0 ? $"; {off} times vibration was off, or nothing here can vibrate" : "")}"));
        }

        // Phase 3: the biggest pieces of every break are heard landing
        static void Landings(List<SoundEntry> log, Result result)
        {
            var breaks = new Dictionary<int, SoundEntry>();
            var left = new Dictionary<int, int>();
            var landed = new Tally();
            int never = 0;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Break && e.a > 0f) { breaks[e.id] = e; left[e.id] = (int)e.a; }
                if (e.kind != SoundEvent.Landed && e.kind != SoundEvent.NeverFell) continue;
                if (left.TryGetValue(e.id, out int more)) left[e.id] = more - 1;
                if (e.kind == SoundEvent.NeverFell) { never++; continue; }
                breaks.TryGetValue(e.id, out SoundEntry of);
                landed.Add(e.a > 0f, e.time, $"a piece of {of.name}, break {e.id}{Why(log, e.frame)}");
            }
            int lying = 0, all = 0;
            foreach (int more in left.Values)
            {
                lying += Mathf.Max(0, more);
                if (more <= 0) all++;
            }
            result.lines.Add(landed.As("3c The biggest pieces of every break are heard landing", landed.good + landed.bad == 0 ? "No big piece came down"
                : $" big pieces from {breaks.Count} breaks, {all} of them complete; {lying} never came down while the log ran (they lie on something), {never} were cleared away first"));
        }

        static string Why(List<SoundEntry> log, int frame)
        {
            foreach (SoundEntry e in log) if (e.kind == SoundEvent.Dropped && e.frame == frame && e.id == 1) return ", " + e.note;
            return "";
        }

        // Phase 3 and 4: the voices, and a place for every sound
        static void VoicesAndPlaces(List<SoundEntry> log, Result result)
        {
            Tally voices = new Tally(), places = new Tally(), around = new Tally();
            int most = 0;
            bool headphones = false, known = false;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Output) { headphones = e.c > 0f; known = true; }
                if (e.kind != SoundEvent.Sound || e.note == "menu") continue;
                most = Mathf.Max(most, e.busy);
                voices.Add(e.busy <= Voices, e.time, e.busy + " voices");
                places.Add(e.distance <= Farthest && !float.IsNaN(e.position.x), e.time, e.name + " " + e.distance.ToString("F0") + " m away");
                bool clink = e.note != null && e.note.StartsWith("clink");
                if (known && headphones) around.Add(e.c > 0f != clink, e.time, e.name);
            }
            result.lines.Add(voices.As("3d Never more than 26 voices for effects", voices.good + voices.bad == 0 ? "No sounds" : $" sounds, at most {most} at once"));
            result.lines.Add(places.As("4a Every world sound has a place", places.good + places.bad == 0 ? "No sounds" : " sounds"));
            result.lines.Add(around.As("4b On headphones, sounds are placed round the head", around.good + around.bad == 0 ? "No headphones (or the pretended ones were off)" : " sounds (small clinks only left and right)"));
        }

        static void Outputs(List<SoundEntry> log, Result result)
        {
            var kept = new Tally();
            int stopped = 0;
            foreach (SoundEntry e in log)
            {
                if (e.kind != SoundEvent.Output || e.name == "start") continue;
                stopped += (int)e.a;
                kept.Add(e.b <= 0f, e.time, e.b + " sounds lost");
            }
            result.lines.Add(kept.As("4c Nothing is lost when the output changes", kept.good + kept.bad == 0 ? "The output did not change" : $" changes; {stopped} sounds had stopped and went on"));
        }

        // Phase 5
        static void Calm(List<SoundEntry> log, Result result)
        {
            Tally follows = new Tally(), fades = new Tally(), one = new Tally();
            float ambience = 0f, loudest = 0f, deepest = 0f, fastest = 0f;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Sliders) ambience = e.b;
                if (e.kind == SoundEvent.Calm && ambience > 0f) loudest = Mathf.Max(loudest, e.loudness / ambience);
            }
            ambience = 0f;
            bool has = false;
            SoundEntry last = default;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Sliders) { ambience = e.b; has = false; } // moving a slider is no fade of ours
                if (e.kind == SoundEvent.Output) has = false;
                if (e.kind != SoundEvent.Calm || ambience <= 0f || loudest <= 0f) continue;
                float level = e.loudness / ambience, step = e.time - last.time;
                if (has && step > 0f)
                {
                    float before = last.loudness / ambience, slope = Mathf.Abs(level - before) / loudest / step;
                    fastest = Mathf.Max(fastest, slope);
                    // An even-power fade is steepest where it is softest: pi / 2 of its average.
                    fades.Add(slope <= Mathf.PI * 0.5f / FastestFade * 1.05f, e.time, $"{e.name} {before / loudest:P0} to {level / loudest:P0} in {step:F1} s");
                    if (e.id == 1 && last.id == 1 && e.name == last.name && e.voice > 0 && Mathf.Abs(e.a - last.a) > 0.01f)
                    {
                        bool deeper = e.a > last.a;
                        deepest = Mathf.Max(deepest, e.a);
                        follows.Add(deeper ? level <= before * 1.005f && e.b <= last.b * 1.005f : level >= before * 0.995f && e.b >= last.b * 0.995f, e.time,
                            $"{e.name}: {(deeper ? "harder play" : "calmer play")}, volume {before:F3} to {level:F3}, filter {last.b:F0} to {e.b:F0} Hz");
                    }
                }
                if (e.id == 1) one.Add(e.voice <= 1, e.time, e.voice + " at once");
                last = e;
                has = true;
            }
            if (deepest < 0.4f && follows.bad == 0) follows.good = 0; // hardly played hard
            result.lines.Add(follows.As("5a Hard play makes the calm sound softer and deeper, never louder", follows.good + follows.bad == 0 ? $"You never played hard for long enough (it went {deepest:P0} of the way)"
                : $" looks, {deepest:P0} of the way at most"));
            result.lines.Add(fades.As("5b Every change of the calm sound is slow", fades.good + fades.bad == 0 ? "No calm sound" : $" looks, never faster than a fade of {(fastest > 0f ? Mathf.PI * 0.5f / fastest : 99f):F1} s"));
            result.lines.Add(one.As("5c One calm sound at a time", one.good + one.bad == 0 ? "No calm sound" : " looks"));
        }

        static void Levels(List<SoundEntry> log, Result result)
        {
            const string name = "5d The calm sound stays 12 dB under the hits";
            var hits = new List<float>();
            var strong = new HashSet<int>();
            float calm = float.NegativeInfinity;
            bool standard = false;
            foreach (SoundEntry e in log)
            {
                if (e.kind == SoundEvent.Sliders) standard = e.a > 0f && e.b <= e.a * GameSettings.DefaultAmbienceVolume * 1.01f;
                if (e.kind == SoundEvent.Hit && e.loudness >= HitStrength.SolidFrom) strong.Add(e.frame);
                if (e.kind != SoundEvent.Level || !standard) continue;
                if (e.name == "calm") calm = Mathf.Max(calm, e.loudness);
                else if (strong.Contains(e.id)) hits.Add(e.loudness);
            }
            if (hits.Count < 5 || float.IsNegativeInfinity(calm))
            {
                result.lines.Add(new Line { name = name, outcome = Outcome.NotTried, detail = $"{hits.Count} solid hits measured (5 needed), the background {(float.IsNegativeInfinity(calm) ? "not" : "")} measured. Needs the sliders as they come, sound that is not muted, and a few seconds of standing still" });
                return;
            }
            hits.Sort();
            float middle = hits[hits.Count / 2];
            result.lines.Add(new Line
            {
                name = name, outcome = middle - calm >= Under ? Outcome.Passed : Outcome.Failed,
                detail = $"The middle one of {hits.Count} solid hits is {middle - calm:F0} dB over the loudest moment of background alone ({middle:F0} and {calm:F0} dB, measured at the output)",
            });
        }

        // What the session covered: a pass says nothing about what was not played.
        static void Tell(List<SoundEntry> log, long lost, Result result)
        {
            SortedSet<string> rooms = new SortedSet<string>(), weapons = new SortedSet<string>(), materials = new SortedSet<string>(), floors = new SortedSet<string>(), calm = new SortedSet<string>();
            int sounds = 0, dropped = 0, clinks = 0, hits = 0, breaks = 0, swings = 0;
            float first = float.PositiveInfinity, last = 0f;
            string output = "";
            foreach (SoundEntry e in log)
            {
                first = Mathf.Min(first, e.time);
                last = Mathf.Max(last, e.time);
                switch (e.kind)
                {
                    case SoundEvent.Room: Add(rooms, e.name); break;
                    case SoundEvent.Sound: sounds++; if (e.note != "big piece") break; Add(floors, e.floor); break;
                    case SoundEvent.Dropped: if (e.note == "too many clinks") clinks++; else dropped++; break;
                    case SoundEvent.Hit: hits++; Add(weapons, e.weapon); Add(materials, e.material); break;
                    case SoundEvent.Loop: if (!string.IsNullOrEmpty(e.weapon) && e.name.StartsWith(e.weapon, System.StringComparison.Ordinal)) Add(weapons, e.weapon); break; // the spray
                    case SoundEvent.Break: breaks++; break;
                    case SoundEvent.Swing: swings++; break;
                    case SoundEvent.Calm: Add(calm, e.name); break;
                    case SoundEvent.Output: output = e.note; break;
                }
            }
            result.about.Add($"Time: {Mathf.Max(0f, last - first):F0} s. Rooms: {Join(rooms)}");
            result.about.Add($"{swings} swings, {hits} hits, {breaks} breaks, {sounds} sounds played, {clinks} clinks over the limit, {dropped} other sounds left out as too soft, too far or under louder ones");
            result.about.Add($"Weapons that hit or sprayed ({weapons.Count} of 18): {Join(weapons)}");
            result.about.Add($"Materials hit ({materials.Count}): {Join(materials)}");
            result.about.Add($"Big pieces landed on: {Join(floors)}");
            result.about.Add($"Calm sounds: {Join(calm)}");
            result.about.Add("Last output: " + output);
            if (lost > 0) result.about.Add($"{lost} lines were lost: the session was too long without a pause");
        }

        static void Add(SortedSet<string> set, string name) { if (!string.IsNullOrEmpty(name)) set.Add(name); }
        static string Join(SortedSet<string> set) => set.Count > 0 ? string.Join(", ", set) : "none";
        static float Number(string text) => float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value) ? value : 0f;
    }
}
