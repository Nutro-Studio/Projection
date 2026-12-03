using System;
using UnityEngine;

namespace Presentation.Config
{
    /// <summary>
    /// Player-facing options (sound and display), stored in PlayerPrefs and applied on startup.
    /// </summary>
    public static class GameSettings
    {
        private const string VolumeKey = "projection.volume";
        private const string MutedKey = "projection.muted";
        private const string FullscreenKey = "projection.fullscreen";
        private const string ResolutionKey = "projection.resolution";
        private const string VSyncKey = "projection.vsync";
        private const string SeenHowToPlayKey = "projection.seenHowToPlay";

        public static event Action Changed;

        public static float Volume { get; private set; } = 0.8f;
        public static bool Muted { get; private set; }
        public static bool Fullscreen { get; private set; } = true;
        public static bool VSync { get; private set; } = true;

        /// <summary>Index into <see cref="Screen.resolutions"/>; -1 keeps the current resolution.</summary>
        public static int ResolutionIndex { get; private set; } = -1;

        public static float EffectiveVolume => Muted ? 0f : Volume;

        public static bool HasSeenHowToPlay
        {
            get => PlayerPrefs.GetInt(SeenHowToPlayKey, 0) == 1;
            set
            {
                PlayerPrefs.SetInt(SeenHowToPlayKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void LoadAndApply()
        {
            Volume = PlayerPrefs.GetFloat(VolumeKey, Volume);
            Muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
            Fullscreen = PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1;
            VSync = PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            ResolutionIndex = PlayerPrefs.GetInt(ResolutionKey, -1);
            ApplyAudio();
            ApplyDisplay();
        }

        public static void SetVolume(float volume)
        {
            Volume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(VolumeKey, Volume);
            ApplyAudio();
            Save();
        }

        public static void SetMuted(bool muted)
        {
            Muted = muted;
            PlayerPrefs.SetInt(MutedKey, muted ? 1 : 0);
            ApplyAudio();
            Save();
        }

        public static void SetFullscreen(bool fullscreen)
        {
            Fullscreen = fullscreen;
            PlayerPrefs.SetInt(FullscreenKey, fullscreen ? 1 : 0);
            ApplyDisplay();
            Save();
        }

        public static void SetVSync(bool enabled)
        {
            VSync = enabled;
            PlayerPrefs.SetInt(VSyncKey, enabled ? 1 : 0);
            ApplyDisplay();
            Save();
        }

        public static void SetResolutionIndex(int index)
        {
            ResolutionIndex = index;
            PlayerPrefs.SetInt(ResolutionKey, index);
            ApplyDisplay();
            Save();
        }

        private static void ApplyAudio() => AudioListener.volume = EffectiveVolume;

        private static void ApplyDisplay()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;

            var mode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            var resolutions = Screen.resolutions;
            if (ResolutionIndex >= 0 && ResolutionIndex < resolutions.Length)
            {
                var r = resolutions[ResolutionIndex];
                Screen.SetResolution(r.width, r.height, mode, r.refreshRateRatio);
            }
            else
            {
                Screen.fullScreenMode = mode;
            }
        }

        private static void Save()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
