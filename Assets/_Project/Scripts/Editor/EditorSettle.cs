using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Lets a stack settle in the editor before the room is saved (spec §6.13, "stacks that stand"): the physics engine is
    /// stepped by hand for a couple of seconds, so every plate, glass and coupe comes to rest in the poses PhysX itself
    /// finds, and those poses are what the scene keeps. They start asleep, so nothing creeps before it is hit.
    /// </summary>
    public static class EditorSettle
    {
        /// <summary>The step: finer than the game's, so a tower of 30 glasses settles without a tremble.</summary>
        public const float Step = 1f / 120f;

        /// <summary>
        /// Settles every body under <paramref name="root"/> for <paramref name="seconds"/> of simulated time, then writes
        /// their poses back to the scene and puts them to sleep. Every other body in the same room (everything under the
        /// topmost parent) is held still meanwhile, and the physics mode is put back as it was. Returns the bodies settled.
        /// </summary>
        public static int Settle(GameObject root, float seconds = 2f)
            => root == null ? 0 : Settle(root.GetComponentsInChildren<Rigidbody>(true), root.transform.root, seconds);

        /// <summary>The same for a set of things (plates standing on different shelves, say) that don't share a parent.</summary>
        public static int Settle(IEnumerable<GameObject> things, float seconds = 2f)
        {
            var bodies = new List<Rigidbody>();
            Transform room = null;
            foreach (GameObject thing in things)
            {
                if (thing == null) continue;
                room = room != null ? room : thing.transform.root;
                foreach (Rigidbody body in thing.GetComponentsInChildren<Rigidbody>(true)) if (!bodies.Contains(body)) bodies.Add(body);
            }
            return room == null ? 0 : Settle(bodies.ToArray(), room, seconds);
        }

        static int Settle(Rigidbody[] bodies, Transform room, float seconds)
        {
            if (bodies.Length == 0) return 0;

            // Everything else in the room is an obstacle for now, not a mover: frozen, then let go as it was.
            var held = new List<(Rigidbody body, bool wasKinematic)>();
            var mine = new HashSet<Rigidbody>(bodies);
            foreach (Rigidbody other in room.GetComponentsInChildren<Rigidbody>(true))
            {
                if (mine.Contains(other)) continue;
                held.Add((other, other.isKinematic));
                other.isKinematic = true;
            }

            // The solver accuracy and friction a body gets at Play (RealBody.Awake), so the stack settles as it will stand.
            foreach (Rigidbody body in bodies)
            {
                var real = body.GetComponent<RealBody>();
                BodyAccuracy.Apply(body, real != null ? real.bodyClass : BodyClass.Default);
            }

            SimulationMode mode = Physics.simulationMode;
            Physics.simulationMode = SimulationMode.Script;
            try
            {
                Physics.SyncTransforms(); // the poses the builder just set, to the physics scene
                int steps = Mathf.Max(1, Mathf.RoundToInt(seconds / Step));
                for (int i = 0; i < steps; i++) Physics.Simulate(Step);
                Physics.SyncTransforms();
            }
            finally
            {
                Physics.simulationMode = mode;
                foreach ((Rigidbody body, bool wasKinematic) in held) body.isKinematic = wasKinematic;
            }

            foreach (Rigidbody body in bodies)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                PrefabUtility.RecordPrefabInstancePropertyModifications(body.transform);
                var real = body.GetComponent<RealBody>();
                if (real == null) continue;
                real.startAsleep = true; // asleep until something touches it
                PrefabUtility.RecordPrefabInstancePropertyModifications(real);
            }
            return bodies.Length;
        }
    }
}
