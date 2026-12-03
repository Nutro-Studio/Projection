using System.Collections.Generic;
using Core.Crisis;
using Core.Simulation;
using Presentation.Map;
using UnityEngine.UIElements;

namespace Presentation.Hud
{
    /// <summary>
    /// Leaderboard of every player (colour, faction, VP, provinces), sorted by VP.
    /// Used as the in-game standings panel and on the victory screen.
    /// </summary>
    public sealed class StandingsView
    {
        private const int MaxPlayerId = 16;

        private readonly VisualElement _rows;

        public VisualElement Root { get; }

        public StandingsView(string title, string extraClass = null)
        {
            Root = new VisualElement();
            if (extraClass != null) Root.AddToClassList(extraClass);
            Root.pickingMode = PickingMode.Ignore;
            Root.Add(ModalUi.Text(title, "standings-title"));
            _rows = new VisualElement { pickingMode = PickingMode.Ignore };
            Root.Add(_rows);
        }

        public void Refresh(GameSession session)
        {
            _rows.Clear();
            var players = SortedPlayers(session);
            int currentId = session.CurrentPlayer.PlayerId;
            int target = session.Config.VictoryPointsThreshold;

            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("standings-row");
                if (player.PlayerId == currentId && !session.IsGameOver) row.AddToClassList("standings-row--current");

                var swatch = new VisualElement();
                swatch.AddToClassList("legend-swatch");
                swatch.style.backgroundColor = PlayerPalette.ForPlayerId(player.PlayerId);
                row.Add(swatch);

                row.Add(ModalUi.Text($"P{player.PlayerId} {HudText.Faction(player.Faction)}", "standings-name"));
                var provinces = ModalUi.Text($"{CountProvinces(session, player.PlayerId)} prov", "standings-value");
                provinces.AddToClassList("standings-value--muted");
                row.Add(provinces);
                row.Add(ModalUi.Text($"{player.VictoryPoints}/{target}", "standings-value"));
                _rows.Add(row);
            }
        }

        public static List<PlayerProfile> SortedPlayers(GameSession session)
        {
            var players = new List<PlayerProfile>();
            for (int id = 1; id <= MaxPlayerId; id++)
            {
                var player = session.GetPlayer(id);
                if (player != null) players.Add(player);
            }

            players.Sort((a, b) => b.VictoryPoints != a.VictoryPoints
                ? b.VictoryPoints.CompareTo(a.VictoryPoints)
                : a.PlayerId.CompareTo(b.PlayerId));
            return players;
        }

        private static int CountProvinces(GameSession session, int playerId)
        {
            int count = 0;
            var provinces = session.Provinces;
            for (int i = 0; i < provinces.Count; i++)
            {
                if (provinces[i].OwnerId == playerId) count++;
            }

            return count;
        }
    }
}
