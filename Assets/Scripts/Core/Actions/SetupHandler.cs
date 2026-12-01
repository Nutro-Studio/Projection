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
        private bool _guildPostsPrepared;

        public SetupHandler(GameSessionState state)
        {
            _state = state;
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
                    if (province.RebellionCell != null) return false;
                    if (HasAvailableLandedNonCapitalProvince())
                    {
                        return province.OwnerId != ProvinceState.NeutralOwner
                               && !_state.SetupCapitalIds.Contains(provinceId);
                    }

                    return true;

                case SetupPhase.GuildTrader:
                    return province.TradingPostOwnerId == _state.CurrentPlayer.PlayerId;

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
                    break;
                case SetupPhase.ZealotCapital:
                    ExecuteZealotCapitalSelection(provinceId);
                    break;
                case SetupPhase.GuerrillaCell:
                    ExecuteGuerrillaCellSelection(provinceId);
                    break;
                case SetupPhase.GuildTrader:
                    ExecuteGuildTraderSelection(provinceId);
                    break;
            }

            AdvanceSetupStep();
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
            var faction = _state.Players[playerIdx].Faction;
            _state.SetupPhase = faction switch
            {
                FactionType.Militants => SetupPhase.MilitantCapital,
                FactionType.Zealots => SetupPhase.ZealotCapital,
                FactionType.Guerrillas => SetupPhase.GuerrillaCell,
                FactionType.Guilds => SetupPhase.GuildTrader,
                _ => SetupPhase.Completed
            };

            if (_state.SetupPhase == SetupPhase.GuildTrader && !_guildPostsPrepared)
            {
                PrepareGuildTradingPosts();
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

            var capital = _state.Provinces[capitalId];
            var units = new List<UnitInstance>(capital.Units)
            {
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
            };

            _state.SetProvince(capital.WithFort(true).WithOccupation(militantId, units));
            ClaimStartingProvinces(capitalId, militantId);
        }

        private void ExecuteZealotCapitalSelection(int capitalId)
        {
            int zealotId = _state.CurrentPlayer.PlayerId;
            if (_state.ZealotCapitalId < 0) _state.ZealotCapitalId = capitalId;
            _state.SetupCapitalIds.Add(capitalId);

            var capital = _state.Provinces[capitalId];
            var units = new List<UnitInstance>(capital.Units)
            {
                new(_state.NextUnitId++, zealotId, FactionType.Zealots, UnitType.Missionary, 1, 1)
            };

            _state.SetProvince(capital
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
                .WithRebellionCell(new RebellionCell(guerrillaId, false))
                .WithUnits(units));
        }

        private void PrepareGuildTradingPosts()
        {
            _guildPostsPrepared = true;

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

            int cursor = 0;
            for (int g = 0; g < guildPlayerIds.Count; g++)
            {
                int guildId = guildPlayerIds[g];
                int placed = 0;
                while (placed < _state.Config.StartingTradingPostCount && cursor < candidates.Count)
                {
                    int pid = candidates[cursor++];
                    _state.SetProvinceDirect(_state.Provinces[pid].WithTradingPost(guildId));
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

        private List<int> BuildSetupOrder()
        {
            var order = new List<int>(_state.Players.Length);
            FactionType[] phases =
            {
                FactionType.Militants,
                FactionType.Zealots,
                FactionType.Guerrillas,
                FactionType.Guilds
            };

            for (int f = 0; f < phases.Length; f++)
            {
                for (int i = 0; i < _state.Players.Length; i++)
                {
                    if (_state.Players[i].Faction == phases[f])
                    {
                        order.Add(i);
                    }
                }
            }

            return order;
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

                    _state.SetProvinceDirect(candidate.WithOccupation(ownerId, candidate.Units));
                    claimed++;
                }
            }

            for (int i = 0; i < deferredEdges.Count && claimed < targetCount; i++)
            {
                var candidate = _state.Provinces[deferredEdges[i]];
                if (candidate.OwnerId != ProvinceState.NeutralOwner) continue;
                _state.SetProvinceDirect(candidate.WithOccupation(ownerId, candidate.Units));
                claimed++;
            }
        }
    }
}
