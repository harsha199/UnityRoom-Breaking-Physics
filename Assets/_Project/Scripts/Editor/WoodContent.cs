using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// The choppable logs' assets, and the logs themselves. The material and the profile (all their numbers and sounds) are
    /// made once and then yours to tune; where the logs stand and how big they are is Assets/_Project/Data/Rooms/WoodenRoom.logs.json.
    /// </summary>
    public static class WoodContent
    {
        internal const string LogsPath = RageRoomSetup.Root + "/Data/Rooms/WoodenRoom.logs.json";
        internal const string ProfilePath = RageRoomSetup.Root + "/ScriptableObjects/Wood.asset";
        internal const string MaterialPath = RageRoomSetup.Root + "/Generated/Wood/WoodLog.mat";
        internal const string TextureFolder = RageRoomSetup.Root + "/Art/Wood";

#pragma warning disable 0649 // filled by JsonUtility
        [Serializable] sealed class Entry { public string id, name; public float x, y, yaw, radius, length, soft, givesAt; public bool lies; public int seed, look, twigs; }
        [Serializable] sealed class LogsFile { public Entry[] logs; }
#pragma warning restore 0649

        /// <summary>Puts the room's logs on its floor, in place of the ones put there before. 'floorAt' turns the file's x and y (the room study's: right, and away from the door) into a point on it.</summary>
        public static WoodLog[] PlaceLogs(Transform parent, Func<float, float, Vector3> floorAt)
        {
            var text = AssetDatabase.LoadAssetAtPath<TextAsset>(LogsPath);
            LogsFile file = text == null ? null : JsonUtility.FromJson<LogsFile>(text.text);
            if (file == null || file.logs == null)
            {
                Debug.LogWarning("Rage Room: " + LogsPath + " is missing, so the room has no logs to chop.");
                return new WoodLog[0];
            }
            if (parent != null) foreach (WoodLog old in parent.GetComponentsInChildren<WoodLog>(true)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            Vector3 right = Vector3.ProjectOnPlane(floorAt(1f, 0f) - floorAt(0f, 0f), Vector3.up).normalized;
            var logs = new WoodLog[file.logs.Length];
            for (int i = 0; i < logs.Length; i++) logs[i] = Place(file.logs[i], parent, floorAt(file.logs[i].x, file.logs[i].y), right);
            return logs;
        }

        static WoodLog Place(Entry e, Transform parent, Vector3 floor, Vector3 right)
        {
            var log = new GameObject(e.name).AddComponent<WoodLog>();
            log.transform.SetParent(parent, false);
            log.itemId = e.id;
            log.profile = EnsureProfile();
            log.radius = e.radius;
            if (e.soft > 0f) log.soft = e.soft;
            log.givesAt = e.givesAt;
            log.length = e.length;
            log.lies = e.lies;
            log.seed = e.seed;
            log.look = e.look;
            log.twigs = e.twigs;
            log.MakePieces();

            // A log grows along its local y. Lying down, its flat side (local +x) is underneath.
            Vector3 along = Quaternion.AngleAxis(-e.yaw, Vector3.up) * right;
            Quaternion turn = e.lies ? Quaternion.LookRotation(Vector3.Cross(Vector3.down, along), along) : Quaternion.LookRotation(along, Vector3.up);
            Mesh standIn = StandIn(log);
            float lowest = 0f;
            foreach (Vector3 v in standIn.vertices) lowest = Mathf.Min(lowest, (turn * v).y);
            log.transform.SetPositionAndRotation(floor + Vector3.up * (0.002f - lowest), turn);
            log.pieces[0].GetComponent<MeshFilter>().sharedMesh = standIn;
            if (e.twigs > 0)
            {
                var twigs = new WoodTwigs(log.MakeBark(), e.twigs, e.seed, e.lies);
                log.pieces[0].twigs.sharedMesh = MeshOf(log.name + " twigs (stand-in)", twigs.Vertices, twigs.Indices);
            }
            return log;
        }

        /// <summary>
        /// A light copy of the whole log, saved with the scene: what the Scene view and the reflection bake see. Play replaces
        /// it with the real surface, which has about fifteen times the detail.
        /// </summary>
        static Mesh StandIn(WoodLog log)
        {
            const int angles = 48;
            int rows = Mathf.Clamp(Mathf.RoundToInt(log.length / 0.05f), 8, 40);
            var field = new WoodField(new WoodBark(log.radius, log.length, angles, rows, log.seed, log.lies, log.look));
            field.Fill();
            var vertices = new WoodVertex[WoodField.VertexCount(angles, rows)];
            field.WriteRows(vertices, 0, field.Rows - 1);
            field.WriteCap(vertices, 0, out _);
            field.WriteCap(vertices, 1, out _);
            return MeshOf(log.name + " (stand-in)", vertices, WoodField.Triangles(angles, field.Rows));
        }

        static Mesh MeshOf(string name, WoodVertex[] vertices, ushort[] triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertexBufferParams(vertices.Length, WoodVertex.Layout);
            mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length);
            mesh.SetIndexBufferParams(triangles.Length, UnityEngine.Rendering.IndexFormat.UInt16);
            mesh.SetIndexBufferData(triangles, 0, 0, triangles.Length);
            mesh.SetSubMesh(0, new UnityEngine.Rendering.SubMeshDescriptor(0, triangles.Length));
            mesh.RecalculateBounds();
            return mesh;
        }

        internal static WoodProfile EnsureProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<WoodProfile>(ProfilePath);
            if (profile == null)
            {
                RageRoomSetup.EnsureFolder(Path.GetDirectoryName(ProfilePath).Replace('\\', '/'));
                profile = ScriptableObject.CreateInstance<WoodProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            if (profile.material == null) profile.material = EnsureMaterial();
            if (profile.splinterEffect == null) profile.splinterEffect = FxContent.Effect(FxContent.WoodSplinters);
            Fill(ref profile.chop, "weapon.chop", SoundChoice.Layer.Medium, 1f, 0.95f);
            Fill(ref profile.crack, "wood.break", SoundChoice.Layer.Light, 0.9f, 1.05f);
            Fill(ref profile.shatter, "wood.break", SoundChoice.Layer.Medium, 1f, 1f);
            Fill(ref profile.breakInTwo, "wood.break", SoundChoice.Layer.Heavy, 1f, 0.9f);
            Fill(ref profile.chipLands, "wood.debris", SoundChoice.Layer.Light, 0.5f, 1.1f);
            Fill(ref profile.knock, "wood.hit", SoundChoice.Layer.Heavy, 0.9f, 0.85f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>The logs' chop has more takes than when their profile was made: add them. False if there is no profile or nothing to add.</summary>
        internal static bool TopUpSounds()
        {
            var profile = AssetDatabase.LoadAssetAtPath<WoodProfile>(ProfilePath);
            if (profile == null || !AudioContent.TopUp(profile.chop, "weapon.chop", SoundChoice.Layer.Medium)) return false;
            EditorUtility.SetDirty(profile);
            return true;
        }

        static void Fill(ref SoundSet slot, string id, SoundChoice.Layer layer, float volume, float pitch)
        {
            if (slot != null && slot.HasClips) return; // yours stay
            SoundSet recorded = AudioContent.Recorded(id, layer);
            if (!recorded.HasClips) return;
            recorded.volume = volume;
            recorded.pitchRange = AudioContent.Pitch(pitch);
            slot = recorded;
        }

        internal static Material EnsureMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find("RageRoom/WoodLog");
                if (shader == null)
                {
                    Debug.LogError("Rage Room: the shader RageRoom/WoodLog is missing (Assets/_Project/Shaders/WoodLog.shader), so the logs can't be drawn.");
                    return null;
                }
                RageRoomSetup.EnsureFolder(Path.GetDirectoryName(MaterialPath).Replace('\\', '/'));
                material = new Material(shader) { name = "WoodLog" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.SetTexture("_BarkMap", Texture("Bark_Albedo", 2048));
            material.SetTexture("_BarkNormal", Texture("Bark_Normal", 2048));
            material.SetTexture("_WoodMap", Texture("Wood_Albedo", 1024));
            material.SetTexture("_WoodNormal", Texture("Wood_Normal", 1024));
            material.SetTexture("_EndMap", Texture("Log_Ends", 1024));
            EditorUtility.SetDirty(material);
            return material;
        }

        static Texture2D Texture(string name, int size)
        {
            string path = $"{TextureFolder}/{name}.jpg";
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                TextureImporterType type = name.EndsWith("_Normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                TextureWrapMode wrap = name == "Log_Ends" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                if (importer.textureType != type || importer.wrapMode != wrap || importer.maxTextureSize != size || importer.anisoLevel != 4)
                {
                    importer.textureType = type;
                    importer.wrapMode = wrap;
                    importer.maxTextureSize = size;
                    importer.anisoLevel = 4; // a floor-standing log is seen at a slant
                    importer.SaveAndReimport();
                }
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture == null) Debug.LogWarning("Rage Room: " + path + " is missing.");
            return texture;
        }
    }
}
