using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RageRoom.Build
{
    /// <summary>
    /// Writes the Xcode project for the iPhone into Builds/ios. A Mac (the GitHub workflow "iPhone app") turns that into
    /// the file Sideloadly installs. Needs "iOS Build Support" added to this Unity version in Unity Hub. Always a
    /// development build, so the on-screen speed and memory readout is there.
    /// </summary>
    public static class IosExport
    {
        const string Out = "Builds/ios";

        [MenuItem("Rage Room/Export iPhone Trial (menu only)", priority = 60)]
        public static void Trial() => Export(new[] { EditorBuildSettings.scenes.First(s => s.enabled).path });

        [MenuItem("Rage Room/Export iPhone Build", priority = 61)]
        public static void Full()
        {
            // A full build is a release, so it gets the next version. A failed one gives the number back.
            string version = PlayerSettings.bundleVersion, number = PlayerSettings.iOS.buildNumber;
            PlayerSettings.bundleVersion = ReleaseVersion.Next(version);
            PlayerSettings.iOS.buildNumber = ReleaseVersion.NextBuild(number);
            try
            {
                Export(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray());
            }
            catch
            {
                PlayerSettings.bundleVersion = version;
                PlayerSettings.iOS.buildNumber = number;
                throw;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[IosExport] release {PlayerSettings.bundleVersion} (build {PlayerSettings.iOS.buildNumber})");
        }

        static void Export(string[] scenes)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                throw new System.InvalidOperationException("Add 'iOS Build Support' to this Unity version in Unity Hub first.");
            // A component without a file of its own is saved as a stand-in script, and the phone crashes loading it.
            foreach (string scene in scenes)
                if (System.IO.File.ReadAllText(scene).Contains("--- !u!115 "))
                    throw new System.InvalidOperationException($"{scene} holds a stand-in script: give that component a file with its own name.");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Out,
                target = BuildTarget.iOS,
                options = BuildOptions.Development,
            });
            if (report.summary.result != BuildResult.Succeeded) throw new System.InvalidOperationException("The iPhone export failed: see the Console.");
            Debug.Log($"[IosExport] wrote {Out} with {scenes.Length} scene(s)");
        }
    }
}
