using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Setup;
using Core.Simulation;

namespace Core.Actions
{
    internal sealed class SetupHandler
    {
        private readonly GameSessionState _state;
        private readonly Random _nameRng = new();
        private readonly HashSet<string> _usedSettlementNames = new();
        private bool _guildAutoPostsPrepared;

        public SetupHandler(GameSessionState state)
        {
            _state = state;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                string name = _state.Provinces[i].Name;
                if (!string.IsNullOrEmpty(name)) _usedSettlementNames.Add(name);
            }
            if (!IsSetupComplete)
            {
                SyncInitialSetupState();
            }
        }

        public bool IsSetupComplete => _state.SetupPhase == SetupPhase.Completed;

        public bool IsValidSetupTarget(int provinceId)
        {
            if (provinceId < 0 || provinceId >= _state.Provinces.Length) return false;

            var province = _state.Provinces[provinceId];
            switch (_state.SetupPhase)
            {
                case SetupPhase.MilitantCapital:
                case SetupPhase.ZealotCapital:
                    return (_state.EdgeProvinceIds.Contains(provinceId) || !HasAnyNeutralEdgeProvince())
                           && province.OwnerId == ProvinceState.NeutralOwner;

                case SetupPhase.GuerrillaCell:
                    if (province.GetRebellionCell(_state.CurrentPlayer.PlayerId) != null) return false;
                    if (province.OwnerId == ProvinceState.NeutralOwner) return false;
                    if (HasAvailableLandedNonCapitalProvince())
                    {
                        return !_state.SetupCapitalIds.Contains(provinceId);
                    }

                    return true;

                case SetupPhase.GuildTradingPost:
                    if (province.OwnerId == ProvinceState.NeutralOwner) return false;
                    if (province.HasTradingPostOwnedBy(_state.CurrentPlayer.PlayerId)) return false;
                    if (ProvinceVisibility.HasAdjacentTradingPost(
                            _state.Provinces, provinceId, _state.CurrentPlayer.PlayerId))
                    {
                        return false;
                    }

                    return HasAvailableUnpostedCapital()
                        ? _state.SetupCapitalIds.Contains(provinceId)
                        : true;

                case SetupPhase.GuildTrader:
                    return province.HasTradingPostOwnedBy(_state.CurrentPlayer.PlayerId);

                default:
                    return false;
            }
        }

