// A stand-in for the hand's FBX (the fake project has no FBX importer): the armature the spec names, one object per bone at
// its rest position, and a box for the skin. 'turned' gives every bone an arbitrary rest orientation, as Blender's bone rolls
// and the FBX import give real bones, so the rig is proved to work whichever way a model's bones are turned.
using System;
using System.Collections.Generic;
using FakeUnity;
using UnityEngine;

static class HandModel
{
    public const string Path = "Assets/Models/Hands/hand_r.fbx";
    public const string SpecPath = "Assets/_Project/Data/Hands/hand_spec.json";

#pragma warning disable 0649
    [Serializable] sealed class SpecBone { public string name = "", parent = ""; public float[] head = new float[3]; }
    [Serializable] sealed class Spec { public SpecBone[] bones = new SpecBone[0]; }
#pragma warning restore 0649

    public static void Import(bool turned = false, string path = Path)
    {
        if (!(FakeProject.Assets.TryGetValue(SpecPath, out UnityEngine.Object o) && o is TextAsset text)) throw new CheckFailed("hand_spec.json is in the project");
        Spec spec = JsonUtility.FromJson<Spec>(text.text);
        var root = new GameObject("hand_r");
        var armature = new GameObject("Armature");
        armature.transform.SetParent(root.transform, false);
        var made = new Dictionary<string, Transform>();
        var rest = new Dictionary<string, Quaternion>();     // each bone's rest orientation in the hand's frame
        var head = new Dictionary<string, Vector3>();
        int k = 0;
        foreach (SpecBone b in spec.bones)
        {
            var go = new GameObject(b.name);
            Vector3 h = new Vector3(b.head[0], b.head[1], b.head[2]);
            Quaternion own = turned ? Quaternion.Euler(37f + 11f * k, -12f + 7f * k, 55f - 5f * k) : Quaternion.identity;
            if (string.IsNullOrEmpty(b.parent))
            {
                go.transform.SetParent(armature.transform, false);
                go.transform.localPosition = h;
                go.transform.localRotation = own;
                rest[b.name] = own;
            }
            else
            {
                Quaternion parentRest = rest[b.parent];
                go.transform.SetParent(made[b.parent], false);
                go.transform.localPosition = Quaternion.Inverse(parentRest) * (h - head[b.parent]);
                go.transform.localRotation = own;
                rest[b.name] = parentRest * own;
            }
            head[b.name] = h;
            made[b.name] = go.transform;
            k++;
        }
        var skin = new GameObject("Hand_R");
        skin.transform.SetParent(root.transform, false);
        skin.AddComponent<MeshFilter>().sharedMesh = Mesh.Box(new Vector3(0.09f, 0.03f, 0.2f), new Vector3(0f, 0f, 0.09f), "hand_r");
        skin.AddComponent<MeshRenderer>();
        FakeProject.ImportModel(path, root);
    }
}
