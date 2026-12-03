using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Short rules, controls and map legend for new players, split into tabs so each page fits
    /// on screen. Shared by the Main Menu and the HUD.
    /// </summary>
    public sealed class HowToPlayPanel
    {
        private static readonly string[] TabNames = { "Basics", "Factions", "Legend", "Controls" };

        private readonly VisualElement _layer;
        private readonly ScrollView _page;
        private readonly Button[] _tabs = new Button[TabNames.Length];
        private IReadOnlyList<(string Label, Color Color)> _players;
        private int _activeTab;
        private Action _onClosed;

        public bool IsOpen => _layer.style.display == DisplayStyle.Flex;

        public HowToPlayPanel(VisualElement root)
        {
            _layer = ModalUi.Layer();
            var card = ModalUi.Card("modal-card--wide", "htp-card");
            _layer.Add(card);

            card.Add(ModalUi.Text("How to Play", "modal-title"));

            var tabRow = new VisualElement();
            tabRow.AddToClassList("tab-row");
            for (int i = 0; i < TabNames.Length; i++)
            {
                int index = i;
                var tab = new Button(() => ShowTab(index)) { text = TabNames[i], focusable = false };
                tab.AddToClassList("action-button");
                tab.AddToClassList("action-button--compact");
                tab.AddToClassList("tab-button");
                tabRow.Add(tab);
                _tabs[i] = tab;
            }

            card.Add(tabRow);

            _page = new ScrollView(ScrollViewMode.Vertical);
            _page.AddToClassList("modal-scroll");
            _page.AddToClassList("htp-page");
            _page.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            card.Add(_page);

            var buttons = new VisualElement();
            buttons.AddToClassList("modal-buttons");
            buttons.Add(ModalUi.Button("Got it", Close, primary: true));
            card.Add(buttons);

            root.Add(_layer);
            ShowTab(0);
        }

        /// <summary>Player colours for the Legend tab; omitted when null or empty (Main Menu).</summary>
        public void SetPlayerLegend(IReadOnlyList<(string Label, Color Color)> players)
        {
            _players = players;
            if (IsOpen && _activeTab == 2) ShowTab(2);
        }

        public void Open(Action onClosed = null)
        {
            _onClosed = onClosed;
            ShowTab(0);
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

        private void ShowTab(int index)
        {
            _activeTab = index;
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].EnableInClassList("action-button--primary", i == index);
            }

            _page.Clear();
            _page.scrollOffset = Vector2.zero;
            switch (index)
            {
                case 0:
                    Term("Goal", "First player to reach the VP target in the top bar wins.");
                    Term("Actions", "Every action costs 1 Action Point (AP).");
                    Term("Moving", "Click your units, then a neighbouring province. Each unit moves once per turn.");
                    Term("Income", "Gold and VP arrive at the end of your turn.");
                    Term("Control", "The strongest player in a province owns it. A tie makes it neutral.");
                    Term("Battle", "Move into an enemy province, then press Attack. 3 dice each (0-3). A fort gives +1 HP.");
                    Term("Crisis", "Below 3 provinces you become Guerrillas: gold lost, -20% VP.");
                    Term("Revolution", "Top-bar button: change faction, capitulate or ascend.");
                    break;
                case 1:
                    Term("Militants", "Soldiers and forts. VP for holding land.");
                    Term("Zealots", "Missionaries and churches. Convert enemy units.");
                    Term("Guerrillas", "No land of their own. Hidden cells grow into open rebellions.");
                    Term("Hidden cells", "Undercover Guerrilla units can't be attacked. Once the rebellion is open, Militants can use Martial Law.");
                    Term("Guilds", "Traders, trading posts and caravans. Win through trade.");
                    Section("Caravans (Guilds)");
                    Term("Start", "Select a ready Trader standing on a Trading Post and press Start Caravan.");
                    Term("Route", "Click neighbouring provinces one by one, never the same one twice. The route must end on another Trading Post.");
                    Term("Travel", "The caravan moves 2 provinces per turn: press Send Caravan, then Move Caravan (1 AP) on later turns.");
                    Term("Tolls", "Each province of another player you enter costs 1G, paid to its owner.");
                    Term("Profit", "On arrival you earn 2G per province travelled. Routes of 3+ provinces also give VP.");
                    break;
                case 2:
                    if (_players != null && _players.Count > 0)
                    {
                        Section("Players");
                        for (int i = 0; i < _players.Count; i++) Swatch(_players[i].Color, _players[i].Label);
                    }

                    Section("Units");
                    Icon("legend-icon--soldier", "Soldiers", tint: true);
                    Icon("legend-icon--missionary", "Missionaries", tint: true);
                    Icon("legend-icon--trader", "Traders", tint: true);
                    Section("Buildings and tokens");
                    Icon("legend-icon--fort", "Fort: +1 HP to defenders");
                    Icon("legend-icon--church", "Church");
                    Icon("legend-icon--post", "Trading Post");
                    Icon("legend-icon--presence", "Religious presence", tint: true);
                    Icon("legend-icon--cell", "Hidden Guerrilla cell (only its owner sees it)");
                    Icon("legend-icon--rebellion", "Open rebellion", tint: true);
                    break;
                default:
                    Term("Left click", "Select a province or your units");
                    Term("Drag / WASD", "Move the map");
                    Term("Wheel / + -", "Zoom");
                    Term("Space", "End turn (press twice if you still have AP)");
                    Term("Enter", "Start your turn on the hand-off screen");
                    Term("Esc", "Cancel a move, or open the menu");
                    break;
            }
        }

        private void Section(string title) => _page.Add(ModalUi.Text(title, "modal-section"));

        private void Term(string term, string description)
        {
            var row = new VisualElement();
            row.AddToClassList("htp-row");
            row.Add(ModalUi.Text(term, "htp-term"));
            row.Add(ModalUi.Text(description, "htp-desc"));
            _page.Add(row);
        }

        private void Swatch(Color color, string text)
        {
            var row = new VisualElement();
            row.AddToClassList("legend-row");
            var swatch = new VisualElement();
            swatch.AddToClassList("legend-swatch");
            swatch.style.backgroundColor = color;
            row.Add(swatch);
            row.Add(ModalUi.Text(text, "legend-text"));
            _page.Add(row);
        }

        private void Icon(string iconClass, string text, bool tint = false)
        {
            var row = new VisualElement();
            row.AddToClassList("legend-row");
            var icon = new VisualElement();
            icon.AddToClassList("legend-icon");
            icon.AddToClassList(iconClass);
            if (tint) icon.AddToClassList("legend-icon--tint");
            row.Add(icon);
            row.Add(ModalUi.Text(text, "legend-text"));
            _page.Add(row);
        }
    }
}
