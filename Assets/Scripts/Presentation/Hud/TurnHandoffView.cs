using System;
using Core.Crisis;
using Presentation.Map;
using UnityEngine;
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
        private readonly VisualElement _card;
        private readonly VisualElement _stripe;
        private readonly Label _player;
        private readonly Label _faction;
        private readonly Label _subtitle;
        private Action _onStarted;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public TurnHandoffView(VisualElement root)
        {
            _layer = ModalUi.Layer("handoff-layer");
            var card = ModalUi.Card("handoff-card");
            _card = card;
            _layer.Add(card);

            _stripe = new VisualElement();
            _stripe.AddToClassList("handoff-stripe");
            card.Add(_stripe);
            _player = ModalUi.Text(string.Empty, "handoff-player");
            card.Add(_player);
            _faction = ModalUi.Text(string.Empty, "handoff-faction");
            card.Add(_faction);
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
            _card.style.borderTopColor = color;
            _card.style.borderBottomColor = color;
            _card.style.borderLeftColor = color;
            _card.style.borderRightColor = color;
            _player.style.color = Color.Lerp(color, Color.white, 0.25f);
            _player.text = $"Next: Player {player.PlayerId}";
            _faction.text = HudText.Faction(player.Faction);
            _subtitle.text = isSetup
                ? "Setup phase. Hand the device over, then press Start."
                : $"Turn {turnNumber}. Hand the device over, then press Start.";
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
