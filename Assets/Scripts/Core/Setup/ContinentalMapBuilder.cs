using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;

namespace Core.Setup
{
    /// <summary>
    /// Builds the starting players and randomly generated 21-province continental map graph.
    /// </summary>
    public static class ContinentalMapBuilder
    {
        public const int MilitantsPlayerId = 1;
        public const int ZealotsPlayerId = 2;
        public const int GuerrillasPlayerId = 3;
        public const int GuildsPlayerId = 4;

        public const int ContinentalProvinceCount = 21;
        public const int StartingLandedProvincesPerFaction = 8;

        public static PlayerProfile[] CreatePlayers(GameBalanceConfig config = null)
        {
            var cfg = config ?? GameBalanceConfig.Default;
            return new[]
            {
                CreatePlayer(MilitantsPlayerId, FactionType.Militants, cfg.StartingGold),
                CreatePlayer(ZealotsPlayerId, FactionType.Zealots, cfg.StartingGold),
                CreatePlayer(GuerrillasPlayerId, FactionType.Guerrillas, cfg.StartingGold),
                CreatePlayer(GuildsPlayerId, FactionType.Guilds, cfg.StartingGold)
            };
        }

        public static GeneratedMap GenerateRandomMap21(Random rng = null) =>
            RandomMapGenerator.Generate21(rng);

        public static ProvinceSeed[] CreateContinentalMap21(Random rng = null) =>
            RandomMapGenerator.Generate21(rng).Seeds;

        public static List<ProvinceState> BuildProvinces(
            IReadOnlyList<ProvinceSeed> seeds,
            IReadOnlyList<PlayerProfile> players)
        {
            var provinces = new List<ProvinceState>(seeds.Count);
            int nextUnitId = 0;
            for (int i = 0; i < seeds.Count; i++)
            {
                var seed = seeds[i];
                var faction = FactionOf(players, seed.OwnerId);

                var units = new List<UnitInstance>(
                    seed.RegularUnits + seed.Missionaries + seed.Traders + seed.RebellionUnits);

                for (int u = 0; u < seed.RegularUnits; u++)
                {
                    units.Add(new UnitInstance(nextUnitId++, seed.OwnerId, faction, UnitType.RegularMilitary, 1, 1));
                }

                for (int u = 0; u < seed.Missionaries; u++)
                {
                    units.Add(new UnitInstance(nextUnitId++, seed.OwnerId, faction, UnitType.Missionary, 1, 1));
                }

                for (int u = 0; u < seed.Traders; u++)
                {
                    units.Add(new UnitInstance(nextUnitId++, GuildsPlayerId, FactionType.Guilds, UnitType.Trader, 1,
                        1));
                }

                for (int u = 0; u < seed.RebellionUnits; u++)
                {
                    int rebelOwner = seed.RebellionCellOwnerId != ProvinceSeed.NoRebellionCell
                        ? seed.RebellionCellOwnerId
                        : GuerrillasPlayerId;
                    units.Add(new UnitInstance(nextUnitId++, rebelOwner, FactionType.Guerrillas,
                        UnitType.RegularMilitary, 1, 1));
                }

                var presence = seed.HasPresenceToken && seed.OwnerId != ProvinceState.NeutralOwner
                    ? new ReligiousPresenceToken(seed.OwnerId)
                    : null;

                var cell = seed.RebellionCellOwnerId == ProvinceSeed.NoRebellionCell
                    ? null
                    : new RebellionCell(seed.RebellionCellOwnerId, false);

                provinces.Add(new ProvinceState(seed.Id, seed.Name, seed.HasFort, seed.Neighbours, seed.OwnerId, units,
                    seed.HasChurch ? seed.OwnerId : ProvinceState.NoChurch, presence, cell, seed.TradingPostOwnerId));
            }

            return provinces;
        }

        private static PlayerProfile CreatePlayer(int playerId, FactionType faction, int startingGold) =>
            new(playerId, faction, startingGold, 0, new List<UnitInstance>());

        private static FactionType FactionOf(IReadOnlyList<PlayerProfile> players, int playerId)
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (players[i].PlayerId == playerId) return players[i].Faction;
            }

            return FactionType.Guerrillas;
        }
    }
}