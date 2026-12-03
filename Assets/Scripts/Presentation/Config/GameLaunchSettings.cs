using System.Collections.Generic;
using Core.Combat;
using Core.Setup;
using UnityEngine;

namespace Presentation.Config
{
    public enum GameSpeed
    {
        Fast,
        Normal,
        Epic
    }

    public sealed class GamePreset
    {
        public IReadOnlyList<NationId> PlayerNations { get; }
        public IReadOnlyList<FactionType> PlayerFactions { get; }
        public IReadOnlyList<bool> PlayerIsAi { get; }
        public GameSpeed Speed { get; }
        public int MapSeed { get; }

        public GamePreset(
            IReadOnlyList<NationId> playerNations,
            GameSpeed speed,
            int mapSeed,
            IReadOnlyList<bool> playerIsAi = null)
        {
            PlayerNations = playerNations;
            var factions = new FactionType[playerNations.Count];
            for (int i = 0; i < playerNations.Count; i++)
            {
                factions[i] = NationCatalog.Get(playerNations[i]).Faction;
            }

            PlayerFactions = factions;
            Speed = speed;
            MapSeed = mapSeed;

            if (playerIsAi != null && playerIsAi.Count == playerNations.Count)
            {
                PlayerIsAi = playerIsAi;
            }
            else
            {
                var defaults = new bool[playerNations.Count];
                for (int i = 1; i < defaults.Length; i++) defaults[i] = true;
                PlayerIsAi = defaults;
            }
        }
    }

    /// <summary>
    /// Holds the game preset configured in the Main Menu until GameBootstrap consumes it.
    /// </summary>
    public static class GameLaunchSettings
    {
        public const int MinPlayers = 2;
        public const int MaxPlayers = 8;
        private const string ShowTutorialPrefKey = "Projection_ShowTutorial";

        public static GamePreset PendingPreset { get; set; }

        public static bool ShowTutorial
        {
            get => PlayerPrefs.GetInt(ShowTutorialPrefKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(ShowTutorialPrefKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        public static (int ActionPoints, int VictoryPoints) GetSpeedValues(GameSpeed speed) => speed switch
        {
            GameSpeed.Fast => (5, 85),
            GameSpeed.Epic => (3, 220),
            _ => (4, 140)
        };

        public static bool CanAddNation(IReadOnlyList<NationId> nations, NationId candidate)
        {
            if (nations.Count >= MaxPlayers) return false;
            return !ContainsNation(nations, candidate);
        }

        public static bool ContainsNation(IReadOnlyList<NationId> nations, NationId target)
        {
            for (int i = 0; i < nations.Count; i++)
            {
                if (nations[i] == target) return true;
            }

            return false;
        }

        public static int CountFaction(IReadOnlyList<NationId> nations, FactionType faction)
        {
            int count = 0;
            for (int i = 0; i < nations.Count; i++)
            {
                if (NationCatalog.Get(nations[i]).Faction == faction) count++;
            }

            return count;
        }
    }
}
