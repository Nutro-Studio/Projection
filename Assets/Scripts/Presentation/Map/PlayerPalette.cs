using System.Collections.Generic;
using Core.Crisis;
using Core.Setup;
using UnityEngine;

namespace Presentation.Map
{
    public static class PlayerPalette
    {
        public static readonly Color Neutral = new(0.48f, 0.50f, 0.53f);
        public static readonly Color NeutralSecondary = new(0.76f, 0.78f, 0.80f);

        private static readonly Dictionary<int, NationId> RegisteredNations = new();

        private static readonly Color[] FallbackPrimaryColors =
        {
            new(0.71f, 0.26f, 0.24f),
            new(0.79f, 0.64f, 0.15f),
            new(0.30f, 0.55f, 0.29f),
            new(0.24f, 0.49f, 0.69f),
            new(0.56f, 0.31f, 0.68f),
            new(0.82f, 0.44f, 0.18f),
            new(0.18f, 0.64f, 0.62f),
            new(0.76f, 0.34f, 0.56f),
            new(0.42f, 0.58f, 0.22f)
        };

        private static readonly Color[] FallbackSecondaryColors =
        {
            new(0.94f, 0.78f, 0.34f),
            new(0.18f, 0.68f, 0.72f),
            new(0.90f, 0.86f, 0.62f),
            new(0.86f, 0.88f, 0.94f),
            new(0.92f, 0.76f, 0.30f),
            new(0.24f, 0.56f, 0.64f),
            new(0.92f, 0.62f, 0.38f),
            new(0.94f, 0.82f, 0.48f),
            new(0.88f, 0.74f, 0.38f)
        };

        public static void RegisterPlayerNations(IReadOnlyList<PlayerProfile> players)
        {
            RegisteredNations.Clear();
            if (players == null) return;

            for (int i = 0; i < players.Count; i++)
            {
                RegisteredNations[players[i].PlayerId] = players[i].GetNationId();
            }
        }

        public static Color ForNation(NationId nationId)
        {
            var def = NationCatalog.Get(nationId);
            return new Color(def.PrimaryR, def.PrimaryG, def.PrimaryB);
        }

        public static Color ComplementaryForNation(NationId nationId)
        {
            var def = NationCatalog.Get(nationId);
            return new Color(def.SecondaryR, def.SecondaryG, def.SecondaryB);
        }

        public static Color ForPlayerId(int playerId)
        {
            if (playerId <= 0) return Neutral;
            if (RegisteredNations.TryGetValue(playerId, out var nationId))
            {
                return ForNation(nationId);
            }

            return FallbackPrimaryColors[(playerId - 1) % FallbackPrimaryColors.Length];
        }

        public static Color ComplementaryForPlayerId(int playerId)
        {
            if (playerId <= 0) return NeutralSecondary;
            if (RegisteredNations.TryGetValue(playerId, out var nationId))
            {
                return ComplementaryForNation(nationId);
            }

            return FallbackSecondaryColors[(playerId - 1) % FallbackSecondaryColors.Length];
        }
    }
}
