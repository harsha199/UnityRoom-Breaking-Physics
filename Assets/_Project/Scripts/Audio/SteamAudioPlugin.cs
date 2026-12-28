using System;
using System.Runtime.InteropServices;

namespace RageRoom
{
    /// <summary>
    /// The few calls Steam Audio's Unity plugin needs to place sounds on headphones: a context and its built-in head filter.
    /// Valve's own scripts are left out: they also start a thread and a simulation for echoes, which the game doesn't use.
    /// The binaries are in Assets/Plugins/SteamAudio, version 4.8.1.
    /// </summary>
    public sealed class SteamAudioPlugin : IHeadphonePlugin
    {
#if UNITY_IOS && !UNITY_EDITOR
        const string Core = "__Internal", Plugin = "__Internal";
#else
        const string Core = "phonon", Plugin = "audioplugin_phonon";
#endif
        const uint Version = (4u << 16) | (8u << 8) | 1u;

        [StructLayout(LayoutKind.Sequential)]
        struct ContextSettings { public uint version; public IntPtr log, allocate, free; public int simd, flags; }

        [StructLayout(LayoutKind.Sequential)]
        struct OutputFormat { public int sampleRate, frameSize; }

        [StructLayout(LayoutKind.Sequential)]
        struct HeadSettings { public int type; public IntPtr fileName, data; public int dataSize; public float volume; public int normalization; }

        [DllImport(Core)] static extern int iplContextCreate(ref ContextSettings settings, out IntPtr context);
        [DllImport(Core)] static extern void iplContextRelease(ref IntPtr context);
        [DllImport(Core)] static extern int iplHRTFCreate(IntPtr context, ref OutputFormat format, ref HeadSettings settings, out IntPtr head);
        [DllImport(Core)] static extern void iplHRTFRelease(ref IntPtr head);
        [DllImport(Plugin)] static extern void iplUnityInitialize(IntPtr context);
        [DllImport(Plugin)] static extern void iplUnitySetHRTF(IntPtr head);
        [DllImport(Plugin)] static extern void iplUnityTerminate();

        public bool Load(int sampleRate, int bufferSize, float volume)
        {
            IntPtr context = IntPtr.Zero, head = IntPtr.Zero;
            try
            {
                iplUnityTerminate(); // what an earlier format, or an earlier Play in the editor, left behind
                var settings = new ContextSettings { version = Version };
                if (iplContextCreate(ref settings, out context) != 0) return false;
                var format = new OutputFormat { sampleRate = sampleRate, frameSize = bufferSize };
                var ears = new HeadSettings { volume = volume };
                if (iplHRTFCreate(context, ref format, ref ears, out head) != 0) return false;
                iplUnityInitialize(context);
                iplUnitySetHRTF(head);
                return true;
            }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
            catch (BadImageFormatException) { return false; }
            finally
            {
                // The plugin holds its own references, so nothing is left to tidy up when the game ends.
                if (head != IntPtr.Zero) iplHRTFRelease(ref head);
                if (context != IntPtr.Zero) iplContextRelease(ref context);
            }
        }
    }
}
