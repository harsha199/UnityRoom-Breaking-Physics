using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RageRoom
{
    /// <summary>
    /// Loads a scene in the background behind a <see cref="LoadingScreen"/>. The screen stays up for at least
    /// <see cref="MinimumSeconds"/> (counted on unscaled time, so a paused game still loads), so a fast load is not a one-frame flash.
    /// </summary>
    [AddComponentMenu("Rage Room/Scene Loader")]
    public sealed class SceneLoader : MonoBehaviour
    {
        public const float MinimumSeconds = 0.4f;

        public LoadingScreen loadingScreen;

        public bool IsLoading { get; private set; }

        AsyncOperation _operation;
        Action<float> _progress;
        float _elapsed;

        /// <summary>Start loading a scene (a path from Build Settings, or its name). False if one is already loading or there is no scene.</summary>
        public bool Load(string scene, Action<float> progress = null)
        {
            if (IsLoading || string.IsNullOrEmpty(scene)) return false;
            _operation = SceneManager.LoadSceneAsync(scene);
            if (_operation == null) return false;
            _operation.allowSceneActivation = false; // wait at 90% until the minimum time is up
            _progress = progress;
            _elapsed = 0f;
            IsLoading = true;
            if (loadingScreen != null) loadingScreen.Show();
            return true;
        }

        void Update()
        {
            if (!IsLoading) return;
            _elapsed += Time.unscaledDeltaTime;
            bool ready = _operation.progress >= 0.9f;
            float shown = Mathf.Min(Mathf.Clamp01(_operation.progress / 0.9f), _elapsed / MinimumSeconds);
            if (ready && _elapsed >= MinimumSeconds) { shown = 1f; _operation.allowSceneActivation = true; }
            if (loadingScreen != null) loadingScreen.SetProgress(shown);
            if (_progress != null) _progress(shown);
            if (_operation.isDone)
            {
                IsLoading = false;
                _operation = null;
                _progress = null;
            }
        }
    }
}
