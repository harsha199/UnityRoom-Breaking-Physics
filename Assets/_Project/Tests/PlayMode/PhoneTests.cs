using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace RageRoom.PlayTests
{
    /// <summary>What only shows up on the phone: saved scripts that crash it, and touch.</summary>
    public class PhoneTests
    {
        [Test]
        public void EveryComponentSavedInAScene_HasAFileWithItsOwnName()
        {
            var files = Directory.GetFiles(Application.dataPath, "*.cs", SearchOption.AllDirectories)
                .Select(Path.GetFileNameWithoutExtension).ToHashSet();
            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string scene = SceneUtility.GetScenePathByBuildIndex(i);
                string text = File.ReadAllText(scene);
                Assert.IsFalse(text.Contains("--- !u!115 "), scene + " holds a stand-in script");
                foreach (Match m in Regex.Matches(text, @"m_EditorClassIdentifier: RageRoom[\w.]*::(?:\w+\.)*(\w+)"))
                    Assert.IsTrue(files.Contains(m.Groups[1].Value), $"{scene}: {m.Groups[1].Value} has no file of its own");
            }
        }

        [UnityTest]
        public IEnumerator TouchStillWorks_AfterTheInputSystemClearsItsStateAtStart()
        {
            // what happens on a phone: something switches touch on, then the Input System clears its state
            EnhancedTouchSupport.Enable();
            typeof(EnhancedTouchSupport).Assembly.GetType("UnityEngine.InputSystem.EnhancedTouch.Touch")
                .GetMethod("InitializeGlobalTouchState", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            TouchSetup.Apply();
            Touchscreen screen = InputSystem.AddDevice<Touchscreen>(); // an error in a callback fails the test
            yield return null;
            Assert.IsTrue(EnhancedTouchSupport.enabled);
            Assert.Greater(UnityEngine.InputSystem.EnhancedTouch.Touch.fingers.Count, 0, "the screen has fingers");
            InputSystem.RemoveDevice(screen);
        }

        [UnityTest]
        public IEnumerator ADragOnTheLeftWalks_AndOnTheRightLooks([Values("RageRoom_Test", "WoodenRoom")] string room)
        {
            var background = InputSystem.settings.backgroundBehavior;
            var routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            SceneManager.LoadScene(room);
            yield return new WaitForSeconds(1.5f);
            Touchscreen screen = InputSystem.AddDevice<Touchscreen>();
            yield return null;
            var player = Object.FindFirstObjectByType<PlayerController>();
            Vector3 from = player.transform.position;
            Quaternion facing = player.viewCamera.transform.rotation;

            Vector2 left = new Vector2(Screen.width * 0.3f, Screen.height * 0.5f), right = new Vector2(Screen.width * 0.7f, Screen.height * 0.5f);
            Touch(screen, 1, TouchPhase.Began, left);
            Touch(screen, 2, TouchPhase.Began, right);
            yield return null;
            for (int i = 1; i <= 30; i++)
            {
                Touch(screen, 1, TouchPhase.Moved, left + new Vector2(0f, Screen.height * 0.2f));
                Touch(screen, 2, TouchPhase.Moved, right + new Vector2(i * 4f, 0f));
                yield return null;
            }
            float walked = Vector3.Distance(from, player.transform.position), turned = Quaternion.Angle(facing, player.viewCamera.transform.rotation);
            Touch(screen, 1, TouchPhase.Ended, left);
            Touch(screen, 2, TouchPhase.Ended, right);
            yield return null;
            InputSystem.RemoveDevice(screen);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            Debug.Log($"TOUCH {room}: walked {walked:F2} m, turned {turned:F0} degrees");
            Assert.Greater(walked, 0.2f, "the left thumb walks");
            Assert.Greater(turned, 5f, "the right thumb looks");
        }

        static void Touch(Touchscreen screen, int id, TouchPhase phase, Vector2 at)
            => InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = at });
    }
}
