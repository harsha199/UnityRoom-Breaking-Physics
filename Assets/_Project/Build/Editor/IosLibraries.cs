using UnityEditor;
using UnityEditor.Callbacks;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

namespace RageRoom.Build
{
    /// <summary>Steam Audio's iPhone library unpacks data with zlib, which is part of iOS but must be named in the Xcode project.</summary>
    public static class IosLibraries
    {
        [PostProcessBuild]
        public static void AddZlib(BuildTarget target, string path)
        {
#if UNITY_IOS
            if (target != BuildTarget.iOS) return;
            string file = PBXProject.GetPBXProjectPath(path);
            var project = new PBXProject();
            project.ReadFromFile(file);
            project.AddBuildProperty(project.GetUnityFrameworkTargetGuid(), "OTHER_LDFLAGS", "-lz");
            project.WriteToFile(file);
#endif
        }
    }
}
