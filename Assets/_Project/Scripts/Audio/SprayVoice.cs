using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// The sound of the extinguisher, from its <see cref="WeaponVoice"/>: the valve, a hiss at the nozzle that gets softer and
    /// lower as the tank empties, a sputter when the last of it is out, and the valve again. It only reads the
    /// <see cref="Extinguisher"/>. ThrowController adds one to it.
    /// </summary>
    [AddComponentMenu("Rage Room/Spray Voice")]
    [DefaultExecutionOrder(100)] // after the extinguisher has sprayed this frame
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Extinguisher))]
    public sealed class SprayVoice : MonoBehaviour
    {
        const float HissVolume = 0.8f, SputterLoudness = 0.45f, Fade = 0.05f;
        const float NozzleAhead = 0.45f;

        Extinguisher _spray;
        WeaponVoice _voice; // while spraying
        int _loop = -1;

        void Awake() => _spray = GetComponent<Extinguisher>();

        void OnDisable() => Stop(false);

        void Update()
        {
            if (!_spray.IsSpraying)
            {
                if (_voice != null) Stop(true);
                return;
            }
            if (_voice == null)
            {
                WeaponDef def = _spray.arsenal != null ? _spray.arsenal.Current : null;
                _voice = def != null ? def.voice : null;
                if (_voice == null) return;
                _loop = -1;
                ImpactAudio.Play(_voice.valveOn, Nozzle, 1f);
            }
            float left = _spray.SprayLeft / Mathf.Max(0.01f, _spray.sprayCapacitySeconds);
            float volume = Time.deltaTime > 0f ? HissVolume * WeaponVoice.SprayVolume(left) : 0f, pitch = WeaponVoice.SprayPitch(left); // paused = silent
            if (_loop < 0) _loop = ImpactAudio.RequestLoop(this, _voice.hiss, Nozzle, volume, pitch, Fade);
            else ImpactAudio.UpdateLoop(_loop, Nozzle, volume, pitch);
        }

        void Stop(bool heard)
        {
            if (_loop >= 0) ImpactAudio.ReleaseLoop(_loop, Fade);
            _loop = -1;
            if (heard && _voice != null)
            {
                if (_spray.IsEmpty) ImpactAudio.Play(_voice.sputter, Nozzle, SputterLoudness);
                ImpactAudio.Play(_voice.valveOff, Nozzle, 1f);
            }
            _voice = null;
        }

        Vector3 Nozzle
        {
            get
            {
                Transform view = _spray.viewCamera != null ? _spray.viewCamera.transform : transform;
                return view.position + view.forward * NozzleAhead;
            }
        }
    }
}
