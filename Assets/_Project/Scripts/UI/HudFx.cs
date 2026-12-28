using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RageRoom
{
    /// <summary>
    /// The HUD's effects, all in one mesh from fixed pools: money rising from a break, rings and sparks on a smash, and a
    /// pink glow at the screen's edges. The glow honours the Screen flash setting and never flashes more than three
    /// times a second.
    /// </summary>
    [AddComponentMenu("Rage Room/Hud Fx")]
    public sealed class HudFx : HudMesh
    {
        const int PopupPool = 8, RingPool = 10, SparkPool = 60;
        const float PopupSeconds = 0.95f, RingSeconds = 0.32f, SparkSeconds = 0.4f, FlashSeconds = 0.26f;
        public const float FlashGap = 0.34f, FlashPeak = 0.34f;

        struct Popup { public Vector2 at; public int price; public float born; }
        struct Burst { public Vector2 at, velocity; public float born, scale; public bool pink; }

        public BillTracker tracker;
        public Camera view;
        [Tooltip("One label for each money pop-up, for the name of what broke.")]
        public Text[] names = new Text[0];

        static readonly Dictionary<string, string> s_names = new Dictionary<string, string>();

        /// <summary>"painted_wooden_chair_01" reads PAINTED WOODEN CHAIR: numbers and one-letter variants are dropped. Kept, so it is built once.</summary>
        public static string NameFor(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return "";
            if (s_names.TryGetValue(itemId, out string name)) return name;
            if (itemId == "wd_flying_vase") return s_names[itemId] = "FLOWER VASE"; // the id is the study's: it was modelled mid-air
            var words = new List<string>();
            foreach (string part in (itemId.StartsWith("wd_") ? itemId.Substring(3) : itemId).Split('_'))
                if (part.Length > 1 && !char.IsDigit(part[0])) words.Add(part);
            return s_names[itemId] = string.Join(" ", words).ToUpperInvariant();
        }

        readonly Popup[] _popups = new Popup[PopupPool];
        readonly Burst[] _rings = new Burst[RingPool], _sparks = new Burst[SparkPool];
        int _popup, _ring, _spark;
        float _flashAt = -10f, _flash, _until = float.NegativeInfinity;
        bool _busy, _named;

        /// <summary>Edge flashes started (tests).</summary>
        public int Flashes { get; private set; }

        protected override void OnEnable()
        {
            base.OnEnable();
            for (int i = 0; i < PopupPool; i++) _popups[i].born = -10f;
            for (int i = 0; i < RingPool; i++) _rings[i].born = -10f;
            for (int i = 0; i < SparkPool; i++) _sparks[i].born = -10f;
            ImpactFeel.Felt += OnFelt;
            if (tracker != null) tracker.Added += OnAdded;
        }

        protected override void OnDisable()
        {
            ImpactFeel.Felt -= OnFelt;
            if (tracker != null) tracker.Added -= OnAdded;
            base.OnDisable();
        }

        bool Project(Vector3 world, out Vector2 at)
        {
            at = Vector2.zero;
            if (view == null || !view.isActiveAndEnabled) view = Camera.main; // first and third person have a camera each
            if (view == null) return false;
            Vector3 p = view.WorldToScreenPoint(world);
            if (p.z <= 0f) return false;
            at = new Vector2(p.x - Screen.width * 0.5f, p.y - Screen.height * 0.5f) * UnitsPerPixel;
            return true;
        }

        void Keep(float seconds) => _until = Mathf.Max(_until, Time.unscaledTime + seconds);

        void OnAdded(Breakable item, float price, Vector3 where)
        {
            if (price <= 0f || !Project(where, out Vector2 at)) return;
            if (at.magnitude < 168f) at.y = 168f; // never over the aim
            int slot = _popup % PopupPool;
            if (slot < names.Length && names[slot] != null) names[slot].text = NameFor(item != null ? item.itemId : tracker.AddedId);
            _popups[_popup++ % PopupPool] = new Popup { at = at, price = Mathf.RoundToInt(price), born = Time.unscaledTime };
            Keep(PopupSeconds);
        }

        void OnFelt(HitSignal hit)
        {
            float now = Time.unscaledTime;
            if (hit.tier == HitTier.Tap || !Project(hit.point, out Vector2 at)) return;
            bool smash = hit.tier == HitTier.Smash;
            _rings[_ring++ % RingPool] = new Burst { at = at, born = now, scale = smash ? 1.6f : 0.8f, pink = smash };
            int sparks = smash ? 18 : 6;
            for (int i = 0; i < sparks; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                _sparks[_spark++ % SparkPool] = new Burst
                {
                    at = at,
                    velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(350f, 900f) * hit.strength,
                    born = now,
                    scale = Random.Range(0.6f, 1.4f),
                    pink = smash && i % 3 != 0,
                };
            }
            if (smash && FeelSettings.FlashScale > 0f && now - _flashAt >= FlashGap)
            {
                _flashAt = now;
                _flash = FlashPeak * hit.strength * FeelSettings.FlashScale;
                Flashes++;
            }
            Keep(SparkSeconds);
        }

        void Update()
        {
            bool busy = Time.unscaledTime < _until;
            if (busy || _busy) SetVerticesDirty();
            _busy = busy;
            if (busy || _named) MoveNames();
        }

        // Each name rides under its number, and is emptied when the number has gone.
        void MoveNames()
        {
            float now = Time.unscaledTime;
            _named = false;
            for (int i = 0; i < PopupPool && i < names.Length; i++)
            {
                if (names[i] == null) continue;
                float t = (now - _popups[i].born) / PopupSeconds;
                if (t < 0f || t >= 1f)
                {
                    if (names[i].text.Length > 0) names[i].text = "";
                    continue;
                }
                _named = true;
                ((RectTransform)names[i].transform).anchoredPosition = _popups[i].at + new Vector2(0f, 90f * t - 58f);
                names[i].color = new Color(1f, 1f, 1f, t > 0.75f ? (1f - t) / 0.25f : 1f);
            }
        }

        protected override void Draw()
        {
            float now = Time.unscaledTime;
            Vector2 size = CanvasSize;

            float flash = 1f - (now - _flashAt) / FlashSeconds;
            if (flash > 0f)
            {
                Color c = Fade(pink, _flash * flash);
                Quad(HudAtlas.Edge, new Vector2(0f, -size.y * 0.5f + 70f), size.x, 140f, c);
                Quad(HudAtlas.Edge, new Vector2(0f, size.y * 0.5f - 70f), size.x, 140f, c, 180f);
                Quad(HudAtlas.Edge, new Vector2(-size.x * 0.5f + 90f, 0f), size.y, 180f, c, -90f);
                Quad(HudAtlas.Edge, new Vector2(size.x * 0.5f - 90f, 0f), size.y, 180f, c, 90f);
            }

            for (int i = 0; i < RingPool; i++)
            {
                float t = (now - _rings[i].born) / RingSeconds;
                if (t < 0f || t >= 1f) continue;
                float radius = Mathf.Lerp(20f, 150f, 1f - (1f - t) * (1f - t)) * _rings[i].scale;
                Ring(_rings[i].at, radius, 10f * (1f - t) + 1f, 1f, Fade(_rings[i].pink ? pink : Color.white, 1f - t));
            }

            for (int i = 0; i < SparkPool; i++)
            {
                float age = now - _sparks[i].born, t = age / SparkSeconds;
                if (t < 0f || t >= 1f) continue;
                Vector2 v = _sparks[i].velocity;
                Vector2 at = _sparks[i].at + v * (age * (1f - 0.5f * t)) + new Vector2(0f, -600f * age * age);
                Quad(HudAtlas.Slash, at, 46f * _sparks[i].scale * (1f - t), 8f * _sparks[i].scale,
                    Fade(_sparks[i].pink ? pink : Color.white, 1f - t * t), Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);
            }

            for (int i = 0; i < PopupPool; i++)
            {
                float t = (now - _popups[i].born) / PopupSeconds;
                if (t < 0f || t >= 1f) continue;
                float pop = t < 0.14f ? Mathf.Lerp(1.7f, 1f, t / 0.14f) : 1f;
                float alpha = t > 0.75f ? (1f - t) / 0.25f : 1f;
                Vector2 at = _popups[i].at + new Vector2(0f, 90f * t);
                Quad(HudAtlas.Glow, at, 260f * pop, 130f * pop, Fade(pink, 0.3f * alpha));
                Number(_popups[i].price, at, 82f * pop, 0.5f, Fade(Color.Lerp(Color.white, pink, t * 1.6f), alpha), HudAtlas.Dollar);
            }
        }
    }
}
