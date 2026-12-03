using System;
using System.Collections.Generic;
using Presentation.Config;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Sound and display options, drawn with the game's own button style (On/Off pairs and
    /// arrow steppers) instead of stock Unity controls. Shared by the Main Menu and the pause menu.
    /// </summary>
    public sealed class SettingsPanel
    {
        private const int VolumeStep = 10;

        private readonly VisualElement _layer;
        private readonly List<(int Width, int Height)> _resolutions = new();
        private Label _volumeValue;
        private VisualElement _volumeFill;
        private Label _resolutionValue;
        private int _resolutionChoice;
        private Action _onClosed;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public SettingsPanel(VisualElement root)
        {
            CollectResolutions();

            _layer = ModalUi.Layer();
            var card = ModalUi.Card("modal-card--narrow", "settings-card");
            _layer.Add(card);

            card.Add(ModalUi.Text("Settings", "modal-title"));

            card.Add(ModalUi.Text("Sound", "modal-section"));
            card.Add(Row("Volume", BuildVolumeControl()));
            card.Add(Row("Sound", OnOff(!GameSettings.Muted, on => GameSettings.SetMuted(!on))));

            card.Add(ModalUi.Text("Display", "modal-section"));
            card.Add(Row("Fullscreen", OnOff(GameSettings.Fullscreen, GameSettings.SetFullscreen)));
            card.Add(Row("Resolution", BuildResolutionControl()));
            card.Add(Row("VSync", OnOff(GameSettings.VSync, GameSettings.SetVSync)));

            if (Application.isEditor)
            {
                card.Add(ModalUi.Text(
                    "Fullscreen and resolution only apply in the built game, not in the Unity editor.",
                    "settings-note"));
            }

            var buttons = new VisualElement();
            buttons.AddToClassList("modal-buttons");
            buttons.Add(ModalUi.Button("Back", Close, primary: true));
            card.Add(buttons);

            root.Add(_layer);
        }

        public void Open(Action onClosed = null)
        {
            _onClosed = onClosed;
            _layer.BringToFront();
            ModalUi.Show(_layer, true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            ModalUi.Show(_layer, false);
            var callback = _onClosed;
            _onClosed = null;
            callback?.Invoke();
        }

        private VisualElement BuildVolumeControl()
        {
            var control = new VisualElement();
            control.AddToClassList("stepper");
            control.Add(StepButton("-", () => ChangeVolume(-VolumeStep)));

            var bar = new VisualElement();
            bar.AddToClassList("volume-bar");
            _volumeFill = new VisualElement();
            _volumeFill.AddToClassList("volume-bar__fill");
            bar.Add(_volumeFill);
            _volumeValue = ModalUi.Text(string.Empty, "volume-bar__label");
            bar.Add(_volumeValue);
            control.Add(bar);

            control.Add(StepButton("+", () => ChangeVolume(VolumeStep)));
            ShowVolume();
            return control;
        }

        private void ChangeVolume(int delta)
        {
            int percent = Mathf.Clamp(Mathf.RoundToInt(GameSettings.Volume * 100f) + delta, 0, 100);
            GameSettings.SetVolume(percent / 100f);
            ShowVolume();
        }

        private void ShowVolume()
        {
            int percent = Mathf.RoundToInt(GameSettings.Volume * 100f);
            _volumeValue.text = $"{percent}%";
            _volumeFill.style.width = Length.Percent(percent);
        }

        private VisualElement BuildResolutionControl()
        {
            _resolutionChoice = FindCurrentResolutionChoice();

            var control = new VisualElement();
            control.AddToClassList("stepper");
            control.Add(StepButton("<", () => ChangeResolution(-1)));
            _resolutionValue = ModalUi.Text(string.Empty, "stepper__value");
            control.Add(_resolutionValue);
            control.Add(StepButton(">", () => ChangeResolution(1)));
            ShowResolution();
            return control;
        }

        private void ChangeResolution(int delta)
        {
            if (_resolutions.Count == 0) return;

            _resolutionChoice = (_resolutionChoice + delta + _resolutions.Count) % _resolutions.Count;
            var (width, height) = _resolutions[_resolutionChoice];
            GameSettings.SetResolution(width, height);
            ShowResolution();
        }

        private void ShowResolution()
        {
            if (_resolutions.Count == 0)
            {
                _resolutionValue.text = $"{Screen.width} x {Screen.height}";
                return;
            }

            var (width, height) = _resolutions[_resolutionChoice];
            _resolutionValue.text = $"{width} x {height}";
        }

        /// <summary>One entry per size (Screen.resolutions repeats sizes for every refresh rate).</summary>
        private void CollectResolutions()
        {
            var all = Screen.resolutions;
            for (int i = 0; i < all.Length; i++)
            {
                var size = (all[i].width, all[i].height);
                if (!_resolutions.Contains(size)) _resolutions.Add(size);
            }
        }

        private int FindCurrentResolutionChoice()
        {
            int width = GameSettings.ResolutionWidth > 0 ? GameSettings.ResolutionWidth : Screen.currentResolution.width;
            int height = GameSettings.ResolutionHeight > 0 ? GameSettings.ResolutionHeight : Screen.currentResolution.height;
            int index = _resolutions.IndexOf((width, height));
            return index >= 0 ? index : Mathf.Max(0, _resolutions.Count - 1);
        }

        private static VisualElement OnOff(bool initial, Action<bool> onChanged)
        {
            var control = new VisualElement();
            control.AddToClassList("segmented");
            var on = SegmentButton("On");
            var off = SegmentButton("Off");

            void Select(bool value, bool notify)
            {
                on.EnableInClassList("action-button--primary", value);
                off.EnableInClassList("action-button--primary", !value);
                if (notify) onChanged(value);
            }

            on.clicked += () => Select(true, notify: true);
            off.clicked += () => Select(false, notify: true);
            control.Add(on);
            control.Add(off);
            Select(initial, notify: false);
            return control;
        }

        private static Button SegmentButton(string text)
        {
            var button = new Button { text = text, focusable = false };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");
            button.AddToClassList("segmented__button");
            return button;
        }

        private static Button StepButton(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text, focusable = false };
            button.AddToClassList("action-button");
            button.AddToClassList("action-button--compact");
            button.AddToClassList("stepper__button");
            return button;
        }

        private static VisualElement Row(string label, VisualElement control)
        {
            var row = new VisualElement();
            row.AddToClassList("settings-row");
            row.Add(ModalUi.Text(label, "settings-label"));
            control.AddToClassList("settings-control");
            row.Add(control);
            return row;
        }
    }
}
