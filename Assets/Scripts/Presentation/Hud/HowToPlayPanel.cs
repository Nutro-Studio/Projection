using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Short rules, controls and map legend for new players. Shared by the Main Menu and the HUD.
    /// </summary>
    public sealed class HowToPlayPanel
    {
        private readonly VisualElement _layer;
        private readonly VisualElement _playerLegend;
        private readonly Label _playerLegendTitle;
        private Action _onClosed;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public HowToPlayPanel(VisualElement root)
        {
            _layer = ModalUi.Layer();
            var card = ModalUi.Card("modal-card--wide");
            _layer.Add(card);

            card.Add(ModalUi.Text("How to Play", "modal-title"));

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("modal-scroll");
            card.Add(scroll);

            Section(scroll, "Goal",
                "Be the first to reach the Victory Point (VP) target shown in the top bar. " +
                "Players take turns on the same computer (hotseat).");

            Section(scroll, "Your turn",
                "Every action costs 1 Action Point (AP). Click a province to see what you can do there, " +
                "click your units to move them to a neighbouring province. Each unit moves once per turn. " +
                "When you are done, press End turn (or Space twice). Gold and VP income arrive at the end of your turn.");

            Section(scroll, "Control and battles",
                "A province belongs to whoever is strongest there (armies, fort, church, trading post). " +
                "Equal strength leaves it neutral. Moving next to an enemy does not start a fight: " +
                "move into their province, then press Attack. Both sides roll 3 dice (0-3 each); " +
                "the attacker keeps the higher roll, the defender the lower. A fort gives +1 HP.");

            Section(scroll, "Factions",
                "Militants: soldiers and forts, VP for land.\n" +
                "Zealots: missionaries, churches and conversion of enemy units.\n" +
                "Guerrillas: hidden cells that turn into open rebellions.\n" +
                "Guilds: traders, trading posts and caravans.");

            Section(scroll, "Crisis",
                "Drop below 3 provinces and your faction collapses into Guerrillas (treasury lost, -20% VP). " +
                "The Revolution button in the top bar offers voluntary shifts, capitulation and ascension.");

            _playerLegendTitle = ModalUi.Text("Player colours", "modal-section");
            scroll.Add(_playerLegendTitle);
            _playerLegend = new VisualElement();
            scroll.Add(_playerLegend);

            scroll.Add(ModalUi.Text("Map symbols", "modal-section"));
            Legend(scroll, "legend-icon--soldier", "Soldiers", tint: true);
            Legend(scroll, "legend-icon--missionary", "Missionaries", tint: true);
            Legend(scroll, "legend-icon--trader", "Traders", tint: true);
            Legend(scroll, "legend-icon--fort", "Fort (+1 HP to defenders)");
            Legend(scroll, "legend-icon--church", "Church");
            Legend(scroll, "legend-icon--post", "Trading Post");
            Legend(scroll, "legend-icon--presence", "Religious presence", tint: true);
            Legend(scroll, "legend-icon--cell", "Undercover Guerrilla cell (only its owner sees it)");
            Legend(scroll, "legend-icon--rebellion", "Open rebellion", tint: true);

            scroll.Add(ModalUi.Text("Controls", "modal-section"));
            scroll.Add(ModalUi.Text(
                "Left click: select province / units   Drag or WASD / arrows: move the map\n" +
                "Mouse wheel or +/-: zoom   Space twice: end turn   Esc: cancel / pause menu"));

            var buttons = new VisualElement();
            buttons.AddToClassList("modal-buttons");
            buttons.Add(ModalUi.Button("Got it", Close, primary: true));
            card.Add(buttons);

            SetPlayerLegend(null);
            root.Add(_layer);
        }

        /// <summary>Lists the colour of every player in the current game; hidden when null or empty.</summary>
        public void SetPlayerLegend(IReadOnlyList<(string Label, Color Color)> players)
        {
            _playerLegend.Clear();
            bool any = players != null && players.Count > 0;
            ModalUi.Show(_playerLegendTitle, any);
            if (!any) return;

            for (int i = 0; i < players.Count; i++)
            {
                var row = new VisualElement();
                row.AddToClassList("legend-row");
                var swatch = new VisualElement();
                swatch.AddToClassList("legend-swatch");
                swatch.style.backgroundColor = players[i].Color;
                row.Add(swatch);
                row.Add(ModalUi.Text(players[i].Label, "legend-text"));
                _playerLegend.Add(row);
            }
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

        private static void Section(VisualElement parent, string title, string body)
        {
            parent.Add(ModalUi.Text(title, "modal-section"));
            parent.Add(ModalUi.Text(body));
        }

        private static void Legend(VisualElement parent, string iconClass, string text, bool tint = false)
        {
            var row = new VisualElement();
            row.AddToClassList("legend-row");
            var icon = new VisualElement();
            icon.AddToClassList("legend-icon");
            icon.AddToClassList(iconClass);
            if (tint) icon.AddToClassList("legend-icon--tint");
            row.Add(icon);
            row.Add(ModalUi.Text(text, "legend-text"));
            parent.Add(row);
        }
    }
}