        public ActionResult SelectSetupProvince(int provinceId)
        {
            if (IsSetupComplete) return ActionResult.InvalidSetupTarget;
            if (!IsValidSetupTarget(provinceId)) return ActionResult.InvalidSetupTarget;

            switch (_state.SetupPhase)
            {
                case SetupPhase.MilitantCapital:
                    ExecuteMilitantCapitalSelection(provinceId);
                    AdvanceSetupStep();
                    break;
                case SetupPhase.ZealotCapital:
                    ExecuteZealotCapitalSelection(provinceId);
                    AdvanceSetupStep();
                    break;
                case SetupPhase.GuerrillaCell:
                    ExecuteGuerrillaCellSelection(provinceId);
                    AdvanceSetupStep();
                    break;
                case SetupPhase.GuildTradingPost:
                    ExecuteGuildTradingPostSelection(provinceId);
                    break;
                case SetupPhase.GuildTrader:
                    ExecuteGuildTraderSelection(provinceId);
                    AdvanceSetupStep();
                    break;
            }

            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private void SyncInitialSetupState()
        {
            var order = BuildSetupOrder();
            if (order.Count == 0)
            {
                CompleteSetup();
                return;
            }

            _state.SetupCursor = 0;
            ApplySetupStep(order, 0);
        }

        private void AdvanceSetupStep()
        {
            var order = BuildSetupOrder();
            _state.SetupCursor++;
            if (_state.SetupCursor >= order.Count)
            {
                CompleteSetup();
                return;
            }

            ApplySetupStep(order, _state.SetupCursor);
        }

        private void ApplySetupStep(List<int> order, int cursor)
        {
            int playerIdx = order[cursor];
            _state.CurrentPlayerIndex = playerIdx;
            var player = _state.Players[playerIdx];

            switch (player.Faction)
            {
                case FactionType.Militants:
                    _state.SetupPhase = SetupPhase.MilitantCapital;
                    break;
                case FactionType.Zealots:
                    _state.SetupPhase = SetupPhase.ZealotCapital;
                    break;
                case FactionType.Guerrillas:
                    _state.SetupPhase = SetupPhase.GuerrillaCell;
                    break;
                case FactionType.Guilds:
                    if (_state.SetupCapitalIds.Count > 2)
                    {
                        if (CountOwnedTradingPosts(player.PlayerId) < _state.Config.StartingTradingPostCount
                            && HasAnyUnpostedProvince())
                        {
                            _state.SetupPhase = SetupPhase.GuildTradingPost;
                        }
                        else
                        {
                            _state.SetupPhase = SetupPhase.GuildTrader;
                        }
                    }
                    else
                    {
                        if (!_guildAutoPostsPrepared)
                        {
                            PrepareAutoGuildTradingPosts();
                        }

                        _state.SetupPhase = SetupPhase.GuildTrader;
                    }

                    break;
                default:
                    _state.SetupPhase = SetupPhase.Completed;
                    break;
            }
        }

        private void CompleteSetup()
        {
            _state.SetupPhase = SetupPhase.Completed;
            _state.TurnNumber = 1;
            _state.CurrentPlayerIndex = 0;
            _state.Players[_state.CurrentPlayerIndex] =
                _state.CurrentPlayer with { ActionPoints = _state.Config.BaseActionPoints };
        }

        private void ExecuteMilitantCapitalSelection(int capitalId)
        {
            int militantId = _state.CurrentPlayer.PlayerId;
            if (_state.MilitantCapitalId < 0) _state.MilitantCapitalId = capitalId;
            _state.SetupCapitalIds.Add(capitalId);
            _state.PlayerCapitalIds[militantId] = capitalId;

            var capital = _state.Provinces[capitalId];
            var units = new List<UnitInstance>(capital.Units)
            {
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
            };

            string capitalName = GetFixedCapitalName(_state.CurrentPlayer);
            _usedSettlementNames.Add(capitalName);
            _state.SetProvince(capital.WithName(capitalName).WithFort(true).WithOccupation(militantId, units));
            ClaimStartingProvinces(capitalId, militantId);
        }

        private void ExecuteZealotCapitalSelection(int capitalId)
        {
            int zealotId = _state.CurrentPlayer.PlayerId;
            if (_state.ZealotCapitalId < 0) _state.ZealotCapitalId = capitalId;
            _state.SetupCapitalIds.Add(capitalId);
            _state.PlayerCapitalIds[zealotId] = capitalId;

            var capital = _state.Provinces[capitalId];
            var units = new List<UnitInstance>(capital.Units)
            {
                new(_state.NextUnitId++, zealotId, FactionType.Zealots, UnitType.Missionary, 1, 1)
            };

            string capitalName = GetFixedCapitalName(_state.CurrentPlayer);
            _usedSettlementNames.Add(capitalName);
            _state.SetProvince(capital
                .WithName(capitalName)
                .WithChurch(zealotId)
                .WithPresence(new ReligiousPresenceToken(zealotId))
                .WithOccupation(zealotId, units));
            ClaimStartingProvinces(capitalId, zealotId);
        }

        private void ClaimStartingProvinces(int capitalId, int ownerId)
        {
            int totalLanded = CountLandedPlayers();
            int provincesPerLanded = totalLanded <= 2
                ? ContinentalMapBuilder.StartingLandedProvincesPerFaction
                : Math.Max(3, 18 / totalLanded);
            int remainingLanded = CountRemainingLandedAfterCursor();

            ClaimNearestNeutralProvinces(
                capitalId,
                ownerId,
                provincesPerLanded - 1,
                minNeutralEdgesToPreserve: remainingLanded);
        }

        private void ExecuteGuerrillaCellSelection(int provinceId)
        {
            int guerrillaId = _state.CurrentPlayer.PlayerId;
            var province = _state.Provinces[provinceId];
            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, guerrillaId, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1)
            };

