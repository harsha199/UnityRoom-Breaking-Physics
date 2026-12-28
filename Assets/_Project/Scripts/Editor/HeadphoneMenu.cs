using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Trying headphone sound on the computer. A PC doesn't tell the game that headphones are plugged in, so a menu switch says
    /// so. The check plays noise from four sides, with and without the head filter, and writes how loud each ear is: that tells
    /// an agent that can't hear whether Steam Audio works, and by how much <see cref="HeadphoneSound.Volume"/> is off.
    /// </summary>
    public static class HeadphoneMenu
    {
        const string Pretend = "Rage Room/Sound/Headphones In Play Mode", Check = "Rage Room/Sound/Check Headphone Sound (in Play Mode)";
        const string Key = "RageRoom.PretendHeadphones";
        const float Settle = 0.4f, Listen = 1f;

        static readonly (string name, Vector3 at)[] Sides =
            { ("ahead", Vector3.forward), ("right", Vector3.right), ("behind", Vector3.back), ("left", Vector3.left) };

        static readonly float[] s_block = new float[1024];
        static AudioSource s_noise;
        static int s_step;
        static double s_from, s_left, s_right;
        static int s_blocks;
        static string s_report;

        [InitializeOnLoadMethod]
        static void Remember() => DeskRoute.Headphones = EditorPrefs.GetBool(Key, false);

        [MenuItem(Pretend, priority = 80)]
        static void Toggle()
        {
            DeskRoute.Headphones = !DeskRoute.Headphones;
            EditorPrefs.SetBool(Key, DeskRoute.Headphones);
        }

        [MenuItem(Pretend, true)]
        static bool ShowTick()
        {
            Menu.SetChecked(Pretend, DeskRoute.Headphones);
            return true;
        }

        [MenuItem(Check, true)]
        static bool CanCheck() => Application.isPlaying && HeadphoneSound.On && s_noise == null;

        [MenuItem(Check, priority = 81)]
        static void StartCheck()
        {
            var clip = AudioClip.Create("noise", 48000, 1, 48000, false);
            var samples = new float[48000];
            var random = new System.Random(1);
            for (int i = 0; i < samples.Length; i++) samples[i] = (float)random.NextDouble() * 0.4f - 0.2f;
            clip.SetData(samples, 0);
            s_noise = new GameObject("[Headphone Check]").AddComponent<AudioSource>();
            s_noise.clip = clip;
            s_noise.loop = true;
            s_noise.spatialBlend = 1f;
            s_noise.dopplerLevel = 0f;
            s_noise.minDistance = 5f; // no distance in the numbers
            s_noise.reverbZoneMix = 0f;
            s_step = -1;
            s_report = "";
            EditorApplication.update += Step;
            Next();
        }

        static void Next()
        {
            s_step++;
            s_noise.Stop();
            s_noise.spatialize = s_step % 2 == 1;
            s_noise.Play();
            s_left = s_right = 0;
            s_blocks = 0;
            s_from = EditorApplication.timeSinceStartup;
        }

        static void Step()
        {
            Camera camera = Camera.main;
            if (s_noise == null || camera == null) { End(); return; }
            s_noise.transform.position = camera.transform.TransformPoint(Sides[s_step / 2].at * 2f);
            double time = EditorApplication.timeSinceStartup - s_from;
            if (time < Settle) return;
            s_left += Power(0);
            s_right += Power(1);
            s_blocks++;
            if (time < Settle + Listen) return;
            s_report += $"\n{Sides[s_step / 2].name,-6} {(s_noise.spatialize ? "headphones" : "plain     ")}  left {Db(s_left):F1} dB, right {Db(s_right):F1} dB, both {Db(s_left + s_right):F1} dB";
            if (s_step + 1 < Sides.Length * 2) { Next(); return; }
            Debug.Log("[Headphone check] stand still in a quiet room for this. 'both' should be about equal with and without:" + s_report);
            End();
        }

        static double Power(int ear)
        {
            AudioListener.GetOutputData(s_block, ear);
            double sum = 0;
            foreach (float x in s_block) sum += x * x;
            return sum / s_block.Length;
        }

        static double Db(double power) => 10 * System.Math.Log10(power / System.Math.Max(1, s_blocks) + 1e-12);

        static void End()
        {
            EditorApplication.update -= Step;
            if (s_noise != null) Object.Destroy(s_noise.gameObject);
            s_noise = null;
        }
    }
}
