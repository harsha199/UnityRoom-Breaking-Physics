using System;
using System.Collections.Generic;

namespace UnityEngine
{
    /// <summary>Stand-in for Unity's RenderParams: what an immediate draw is drawn with.</summary>
    public struct RenderParams
    {
        public Material material;
        public int layer;
        public Rendering.ShadowCastingMode shadowCastingMode;
        public bool receiveShadows;
        public Bounds worldBounds;

        public RenderParams(Material mat)
        {
            material = mat;
            layer = 0;
            shadowCastingMode = Rendering.ShadowCastingMode.On;
            receiveShadows = true;
            worldBounds = default;
        }
    }

    /// <summary>Stand-in for the part of UnityEngine.Graphics the kit uses. Every instanced draw is recorded for the tests.</summary>
    public static class Graphics
    {
        public struct InstancedDraw
        {
            public Material material;
            public Mesh mesh;
            public int count;
            public int frame;
        }

        /// <summary>Every RenderMeshInstanced call since the last <see cref="ClearDraws"/>.</summary>
        public static readonly List<InstancedDraw> Draws = new List<InstancedDraw>();

        public static void ClearDraws() => Draws.Clear();

        public static void RenderMeshInstanced<T>(in RenderParams rparams, Mesh mesh, int submeshIndex, T[] instanceData, int instanceCount = -1, int startInstance = 0)
            where T : unmanaged
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            if (rparams.material == null) throw new ArgumentNullException("rparams.material");
            if (instanceData == null) throw new ArgumentNullException(nameof(instanceData));
            // Unity: "Material needs to enable instancing for use with RenderMeshInstanced."
            if (!rparams.material.enableInstancing) throw new InvalidOperationException("Material needs to enable instancing for use with RenderMeshInstanced.");
            int count = instanceCount < 0 ? instanceData.Length - startInstance : instanceCount;
            if (startInstance < 0 || count < 0 || startInstance + count > instanceData.Length) throw new ArgumentOutOfRangeException(nameof(instanceCount));
            Draws.Add(new InstancedDraw { material = rparams.material, mesh = mesh, count = count, frame = Time.frameCount });
        }
    }
}
