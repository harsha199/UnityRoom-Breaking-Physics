using UnityEngine;
using UnityEngine.Rendering;

namespace RageRoom
{
    /// <summary>
    /// A split-second burst of light at the point of impact, plus an optional "hit spark" star that pops and
    /// collapses (the fighting-game hit flash). In a dark room this is one of the strongest "that really hit"
    /// cues there is. A few pooled point lights without shadows: cheap on phones, never more than maxLights at
    /// once, and it fades in real time, so it plays out through a hit-stop. One is created automatically if the
    /// scene has none. FeelSettings.FlashScale turns it down or off.
    /// </summary>
    [AddComponentMenu("Rage Room/Impact Flash")]
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class ImpactFlash : MonoBehaviour
    {
        [Tooltip("Most flashes at once. Each is a realtime point light; phones handle a few well.")]
        [Range(1, 8)] public int maxLights = 3;

        [Tooltip("Light intensity of the heaviest hit's flash.")]
        [Min(0f)] public float peakIntensity = 6f;

        [Tooltip("Light range (m) of the heaviest hit's flash.")]
        [Min(0.1f)] public float maxRange = 4f;

        [Tooltip("Seconds (real time) for the heaviest flash to fade. Short is punchy.")]
        [Min(0.01f)] public float fadeTime = 0.09f;

        [Tooltip("How far off the struck surface the light sits (m), so it lights the object and the room, not just the inside of the surface.")]
        [Min(0f)] public float standOff = 0.12f;

        [Tooltip("Optional camera-facing star at the impact point (an additive material). Create Test Room Scene makes one.")]
        public Material sparkMaterial;

        [Tooltip("Size (m) of the heaviest hit's star.")]
        [Min(0f)] public float sparkSize = 0.4f;

        struct Slot
        {
            public Light light;
            public Transform spark;
            public float age, life, peak, size, roll;
            public bool active;
        }

        static ImpactFlash s_instance;

        /// <summary>The scene's flash pool, created on first use. Null in edit mode or while quitting.</summary>
        public static ImpactFlash Instance
        {
            get
            {
                if (s_instance == null && !AppState.Quitting && Application.isPlaying)
                    new GameObject("[Impact Flash]").AddComponent<ImpactFlash>(); // Awake registers it
                return s_instance;
            }
        }

        /// <summary>Flash at a hit. weight 0..1 (how hard), colour of the light.</summary>
        public static void Spawn(Vector3 point, Vector3 normal, float weight, Color color)
        {
            float strength = Mathf.Clamp01(weight) * FeelSettings.FlashScale;
            if (strength <= 0.01f) return;
            ImpactFlash flash = Instance;
            if (flash != null) flash.SpawnInternal(point, normal, strength, color);
        }

        /// <summary>How many flash lights are lit right now.</summary>
        public int ActiveLights
        {
            get
            {
                int count = 0;
                if (_slots != null)
                    for (int i = 0; i < _slots.Length; i++)
                        if (_slots[i].active) count++;
                return count;
            }
        }

        Slot[] _slots;
        Transform _view;

        void Awake()
        {
            if (s_instance != null && s_instance != this)
            {
                Destroy(this);
                return;
            }
            s_instance = this;
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        // Made with the level, so the first hit creates no lights or quads.
        void Start()
        {
            if (_slots == null) CreateSlots();
        }

        void SpawnInternal(Vector3 point, Vector3 normal, float strength, Color color)
        {
            if (_slots == null || _slots.Length != maxLights) CreateSlots();

            // A free slot, or else the one that has faded the most.
            int index = 0;
            float best = float.MaxValue;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].active) { index = i; break; }
                float left = _slots[i].peak * (1f - _slots[i].age / _slots[i].life);
                if (left < best) { best = left; index = i; }
            }

            ref Slot slot = ref _slots[index];
            Vector3 outward = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.zero;
            slot.active = true;
            slot.age = 0f;
            slot.life = fadeTime * Mathf.Lerp(0.6f, 1f, strength);
            slot.peak = peakIntensity * strength;
            slot.size = sparkSize * Mathf.Lerp(0.45f, 1f, strength);
            slot.roll = Random.Range(0f, 360f);

            slot.light.transform.position = point + outward * standOff;
            slot.light.color = color;
            slot.light.range = Mathf.Lerp(1.5f, maxRange, strength);
            slot.light.intensity = slot.peak;
            slot.light.enabled = true;

            if (slot.spark != null)
            {
                slot.spark.position = point + outward * 0.02f;
                slot.spark.localScale = Vector3.zero;
                slot.spark.gameObject.SetActive(true);
            }
        }

        void CreateSlots()
        {
            if (_slots != null)
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i].light != null) Destroy(_slots[i].light.gameObject);
                    if (_slots[i].spark != null) Destroy(_slots[i].spark.gameObject);
                }

            _slots = new Slot[Mathf.Max(1, maxLights)];
            for (int i = 0; i < _slots.Length; i++)
            {
                var lightObject = new GameObject("Impact Flash " + (i + 1));
                lightObject.transform.SetParent(transform, false);
                Light light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None; // shadowed point lights are expensive on phones
                light.enabled = false;
                _slots[i].light = light;

                if (sparkMaterial != null)
                {
                    GameObject spark = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    spark.name = "Hit Spark " + (i + 1);
                    Collider collider = spark.GetComponent<Collider>();
                    if (collider != null) Destroy(collider);
                    spark.transform.SetParent(transform, false);
                    var renderer = spark.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = sparkMaterial;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    spark.SetActive(false);
                    _slots[i].spark = spark.transform;
                }
            }
        }

        void Update()
        {
            if (_slots == null) return;
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < _slots.Length; i++)
            {
                ref Slot slot = ref _slots[i];
                if (!slot.active) continue;
                slot.age += dt;
                if (slot.age >= slot.life)
                {
                    slot.active = false;
                    slot.light.enabled = false;
                    if (slot.spark != null) slot.spark.gameObject.SetActive(false);
                    continue;
                }
                float t = slot.age / slot.life;
                slot.light.intensity = slot.peak * (1f - t) * (1f - t); // fast attack, quick fall-off
            }
        }

        void LateUpdate()
        {
            if (_slots == null) return;
            Camera cam = Camera.main; // first and third person have a camera each
            _view = cam != null ? cam.transform : null;
            for (int i = 0; i < _slots.Length; i++)
            {
                Slot slot = _slots[i];
                if (!slot.active || slot.spark == null) continue;
                // The star bursts open in the first third of the flash and collapses over the rest.
                float t = slot.age / slot.life;
                float open = t < 0.3f ? t / 0.3f : 1f - (t - 0.3f) / 0.7f;
                slot.spark.localScale = Vector3.one * (slot.size * open * (2f - open));
                if (_view != null)
                    slot.spark.rotation = Quaternion.LookRotation(slot.spark.position - _view.position) * Quaternion.Euler(0f, 0f, slot.roll);
            }
        }
    }
}
