using System.Collections.Generic;
using System.Linq;
using FakeUnity;
using RageRoom;
using RageRoom.EditorTools;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>4.2.1: Photo Tour (8 fixed views as 1920 x 1080 PNGs) and F12 for a screenshot.</summary>
static partial class AG_Fixes
{
    [Test]
    static void AG08_PhotoTour_ShootsEightViewsInsideTheRoom_At1080p_AndPutsTheCameraBack()
    {
        Room.Build(play: false);
        Camera cam = Camera.main;
        T.Check(cam != null, "the room has a main camera");
        Vector3 before = cam.transform.position;
        Quaternion turned = cam.transform.rotation;

        var files = new Dictionary<string, byte[]>();
        int shot = PhotoTour.Shoot(cam, (name, png) => files[name] = png);

        T.Check(shot == 8 && files.Count == 8 && PhotoTour.Views.Length == 8, $"8 photos, each with its own name ({files.Count})");
        T.Check(files.Keys.All(n => n.EndsWith(".png")), "PNG files");
        foreach (byte[] png in files.Values)
        {
            T.Check(png.Length >= 16 && png[0] == 0x89 && png[1] == 0x50, "a PNG");
            T.Check(System.BitConverter.ToInt32(png, 8) == 1920 && System.BitConverter.ToInt32(png, 12) == 1080, "1920 x 1080");
        }
        T.Check(cam.Renders.Count == 8 && cam.Renders.All(r => (object)r.target != null && r.target.width == 1920 && r.target.height == 1080),
            "the camera drew each view into a 1920 x 1080 picture"); // (object): the picture is destroyed after the tour, so Unity-style == null is true
        foreach (var r in cam.Renders)
            T.Check(Mathf.Abs(r.position.x) < 6.9f && r.position.z > -4.95f && r.position.z < 4.85f && r.position.y > 0.2f && r.position.y < 2.9f,
                $"view at {r.position} is inside the room");
        T.Check(cam.Renders.Select(r => r.position).Distinct().Count() == 8, "8 different places");

        T.Check(cam.transform.position == before && Quaternion.Angle(cam.transform.rotation, turned) < 0.01f && cam.targetTexture == null && RenderTexture.active == null,
            "the camera is back where it was, drawing to the screen again");
    }

    [Test]
    static void AG09_F12_SavesAScreenshot_IntoThePhotoTourFolder()
    {
        Room.Build();
        T.Check(Sim.FindAll<PhotoKey>().Count == 1, "one F12 key handler in the room");
        Tap(Keyboard.current.f12Key);
        T.Check(ScreenCapture.Taken.Count == 1 && ScreenCapture.Taken[0].StartsWith("PhotoTour/") && ScreenCapture.Taken[0].EndsWith(".png"),
            "one screenshot, a PNG in PhotoTour/ (" + string.Join(",", ScreenCapture.Taken) + ")");
        Sim.Step();
        T.Check(ScreenCapture.Taken.Count == 1, "one per press, not one per frame");
    }
}

static partial class AG_Fixes
{
    [Test]
    static void AG10_AProjectStamped42_IsOfferedTheRebuildOnce_NamingWhat421Changes()
    {
        Sim.Reset();
        FakeProject.Reset();
        System.Type firstRun = typeof(TestRoomBuilder).Assembly.GetType("RageRoom.EditorTools.FirstRun");
        UnityEditor.EditorPrefs.SetString("RageRoom.RoomOffered:" + Application.dataPath, "4.2");
        FakeProject.DialogAnswer = false; // "Not now": only the words are under test
        T.CallStatic(firstRun, "Queue");
        UnityEditor.EditorApplication.CallbackFunction calls = UnityEditor.EditorApplication.delayCall;
        UnityEditor.EditorApplication.delayCall = null;
        calls?.Invoke();
        T.Check(FakeProject.Dialogs.Count >= 1 && FakeProject.Dialogs[0].Contains("Rage Room 4.3") && FakeProject.Dialogs[0].Contains("Brightness")
                && FakeProject.Dialogs[0].Contains("tabs") && FakeProject.Dialogs[0].Contains("Photo Tour"), "it says what 4.2.1 changes and offers the rebuild");
    }
}
