// Stand-in for Unity's manual physics stepping (Physics.simulationMode, Physics.Simulate, Physics.SyncTransforms). The fake
// has no solver, so Simulate moves nothing: it only records how much simulated time was asked for, which is what a test of
// "the room's stacks were settled" can see offline. In Unity the same calls really step PhysX in the editor.
#pragma warning disable CS1591
using System;
using FakeUnity;

namespace UnityEngine
{
    public enum SimulationMode { FixedUpdate = 0, Update = 1, Script = 2 }

    public partial class Physics
    {
        public static SimulationMode simulationMode { get; set; } = SimulationMode.FixedUpdate;

        /// <summary>Steps the simulation by 'step' seconds. Does nothing outside Script mode (Unity logs a warning and returns void).</summary>
        public static void Simulate(float step)
        {
            if (simulationMode != SimulationMode.Script) return;
            if (step <= 0f) throw new ArgumentException("the step must be above 0", nameof(step));
            SimulateCalls++;
            SimulatedSeconds += step;
            FakeUnity.Sim.SimulateStep();
        }

        public static void SyncTransforms() { SyncCalls++; }

        /// <summary>Test hooks: how many steps were taken by hand, their total length, and how often transforms were synced.</summary>
        public static int SimulateCalls { get; private set; }
        public static float SimulatedSeconds { get; private set; }
        public static int SyncCalls { get; private set; }

        internal static void ResetSimulation()
        {
            simulationMode = SimulationMode.FixedUpdate; SimulateCalls = 0; SimulatedSeconds = 0f; SyncCalls = 0;
        }
    }
}
