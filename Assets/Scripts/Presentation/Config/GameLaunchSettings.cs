using System.Collections.Generic;
using Core.Combat;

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
        public IReadOnlyList<FactionType> PlayerFactions { get; }
        public GameSpeed Speed { get; }
        public int MapSeed { get; }

        public GamePreset(IReadOnlyList<FactionType> playerFactions, GameSpeed speed, int mapSeed)
        {
            PlayerFactions = playerFactions;
            Speed = speed;
            MapSeed = mapSeed;
        }
    }

    /// <summary>
    /// Holds the game preset configured in the Main Menu until GameBootstrap consumes it.
    /// </summary>
    public static class GameLaunchSettings
    {
        public const int MinPlayers = 2;
        public const int MaxPlayers = 8;

        public static GamePreset PendingPreset { get; set; }

        public static (int ActionPoints, int VictoryPoints) GetSpeedValues(GameSpeed speed) => speed switch
        {
            GameSpeed.Fast => (5, 35),
            GameSpeed.Epic => (3, 75),
            _ => (4, 50)
        };

        public static int GetMaxCountForFaction(FactionType faction) => faction switch
        {
            FactionType.Militants => 2,
            FactionType.Zealots => 2,
            FactionType.Guilds => 2,
            FactionType.Guerrillas => 3,
            _ => 2
        };

        public static int CountFaction(IReadOnlyList<FactionType> factions, FactionType faction)
        {
            int count = 0;
            for (int i = 0; i < factions.Count; i++)
            {
                if (factions[i] == faction) count++;
            }

            return count;
        }

        public static bool CanAddFaction(IReadOnlyList<FactionType> factions, FactionType faction)
        {
            if (factions.Count >= MaxPlayers) return false;
            return CountFaction(factions, faction) < GetMaxCountForFaction(faction);
        }
    }
}
