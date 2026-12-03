using System;
using Core.Crisis;
using Presentation.Map;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Opaque "pass the device" screen shown whenever the active player changes, so in hotseat
    /// the next player's fog of war and hidden units stay covered until they press Start.
    /// </summary>
    public sealed class TurnHandoffView
    {
        private readonly VisualElement _layer;
        private readonly VisualElement _stripe;
        private readonly Label _player;
        private readonly Label _subtitle;
        private Action _onStarted;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public TurnHandoffView(VisualElement root)
        {
            _layer = ModalUi.Layer("handoff-layer");
            var card = ModalUi.Card("handoff-card");
            _layer.Add(card);

            _stripe = new VisualElement();
            _stripe.AddToClassList("handoff-stripe");
            card.Add(_stripe);
            _player = ModalUi.Text(string.Empty, "handoff-player");
            card.Add(_player);
            _subtitle = ModalUi.Text(string.Empty, "handoff-subtitle");
            card.Add(_subtitle);
            card.Add(ModalUi.Button("Start turn (Enter)", Start, primary: true));

            root.Add(_layer);
        }

        public void Show(PlayerProfile player, int turnNumber, bool isSetup, Action onStarted = null)
        {
            _onStarted = onStarted;
            var color = PlayerPalette.ForPlayerId(player.PlayerId);
            _stripe.style.backgroundColor = color;
            _player.style.color = color;
            _player.text = HudText.Player(player);
            _subtitle.text = isSetup
                ? $"Setup. Pass the device to Player {player.PlayerId}, then press Start."
                : $"Turn {turnNumber}. Pass the device to Player {player.PlayerId}, then press Start.";
            _layer.BringToFront();
            ModalUi.Show(_layer, true);
        }

        public void Start()
        {
            if (!IsOpen) return;
            ModalUi.Show(_layer, false);
            var callback = _onStarted;
            _onStarted = null;
            callback?.Invoke();
        }
    }
}
