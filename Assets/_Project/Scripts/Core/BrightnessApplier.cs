using UnityEngine;
#if RAGEROOM_URP
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#endif

namespace RageRoom
{
    /// <summary>
    /// Sits on the room's grade volume and adds the player's Brightness setting to its exposure. It makes a second,
    /// stronger global volume at run time with its own profile, so the grade's file is never changed by playing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BrightnessApplier : MonoBehaviour
    {
#if RAGEROOM_URP
        Volume _over;
        VolumeProfile _profile;
        ColorAdjustments _exposure;
        float _base;

        void Awake()
        {
            var grade = GetComponent<Volume>();
            if (grade != null && grade.sharedProfile != null && grade.sharedProfile.TryGet(out ColorAdjustments gradeColour))
                _base = gradeColour.postExposure.value;

            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Brightness (made at run time)";
            _exposure = _profile.Add<ColorAdjustments>();
            var holder = new GameObject("Brightness");
            holder.transform.SetParent(transform, false);
            _over = holder.AddComponent<Volume>();
            _over.isGlobal = true;
            _over.priority = (grade != null ? grade.priority : 0f) + 1f;
            _over.sharedProfile = _profile;
            Apply();
        }

        void OnEnable() => GameSettings.Changed += Apply;
        void OnDisable() => GameSettings.Changed -= Apply;

        void OnDestroy()
        {
            if (_profile != null) Destroy(_profile);
        }

        void Apply()
        {
            if (_exposure == null) return;
            _exposure.postExposure.Override(_base + GameSettings.Brightness);
        }
#endif
    }
}
