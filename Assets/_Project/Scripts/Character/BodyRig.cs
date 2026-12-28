using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The player's skeleton as numbers. Each bone has its own turn, written in the model's axes as if the bone were still in
    /// its resting place, and is carried along by the bones above it. So nothing depends on which way a model's bones happen to
    /// point. Work out a pose with <see cref="own"/> and <see cref="Solve()"/>, then <see cref="Apply"/> it to the model once.
    /// </summary>
    public sealed class BodyRig
    {
        public readonly string[] names;
        public readonly int[] parent;
        /// <summary>Where each joint is at rest, in the model's space.</summary>
        public readonly Vector3[] rest;
        /// <summary>Each bone's own turn about its joint.</summary>
        public readonly Quaternion[] own;
        /// <summary>The turn it ends up with, with those of the bones above it; and where its joint is.</summary>
        public readonly Quaternion[] turn;
        public readonly Vector3[] at;
        /// <summary>How far the hips are moved from their resting place.</summary>
        public Vector3 shift;

        readonly Transform _root;
        readonly Transform[] _bones;
        readonly Quaternion[] _restTurn;
        readonly Quaternion[] _fromParent; // the resting turn of what each bone hangs on, undone

        BodyRig(Transform root, string[] names, int[] parent, Vector3[] rest, Transform[] bones, Quaternion[] restTurn, Quaternion[] fromParent)
        {
            _root = root;
            this.names = names;
            this.parent = parent;
            this.rest = rest;
            _bones = bones;
            _restTurn = restTurn;
            _fromParent = fromParent;
            own = new Quaternion[names.Length];
            turn = new Quaternion[names.Length];
            at = new Vector3[names.Length];
            Rest();
            Solve();
        }

        public int Count => names.Length;

        /// <summary>Reads the skeleton of a model that stands as it was made. Null if a bone of the file is missing.</summary>
        public static BodyRig Read(Transform root, BodyFacts facts)
        {
            if (root == null || facts == null) return null;
            var found = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (!found.ContainsKey(t.name)) found[t.name] = t;
            int n = facts.bones.Length;
            var names = new string[n];
            var parent = new int[n];
            var rest = new Vector3[n];
            var bones = new Transform[n];
            var turns = new Quaternion[n];
            var fromParent = new Quaternion[n];
            Quaternion toModel = Quaternion.Inverse(root.rotation);
            for (int i = 0; i < n; i++)
            {
                BodyFacts.Bone b = facts.bones[i];
                if (!found.TryGetValue(b.name, out bones[i])) return null;
                names[i] = b.name;
                parent[i] = -1;
                for (int j = 0; j < i; j++) if (names[j] == b.parent) parent[i] = j;
                if (parent[i] < 0 && !string.IsNullOrEmpty(b.parent)) return null; // a bone before the one it hangs on
                rest[i] = root.InverseTransformPoint(bones[i].position);
                turns[i] = toModel * bones[i].rotation;
                fromParent[i] = Quaternion.Inverse(toModel * bones[i].parent.rotation);
            }
            return new BodyRig(root, names, parent, rest, bones, turns, fromParent);
        }

        public int Index(string name)
        {
            for (int i = 0; i < names.Length; i++) if (names[i] == name) return i;
            return -1;
        }

        public Transform BoneOf(int i) => _bones[i];

        /// <summary>Every bone back to its resting turn.</summary>
        public void Rest()
        {
            shift = Vector3.zero;
            for (int i = 0; i < own.Length; i++) own[i] = Quaternion.identity;
        }

        /// <summary>Works out the turns and places of every bone.</summary>
        public void Solve()
        {
            for (int i = 0; i < own.Length; i++) SolveOne(i);
        }

        /// <summary>One bone; the ones above it must be up to date.</summary>
        public void SolveOne(int i)
        {
            int p = parent[i];
            if (p < 0)
            {
                turn[i] = own[i];
                at[i] = rest[i] + shift;
                return;
            }
            turn[i] = turn[p] * own[i];
            at[i] = at[p] + turn[p] * (rest[i] - rest[p]);
        }

        /// <summary>Sets a bone's own turn so that it ends up with this one.</summary>
        public void TurnTo(int i, Quaternion wanted)
        {
            own[i] = parent[i] < 0 ? wanted : Quaternion.Inverse(turn[parent[i]]) * wanted;
            turn[i] = wanted;
        }

        /// <summary>Where a point fixed to a bone at rest is now.</summary>
        public Vector3 PointOn(int bone, Vector3 restPoint) => at[bone] + turn[bone] * (restPoint - rest[bone]);

        /// <summary>Puts the pose on the model.</summary>
        public void Apply()
        {
            for (int i = 0; i < own.Length; i++)
            {
                int p = parent[i];
                if (p < 0)
                {
                    _bones[i].SetPositionAndRotation(_root.TransformPoint(at[i]), _root.rotation * turn[i] * _restTurn[i]);
                    continue;
                }
                // what it hangs on in the model may be a helper object of the file, but that one never moves by itself
                _bones[i].localRotation = _fromParent[i] * own[i] * _restTurn[i];
            }
        }
    }
}
