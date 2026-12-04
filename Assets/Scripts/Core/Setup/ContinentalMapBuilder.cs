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
            return CreatePlayers(
                new[] { FactionType.Militants, FactionType.Zealots, FactionType.Guerrillas, FactionType.Guilds },
                config);
        }

        public static PlayerProfile[] CreatePlayers(
            IReadOnlyList<FactionType> factions,
            GameBalanceConfig config = null)
        {
            var cfg = config ?? GameBalanceConfig.Default;
            var players = new PlayerProfile[factions.Count];
            var factionCounts = new Dictionary<FactionType, int>();
            for (int i = 0; i < factions.Count; i++)
            {
                var f = factions[i];
                factionCounts.TryGetValue(f, out int count);
                factionCounts[f] = count + 1;
                var nation = NationCatalog.DefaultForFaction(f, count);
                players[i] = CreatePlayer(i + 1, f, cfg.StartingGold, cfg.BaseActionPoints, nation);
            }

            return players;
        }

        public static PlayerProfile[] CreatePlayers(
            IReadOnlyList<NationId> nations,
            GameBalanceConfig config = null)
        {
            var cfg = config ?? GameBalanceConfig.Default;
            var players = new PlayerProfile[nations.Count];
            for (int i = 0; i < nations.Count; i++)
            {
                var def = NationCatalog.Get(nations[i]);
                players[i] = CreatePlayer(i + 1, def.Faction, cfg.StartingGold, cfg.BaseActionPoints, def.Id);
            }

            return players;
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

        private static PlayerProfile CreatePlayer(
            int playerId,
            FactionType faction,
            int startingGold,
            int actionPoints = PlayerProfile.BaseActionPoints,
            NationId? nation = null) =>
            new(playerId, faction, startingGold, 0, new List<UnitInstance>(), actionPoints, nation);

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