            _state.SetProvinceDirect(province
                .WithUpsertedRebellionCell(new RebellionCell(guerrillaId, false))
                .WithUnits(units));
        }

        private void ExecuteGuildTradingPostSelection(int provinceId)
        {
            int guildId = _state.CurrentPlayer.PlayerId;
            var province = _state.Provinces[provinceId];
            _state.SetProvinceDirect(province.WithAddedTradingPost(guildId));

            if (CountOwnedTradingPosts(guildId) >= _state.Config.StartingTradingPostCount
                || !HasAnyUnpostedProvince())
            {
                _state.SetupPhase = SetupPhase.GuildTrader;
            }
        }

        private void PrepareAutoGuildTradingPosts()
        {
            _guildAutoPostsPrepared = true;

            var guildPlayerIds = new List<int>();
            for (int i = 0; i < _state.Players.Length; i++)
            {
                if (_state.Players[i].Faction == FactionType.Guilds)
                {
                    guildPlayerIds.Add(_state.Players[i].PlayerId);
                }
            }

            if (guildPlayerIds.Count == 0) return;

            var candidates = new List<int>();
            foreach (int capId in _state.SetupCapitalIds)
            {
                if (!_state.Provinces[capId].HasTradingPost) candidates.Add(capId);
            }

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (!_state.Provinces[i].HasTradingPost && !candidates.Contains(i))
                {
                    candidates.Add(i);
                }
            }

            for (int g = 0; g < guildPlayerIds.Count; g++)
            {
                int guildId = guildPlayerIds[g];
                int placed = 0;
                for (int c = 0; c < candidates.Count && placed < _state.Config.StartingTradingPostCount; c++)
                {
                    int pid = candidates[c];
                    if (_state.Provinces[pid].HasTradingPostOwnedBy(guildId)) continue;
                    if (ProvinceVisibility.HasAdjacentTradingPost(_state.Provinces, pid, guildId)) continue;
                    _state.SetProvinceDirect(_state.Provinces[pid].WithAddedTradingPost(guildId));
                    placed++;
                }
            }
        }

        private void ExecuteGuildTraderSelection(int provinceId)
        {
            int guildsId = _state.CurrentPlayer.PlayerId;
            var province = _state.Provinces[provinceId];
            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, guildsId, FactionType.Guilds, UnitType.Trader, 1, 1)
            };

            _state.SetProvinceDirect(province.WithUnits(units));
        }

        /// <summary>
        /// Preserves player list order within two groups: landed players first (Militants/Zealots),
        /// then unlanded players (Guerrillas/Guilds).
        /// </summary>
        private List<int> BuildSetupOrder()
        {
            var order = new List<int>(_state.Players.Length);

            for (int i = 0; i < _state.Players.Length; i++)
            {
                var f = _state.Players[i].Faction;
                if (f == FactionType.Militants || f == FactionType.Zealots)
                {
                    order.Add(i);
                }
            }

            for (int i = 0; i < _state.Players.Length; i++)
            {
                var f = _state.Players[i].Faction;
                if (f == FactionType.Guerrillas || f == FactionType.Guilds)
                {
                    order.Add(i);
                }
            }

            return order;
        }

        private int CountOwnedTradingPosts(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.Provinces[i].HasTradingPostOwnedBy(playerId)) count++;
            }

            return count;
        }

        private bool HasAvailableUnpostedCapital()
        {
            int playerId = _state.CurrentPlayer.PlayerId;
            foreach (int capId in _state.SetupCapitalIds)
            {
                if (!_state.Provinces[capId].HasTradingPostOwnedBy(playerId)
                    && !ProvinceVisibility.HasAdjacentTradingPost(_state.Provinces, capId, playerId))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasAnyUnpostedProvince()
        {
            int playerId = _state.CurrentPlayer.PlayerId;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (!_state.Provinces[i].HasTradingPostOwnedBy(playerId)
                    && !ProvinceVisibility.HasAdjacentTradingPost(_state.Provinces, i, playerId))
                {
                    return true;
                }
            }

            return false;
        }

        private int CountLandedPlayers()
        {
            int count = 0;
            for (int i = 0; i < _state.Players.Length; i++)
            {
                var f = _state.Players[i].Faction;
                if (f == FactionType.Militants || f == FactionType.Zealots) count++;
            }

            return count;
        }

        private int CountRemainingLandedAfterCursor()
        {
            var order = BuildSetupOrder();
            int remaining = 0;
            for (int i = _state.SetupCursor + 1; i < order.Count; i++)
            {
                var f = _state.Players[order[i]].Faction;
                if (f == FactionType.Militants || f == FactionType.Zealots) remaining++;
            }

            return remaining;
        }

        private bool HasAnyNeutralEdgeProvince()
        {
            foreach (int edgeId in _state.EdgeProvinceIds)
            {
                if (_state.Provinces[edgeId].OwnerId == ProvinceState.NeutralOwner) return true;
            }

            return false;
        }

        private bool HasAvailableLandedNonCapitalProvince()
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                if (p.OwnerId != ProvinceState.NeutralOwner
                    && !_state.SetupCapitalIds.Contains(i)
                    && p.RebellionCell == null)
                {
                    return true;
                }
            }

            return false;
        }

        private void ClaimNearestNeutralProvinces(
            int startId,
            int ownerId,
            int targetCount,
            int minNeutralEdgesToPreserve)
        {
            if (targetCount <= 0) return;

            int neutralEdgeRemaining = 0;
            if (minNeutralEdgesToPreserve > 0)
            {
                foreach (int edgeId in _state.EdgeProvinceIds)
                {
                    if (_state.Provinces[edgeId].OwnerId == ProvinceState.NeutralOwner)
                    {
                        neutralEdgeRemaining++;
                    }
                }
            }

            var visited = new bool[_state.Provinces.Length];
            var queue = new Queue<int>();
            visited[startId] = true;
            queue.Enqueue(startId);

            int claimed = 0;
            var deferredEdges = new List<int>();

            while (queue.Count > 0 && claimed < targetCount)
            {
                int current = queue.Dequeue();
                var neighbours = _state.Provinces[current].Neighbours;
                for (int i = 0; i < neighbours.Count && claimed < targetCount; i++)
                {
                    int next = neighbours[i];
                    if (visited[next]) continue;
                    visited[next] = true;
                    queue.Enqueue(next);

                    var candidate = _state.Provinces[next];
                    if (candidate.OwnerId != ProvinceState.NeutralOwner) continue;

                    if (minNeutralEdgesToPreserve > 0
                        && _state.EdgeProvinceIds.Contains(next)
                        && neutralEdgeRemaining <= minNeutralEdgesToPreserve)
                    {
                        deferredEdges.Add(next);
                        continue;
                    }

                    if (_state.EdgeProvinceIds.Contains(next))
                    {
                        neutralEdgeRemaining--;
                    }

                    _state.SetProvinceDirect(candidate
                        .WithName(PickNextSettlementName(ownerId))
                        .WithOccupation(ownerId, candidate.Units));
                    claimed++;
                }
            }

            for (int i = 0; i < deferredEdges.Count && claimed < targetCount; i++)
            {
                var candidate = _state.Provinces[deferredEdges[i]];
                if (candidate.OwnerId != ProvinceState.NeutralOwner) continue;
                _state.SetProvinceDirect(candidate
                    .WithName(PickNextSettlementName(ownerId))
                    .WithOccupation(ownerId, candidate.Units));
                claimed++;
            }
        }

        private static string GetFixedCapitalName(PlayerProfile player) =>
            NationCatalog.Get(player.GetNationId()).CapitalName;

        private string PickNextSettlementName(int ownerId)
        {
            var player = _state.GetPlayer(ownerId);
            if (player == null) return string.Empty;
            return NationCatalog.PickRandomSettlementName(player.GetNationId(), _usedSettlementNames, _nameRng);
        }
    }
}
