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

        public SetupHandler(GameSessionState state)
        {
            _state = state;
        }

        public bool IsSetupComplete => _state.SetupPhase == SetupPhase.Completed;

        public bool IsValidSetupTarget(int provinceId)
        {
            if (provinceId < 0 || provinceId >= _state.Provinces.Length) return false;

            var province = _state.Provinces[provinceId];
            return _state.SetupPhase switch
            {
                SetupPhase.MilitantCapital =>
                    _state.EdgeProvinceIds.Contains(provinceId) && province.OwnerId == ProvinceState.NeutralOwner,
                SetupPhase.ZealotCapital =>
                    _state.EdgeProvinceIds.Contains(provinceId) && province.OwnerId == ProvinceState.NeutralOwner,
                SetupPhase.GuerrillaCell =>
                    province.OwnerId != ProvinceState.NeutralOwner
                    && provinceId != _state.MilitantCapitalId
                    && provinceId != _state.ZealotCapitalId,
                SetupPhase.GuildTrader =>
                    province.TradingPostOwnerId == FindPlayerId(FactionType.Guilds),
                _ => false
            };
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

            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private void ExecuteMilitantCapitalSelection(int capitalId)
        {
            int militantId = FindPlayerId(FactionType.Militants);
            _state.MilitantCapitalId = capitalId;

            var capital = _state.Provinces[capitalId];
            var units = new List<UnitInstance>(capital.Units)
            {
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                new(_state.NextUnitId++, militantId, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
            };

            _state.SetProvince(capital.WithFort(true).WithOccupation(militantId, units));
            ClaimNearestNeutralProvinces(
                capitalId,
                militantId,
                ContinentalMapBuilder.StartingLandedProvincesPerFaction - 1,
                preserveAtLeastOneNeutralEdge: true);

            _state.SetupPhase = SetupPhase.ZealotCapital;
            _state.CurrentPlayerIndex = IndexOfFaction(FactionType.Zealots);
        }

        private void ExecuteZealotCapitalSelection(int capitalId)
        {
            int zealotId = FindPlayerId(FactionType.Zealots);
            _state.ZealotCapitalId = capitalId;

            var capital = _state.Provinces[capitalId];
            var units = new List<UnitInstance>(capital.Units)
            {
                new(_state.NextUnitId++, zealotId, FactionType.Zealots, UnitType.Missionary, 1, 1)
            };

            _state.SetProvince(capital
                .WithChurch(zealotId)
                .WithPresence(new ReligiousPresenceToken(zealotId))
                .WithOccupation(zealotId, units));

            ClaimNearestNeutralProvinces(
                capitalId,
                zealotId,
                ContinentalMapBuilder.StartingLandedProvincesPerFaction - 1,
                preserveAtLeastOneNeutralEdge: false);

            _state.SetupPhase = SetupPhase.GuerrillaCell;
            _state.CurrentPlayerIndex = IndexOfFaction(FactionType.Guerrillas);
        }

        private void ExecuteGuerrillaCellSelection(int provinceId)
        {
            int guerrillaId = FindPlayerId(FactionType.Guerrillas);
            var province = _state.Provinces[provinceId];
            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, guerrillaId, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1)
            };

            _state.SetProvinceDirect(province
                .WithRebellionCell(new RebellionCell(guerrillaId, false))
                .WithUnits(units));

            int guildsId = FindPlayerId(FactionType.Guilds);
            if (_state.MilitantCapitalId >= 0)
            {
                _state.SetProvinceDirect(_state.Provinces[_state.MilitantCapitalId].WithTradingPost(guildsId));
            }

            if (_state.ZealotCapitalId >= 0)
            {
                _state.SetProvinceDirect(_state.Provinces[_state.ZealotCapitalId].WithTradingPost(guildsId));
            }

            _state.SetupPhase = SetupPhase.GuildTrader;
            _state.CurrentPlayerIndex = IndexOfFaction(FactionType.Guilds);
        }

        private void ExecuteGuildTraderSelection(int provinceId)
        {
            int guildsId = FindPlayerId(FactionType.Guilds);
            var province = _state.Provinces[provinceId];
            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, guildsId, FactionType.Guilds, UnitType.Trader, 1, 1)
            };

            _state.SetProvinceDirect(province.WithUnits(units));

            _state.SetupPhase = SetupPhase.Completed;
            _state.TurnNumber = 1;
            _state.CurrentPlayerIndex = IndexOfFaction(FactionType.Militants);
            _state.Players[_state.CurrentPlayerIndex] =
                _state.CurrentPlayer with { ActionPoints = PlayerProfile.BaseActionPoints };
        }

        private void ClaimNearestNeutralProvinces(
            int startId,
            int ownerId,
            int targetCount,
            bool preserveAtLeastOneNeutralEdge)
        {
            if (targetCount <= 0) return;

            int neutralEdgeRemaining = 0;
            if (preserveAtLeastOneNeutralEdge)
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

                    if (preserveAtLeastOneNeutralEdge
                        && _state.EdgeProvinceIds.Contains(next)
                        && neutralEdgeRemaining <= 1)
                    {
                        deferredEdges.Add(next);
                        continue;
                    }

                    if (preserveAtLeastOneNeutralEdge && _state.EdgeProvinceIds.Contains(next))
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

        private int FindPlayerId(FactionType faction)
        {
            int idx = IndexOfFaction(faction);
            return idx >= 0 ? _state.Players[idx].PlayerId : -1;
        }

        private int IndexOfFaction(FactionType faction)
        {
            for (int i = 0; i < _state.Players.Length; i++)
            {
                if (_state.Players[i].Faction == faction) return i;
            }

            return 0;
        }
    }
}
