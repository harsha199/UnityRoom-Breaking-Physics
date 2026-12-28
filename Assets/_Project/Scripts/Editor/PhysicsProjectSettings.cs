using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>Project-wide physics settings that only exist in Project Settings, not in the scripting API.</summary>
    public static class PhysicsProjectSettings
    {
        public const string DynamicsManagerPath = "ProjectSettings/DynamicsManager.asset";

        /// <summary>The serialized name Unity's Physics settings inspector edits (PhysicsManagerInspector).</summary>
        const string SolverTypeProperty = "m_SolverType";

        /// <summary>0 is Projected Gauss-Seidel, Unity's default; 1 is Temporal Gauss-Seidel.</summary>
        const int TemporalGaussSeidel = 1;

        /// <summary>
        /// Switches the solver to Temporal Gauss-Seidel, PhysX's sub-stepping solver that keeps stacks steady
        /// (spec §6.13). Returns true only when it changed something; logs that change once.
        /// </summary>
        public static bool EnsureTemporalGaussSeidel()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(DynamicsManagerPath);
            SerializedProperty solver = null;
            SerializedObject settings = null;
            if (assets != null && assets.Length > 0 && assets[0] != null)
            {
                settings = new SerializedObject(assets[0]);
                solver = settings.FindProperty(SolverTypeProperty);
            }
            if (solver == null)
            {
                Debug.LogWarning("Rage Room: couldn't find the physics solver setting. In Edit > Project Settings > Physics, " +
                                 "set Solver Type to Temporal Gauss Seidel by hand so stacks stay steady.");
                return false;
            }
            if (solver.intValue == TemporalGaussSeidel) return false;
            solver.intValue = TemporalGaussSeidel;
            settings.ApplyModifiedProperties();
            Debug.Log("Rage Room: physics solver set to Temporal Gauss-Seidel (Project Settings > Physics > Solver Type), so stacks stay steady.");
            return true;
        }
    }
}
