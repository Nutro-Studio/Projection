using System;
using System.Collections.Generic;
using Presentation.Config;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Sound and display options. Built in code so the Main Menu and the in-game pause menu share it.
    /// </summary>
    public sealed class SettingsPanel
    {
        private readonly VisualElement _layer;
        private Action _onClosed;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public SettingsPanel(VisualElement root)
        {
            _layer = ModalUi.Layer();
            var card = ModalUi.Card("modal-card--narrow");
            card.style.width = 420;
            _layer.Add(card);

            card.Add(ModalUi.Text("Settings", "modal-title"));

            card.Add(ModalUi.Text("Sound", "modal-section"));
            var volume = new Slider(0f, 100f) { value = GameSettings.Volume * 100f, showInputField = false };
            volume.RegisterValueChangedCallback(evt => GameSettings.SetVolume(evt.newValue / 100f));
            card.Add(Row("Volume", volume));

            var mute = new Toggle { value = GameSettings.Muted };
            mute.RegisterValueChangedCallback(evt => GameSettings.SetMuted(evt.newValue));
            card.Add(Row("Mute", mute));

            card.Add(ModalUi.Text("Display", "modal-section"));
            var fullscreen = new Toggle { value = GameSettings.Fullscreen };
            fullscreen.RegisterValueChangedCallback(evt => GameSettings.SetFullscreen(evt.newValue));
            card.Add(Row("Fullscreen", fullscreen));

            card.Add(Row("Resolution", BuildResolutionDropdown()));

            var vsync = new Toggle { value = GameSettings.VSync };
            vsync.RegisterValueChangedCallback(evt => GameSettings.SetVSync(evt.newValue));
            card.Add(Row("VSync", vsync));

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

        private static VisualElement BuildResolutionDropdown()
        {
            var resolutions = Screen.resolutions;
            var choices = new List<string>(resolutions.Length + 1) { "Current" };
            for (int i = 0; i < resolutions.Length; i++)
            {
                var r = resolutions[i];
                choices.Add($"{r.width} x {r.height} @ {Mathf.RoundToInt((float)r.refreshRateRatio.value)} Hz");
            }

            int selected = GameSettings.ResolutionIndex >= 0 && GameSettings.ResolutionIndex < resolutions.Length
                ? GameSettings.ResolutionIndex + 1
                : 0;
            var dropdown = new DropdownField(choices, selected);
            dropdown.RegisterValueChangedCallback(_ => GameSettings.SetResolutionIndex(dropdown.index - 1));
            return dropdown;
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
