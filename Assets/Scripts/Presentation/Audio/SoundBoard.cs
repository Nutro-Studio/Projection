using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Audio
{
    public enum Sfx
    {
        Click,
        Dice,
        Battle,
        TurnStart,
        Error,
        Victory
    }

    /// <summary>
    /// Plays short UI and game sounds. A clip named after the <see cref="Sfx"/> value in
    /// Resources/Audio (e.g. "Audio/Dice") is used when present; otherwise a small synthesized
    /// placeholder is generated, so the game has sound without bundled assets.
    /// Volume follows <see cref="Config.GameSettings"/> through the AudioListener.
    /// </summary>
    public sealed class SoundBoard : MonoBehaviour
    {
        private const int SampleRate = 44100;

        private static SoundBoard _instance;

        private readonly Dictionary<Sfx, AudioClip> _clips = new();
        private AudioSource _source;

        public static void Play(Sfx sfx)
        {
            EnsureInstance();
            _instance._source.PlayOneShot(_instance.GetClip(sfx));
        }

        /// <summary>Plays the click sound for every button pressed under the given UI root.</summary>
        public static void AttachButtonClicks(VisualElement root)
        {
            root.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target is Button button && button.enabledInHierarchy
                    && !button.ClassListContains("action-button--unavailable"))
                {
                    Play(Sfx.Click);
                }
            }, TrickleDown.TrickleDown);
        }

        private static void EnsureInstance()
        {
            if (_instance != null) return;

            var go = new GameObject("SoundBoard");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<SoundBoard>();
            _instance._source = go.AddComponent<AudioSource>();
            _instance._source.playOnAwake = false;
        }

        private AudioClip GetClip(Sfx sfx)
        {
            if (_clips.TryGetValue(sfx, out var clip)) return clip;

            clip = Resources.Load<AudioClip>($"Audio/{sfx}") ?? Synthesize(sfx);
            _clips[sfx] = clip;
            return clip;
        }

        private static AudioClip Synthesize(Sfx sfx) => sfx switch
        {
            Sfx.Click => Build("sfx-click", 0.05f, t => Tone(t, 1200f) * Decay(t, 60f) * 0.35f),
            Sfx.Dice => Build("sfx-dice", 0.45f, DiceRattle),
            Sfx.Battle => Build("sfx-battle", 0.5f, t => (Noise() * 0.6f + Tone(t, 70f)) * Decay(t, 7f) * 0.7f),
            Sfx.TurnStart => Build("sfx-turn", 0.5f, t => Notes(t, 0.18f, 660f, 880f) * 0.35f),
            Sfx.Error => Build("sfx-error", 0.22f, t => Square(t, 140f) * Decay(t, 10f) * 0.25f),
            Sfx.Victory => Build("sfx-victory", 1.2f, t => Notes(t, 0.22f, 523f, 659f, 784f, 1047f) * 0.35f),
            _ => Build("sfx-empty", 0.01f, _ => 0f)
        };

        private static readonly System.Random NoiseRandom = new(7);

        private static float Noise() => (float)(NoiseRandom.NextDouble() * 2.0 - 1.0);
        private static float Tone(float t, float hz) => Mathf.Sin(2f * Mathf.PI * hz * t);
        private static float Square(float t, float hz) => Tone(t, hz) >= 0f ? 1f : -1f;
        private static float Decay(float t, float rate) => Mathf.Exp(-t * rate);

        private static float DiceRattle(float t)
        {
            // A few short clicks at irregular spacing, like dice tumbling on a table.
            float[] hits = { 0f, 0.07f, 0.15f, 0.2f, 0.29f, 0.36f };
            float sample = 0f;
            for (int i = 0; i < hits.Length; i++)
            {
                float local = t - hits[i];
                if (local >= 0f && local < 0.04f) sample += Noise() * Decay(local, 120f);
            }

            return sample * 0.6f;
        }

        private static float Notes(float t, float noteLength, params float[] frequencies)
        {
            int index = Mathf.Min((int)(t / noteLength), frequencies.Length - 1);
            float local = t - index * noteLength;
            float decayRate = index == frequencies.Length - 1 ? 4f : 12f;
            return (Tone(local, frequencies[index]) + 0.3f * Tone(local, frequencies[index] * 2f)) * Decay(local, decayRate);
        }

        private static AudioClip Build(string name, float seconds, Func<float, float> wave)
        {
            int length = Mathf.Max(1, (int)(seconds * SampleRate));
            var data = new float[length];
            for (int i = 0; i < length; i++)
            {
                data[i] = Mathf.Clamp(wave((float)i / SampleRate), -1f, 1f);
            }

            var clip = AudioClip.Create(name, length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
