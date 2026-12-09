using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;

namespace Core.Actions
{
    internal sealed class TurnAndCrisisHandler
    {
        private readonly GameSessionState _state;
        private readonly ICrisisDirector _crisisDirector;
        private readonly IReadOnlyDictionary<FactionType, IFactionRuleset> _rulesets;
        private readonly GuildCommerceHandler _guildCommerce;
        private readonly Random _random = new();

        public TurnAndCrisisHandler(
            GameSessionState state,
            ICrisisDirector crisisDirector,
            IReadOnlyDictionary<FactionType, IFactionRuleset> rulesets,
            GuildCommerceHandler guildCommerce)
        {
            _state = state;
            _crisisDirector = crisisDirector;
            _rulesets = rulesets;
            _guildCommerce = guildCommerce;
            _guildCommerce.SetEvaluateRecoveryCallback(EvaluateGuildRecoveryForCurrentPlayer);
        }

        public ActionResult EndTurn()
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            CollectChurchTithes();
            TickLevyDurations();

            var player = _state.CurrentPlayer;
            int controlled = _state.CountProvinces(player.PlayerId);
            int revenue = _rulesets.TryGetValue(player.Faction, out var ruleset)
                ? ruleset.CalculateUpkeepRevenue(controlled)
                : 0;
            if (player.Faction == FactionType.Guerrillas)
            {
                revenue += CountRebelProvinces(player.PlayerId);
            }
            else if (player.Faction == FactionType.Guilds)
            {
                revenue += _guildCommerce.CountOwnedTradingPosts(player.PlayerId);
            }
            revenue += CountForeignTradingPostsInRealm(player.PlayerId);
            int gold = player.Gold + revenue;
            int vpGain = CalculateTurnEndVictoryPoints(player, controlled, gold);
            int victoryPoints = player.VictoryPoints + vpGain;

            var beforeRules = new PlayerProfile(
                player.PlayerId, player.Faction, gold, victoryPoints,
                CollectUnits(player.PlayerId), player.ActionPoints);

            int provincesForRules = _state.CrisisEnabled
                ? controlled
                : Math.Max(controlled, _state.Config.CrisisProvinceThreshold);

            var updated = EvaluatePlayerTurnState(beforeRules, provincesForRules);
            _state.Players[_state.CurrentPlayerIndex] = updated;
            _state.QualifyingCaravanRoutesThisTurn = 0;

            if (updated.Faction != beforeRules.Faction)
            {
                SynchronizeBoardAfterShift(
                    new CrisisShiftResult(updated, beforeRules.Faction, updated.Faction, true, false, false));
            }

            _state.IsGameOver = updated.VictoryPoints >= _state.Config.VictoryPointsThreshold;
            if (!_state.IsGameOver)
            {
                ResetUnitActionFlags();
                _state.CurrentPlayerIndex = (_state.CurrentPlayerIndex + 1) % _state.Players.Length;
                if (_state.CurrentPlayerIndex == 0)
                {
                    _state.TurnNumber++;
                }

                _state.Players[_state.CurrentPlayerIndex] =
                    _state.CurrentPlayer with { ActionPoints = _state.Config.BaseActionPoints };
                EvaluateGuildRecoveryForCurrentPlayer();
            }

            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult Capitulate(int? targetPlayerId = null)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            var player = _state.CurrentPlayer;
            if (!_crisisDirector.CanCapitulate(player)) return ActionResult.InvalidRulesetShift;

            int forcingPlayerId = -1;
            if (targetPlayerId.HasValue)
            {
                if (targetPlayerId.Value == player.PlayerId || !_state.AreAtWar(player.PlayerId, targetPlayerId.Value))
                {
                    return ActionResult.NotAtWar;
                }

                forcingPlayerId = targetPlayerId.Value;
            }

            var withUnits = player with { Units = CollectUnits(player.PlayerId) };
            var shift = _crisisDirector.ExecuteForcedCrisis(withUnits, isCapitulation: true);
            ApplyShiftResult(shift, spendActionPoint: false, forcingPlayerId: forcingPlayerId);
            return ActionResult.Ok;
        }

        public ActionResult VoluntaryShift(FactionType targetFaction)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;

            var player = _state.CurrentPlayer;
            int controlled = _state.CountProvinces(player.PlayerId);
            if (!_crisisDirector.CanTriggerVoluntaryShift(player, targetFaction, controlled))
            {
                return ActionResult.InvalidRulesetShift;
            }

            var withUnits = player with { Units = CollectUnits(player.PlayerId) };
            var shift = _crisisDirector.ExecuteVoluntaryShift(withUnits, targetFaction);
            ApplyShiftResult(shift, spendActionPoint: true);
            return ActionResult.Ok;
        }

        public ActionResult Ascend(FactionType targetLandedFaction)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;

            var player = _state.CurrentPlayer;
            int rebelCount = CountRebelProvinces(player.PlayerId);
            int activeRebellionCount = CountActiveRebellionProvinces(player.PlayerId);
            if (!_crisisDirector.CanTriggerAscension(player, rebelCount, activeRebellionCount))
            {
                return ActionResult.InvalidRulesetShift;
            }

            var withUnits = player with { Units = CollectUnits(player.PlayerId) };
            var shift = _crisisDirector.ExecuteAscension(withUnits, targetLandedFaction);
            ApplyShiftResult(shift, spendActionPoint: true);
            return ActionResult.Ok;
        }

        public int CountRebelProvinces(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.Provinces[i].GetRebellionCell(playerId) != null) count++;
            }

            return count;
        }

        public int CountPresenceProvinces(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.Provinces[i].HasPresenceOwnedBy(playerId))
                {
                    count++;
                }
            }

            return count;
        }

        public int CountActiveRebellionProvinces(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.Provinces[i].HasOpenRebellionOwnedBy(playerId))
                {
                    count++;
                }
            }

            return count;
        }

        private PlayerProfile EvaluatePlayerTurnState(PlayerProfile player, int controlledProvinces)
        {
            if (_crisisDirector.CheckVictory(player)) return player;
            if (ShouldTriggerForcedCrisis(player, controlledProvinces))
            {
                return _crisisDirector.ExecuteForcedCrisis(player).UpdatedProfile;
            }

            return player;
        }

        public void CheckAndApplyForcedCrisis(int forcingPlayerId)
        {
            if (!_state.CrisisEnabled || _state.IsGameOver) return;

            for (int i = 0; i < _state.Players.Length; i++)
            {
                if (i == _state.CurrentPlayerIndex) continue;

                var player = _state.Players[i];
                int controlled = _state.CountProvinces(player.PlayerId);
                if (!ShouldTriggerForcedCrisis(player, controlled)) continue;

                var withUnits = player with { Units = CollectUnits(player.PlayerId) };
                var shift = _crisisDirector.ExecuteForcedCrisis(withUnits, isCapitulation: false);
                _state.Players[i] = shift.UpdatedProfile;
                SynchronizeBoardAfterShift(shift, forcingPlayerId);
            }
        }

        private bool ShouldTriggerForcedCrisis(PlayerProfile player, int controlledProvinces)
        {
            if (_crisisDirector.CanTriggerCrisis(player, controlledProvinces)) return true;
            return player.Faction == FactionType.Guilds
                   && _state.GuildsReachedProvinceThreshold.Contains(player.PlayerId)
                   && controlledProvinces < _state.Config.CrisisProvinceThreshold;
        }

        private void ApplyShiftResult(CrisisShiftResult shift, bool spendActionPoint, int forcingPlayerId = -1)
        {
            int ap = spendActionPoint
                ? Math.Max(0, _state.CurrentPlayer.ActionPoints - 1)
                : _state.CurrentPlayer.ActionPoints;
            _state.Players[_state.CurrentPlayerIndex] = shift.UpdatedProfile with { ActionPoints = ap };

            SynchronizeBoardAfterShift(shift, forcingPlayerId);

            if (!_state.IsGameOver && _state.Players[_state.CurrentPlayerIndex].VictoryPoints >= _state.Config.VictoryPointsThreshold)
            {
                _state.IsGameOver = true;
                _crisisDirector.CheckVictory(_state.Players[_state.CurrentPlayerIndex]);
            }

            if (_state.Players[_state.CurrentPlayerIndex].Faction != FactionType.Guilds)
            {
                EvaluateGuildRecoveryForCurrentPlayer();
            }

            _state.NotifyStateChanged();
        }

        private void SynchronizeBoardAfterShift(CrisisShiftResult shift, int forcingPlayerId = -1)
        {
            int playerId = shift.UpdatedProfile.PlayerId;
            var retainedById = new Dictionary<int, UnitInstance>(shift.UpdatedProfile.Units.Count);
            for (int i = 0; i < shift.UpdatedProfile.Units.Count; i++)
            {
                var u = shift.UpdatedProfile.Units[i];
                retainedById[u.Id] = u;
            }

            for (int p = 0; p < _state.Provinces.Length; p++)
            {
                var province = _state.Provinces[p];
                bool unitsChanged = false;
                var updatedUnits = new List<UnitInstance>(province.Units.Count);

                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId != playerId)
                    {
                        updatedUnits.Add(unit);
                        continue;
                    }

                    if (retainedById.TryGetValue(unit.Id, out var transformed))
                    {
                        updatedUnits.Add(transformed);
                        if (transformed != unit) unitsChanged = true;
                    }
                    else
                    {
                        _state.ActiveCaravans.Remove(unit.Id);
                        unitsChanged = true;
                    }
                }

                if (unitsChanged) _state.SetProvince(province.WithUnits(updatedUnits));
            }

            if (shift.IsCrisis)
            {
                if (shift.PreviousFaction == FactionType.Zealots)
                {
                    _state.CapitulatedZealots.Add(playerId);
                }

                int formerCapitalId = _state.PlayerCapitalIds.TryGetValue(playerId, out int recordedCap)
                                      && recordedCap >= 0
                                      && recordedCap < _state.Provinces.Length
                                      && _state.Provinces[recordedCap].OwnerId == playerId
                    ? recordedCap
                    : FindCapitalProvinceId(playerId, preferRebelCells: false);

                int targetOwnerId = forcingPlayerId >= 0 ? forcingPlayerId : ProvinceState.NeutralOwner;
                for (int p = 0; p < _state.Provinces.Length; p++)
                {
                    var province = _state.Provinces[p];
                    if (province.OwnerId != playerId) continue;

                    var collapsed = province.WithOccupation(targetOwnerId, province.Units)
                        .WithUpsertedRebellionCell(new RebellionCell(playerId, false));

                    _state.SetProvinceDirect(collapsed);
                }

                EnforceRebellionCellCap(playerId, formerCapitalId);
            }
            else if (shift.PreviousFaction == FactionType.Militants && shift.IsVoluntary)
            {
                var fortifiedProvinces = new List<int>();
                for (int p = 0; p < _state.Provinces.Length; p++)
                {
                    if (_state.Provinces[p].OwnerId == playerId && _state.Provinces[p].HasFort)
                    {
                        fortifiedProvinces.Add(p);
                    }
                }

                int fortsToRemove = (int)Math.Round(fortifiedProvinces.Count * 0.30, MidpointRounding.AwayFromZero);
                for (int i = 0; i < fortsToRemove && i < fortifiedProvinces.Count; i++)
                {
                    _state.SetProvince(_state.Provinces[fortifiedProvinces[i]].WithFort(false));
                }
            }
            else if (shift.PreviousFaction == FactionType.Zealots && shift.IsVoluntary)
            {
                var churchProvinces = new List<int>();
                for (int p = 0; p < _state.Provinces.Length; p++)
                {
                    if (_state.Provinces[p].HasChurchOwnedBy(playerId)) churchProvinces.Add(p);
                }

                int churchesToRemove = (int)Math.Floor(churchProvinces.Count * 0.50);
                for (int i = 0; i < churchesToRemove && i < churchProvinces.Count; i++)
                {
                    _state.SetProvince(_state.Provinces[churchProvinces[i]].WithoutChurch(playerId));
                }
            }
            else if (shift.PreviousFaction == FactionType.Guilds && shift.IsVoluntary)
            {
                for (int p = 0; p < _state.Provinces.Length; p++)
                {
                    if (_state.Provinces[p].HasTradingPostOwnedBy(playerId))
                    {
                        _state.SetProvince(_state.Provinces[p].WithoutTradingPost(playerId));
                    }
                }
            }

            if (shift.IsAscension)
            {
                _state.CapitulatedZealots.Remove(playerId);

                for (int p = 0; p < _state.Provinces.Length; p++)
                {
                    var province = _state.Provinces[p];
                    if (province.GetRebellionCell(playerId) == null) continue;

                    int lastOwnerId = _state.LastLandedOwnerIds[p];
                    if (lastOwnerId == ProvinceState.NeutralOwner
                        || lastOwnerId == playerId
                        || !_state.IsNonGuerrilla(lastOwnerId))
                    {
                        continue;
                    }

                    var warKey = GameSessionState.PairKey(playerId, lastOwnerId);
                    var war = _state.GetWarRelation(playerId, lastOwnerId);
                    if (!war.IsAtWar)
                    {
                        _state.WarRelations[warKey] = new WarRelation(true, _state.TurnNumber, war.LastTruceTurn);
                    }
                }

                int capitalId = FindCapitalProvinceId(playerId, preferRebelCells: true);
                if (capitalId >= 0) _state.PlayerCapitalIds[playerId] = capitalId;
                for (int p = 0; p < _state.Provinces.Length; p++)
                {
                    var province = _state.Provinces[p];
                    bool isRebelProvince = province.GetRebellionCell(playerId) != null;
                    if (!isRebelProvince) continue;

                    var updated = province.WithoutRebellionCell(playerId);
                    int playerStrength = BoardHegemonyEvaluator.CalculateStrength(updated, playerId);
                    int maxEnemyStrength = GetMaxEnemyStrength(updated, playerId);

                    if (p == capitalId)
                    {
                        var cleared = new List<UnitInstance>(updated.Units.Count);
                        for (int u = 0; u < updated.Units.Count; u++)
                        {
                            var unit = updated.Units[u];
                            if (unit.OwnerPlayerId != playerId && unit.Type == UnitType.RegularMilitary) continue;
                            cleared.Add(unit);
                        }

                        updated = updated.WithUnits(cleared);
                        maxEnemyStrength = 0;
                    }

                    if (playerStrength >= maxEnemyStrength)
                    {
                        bool hasPlayerMilitary = false;
                        for (int u = 0; u < updated.Units.Count; u++)
                        {
                            if (updated.Units[u].OwnerPlayerId == playerId &&
                                updated.Units[u].Type == UnitType.RegularMilitary)
                            {
                                hasPlayerMilitary = true;
                                break;
                            }
                        }

                        if (!hasPlayerMilitary)
                        {
                            var garrison = new List<UnitInstance>(updated.Units)
                            {
                                new(_state.NextUnitId++, playerId, shift.NewFaction, UnitType.RegularMilitary, 1, 1)
                            };
                            updated = updated.WithUnits(garrison);
                        }
                    }

                    _state.SetProvince(updated);
                }
            }

            if (shift.NewFaction == FactionType.Guilds)
            {
                SetupGuildTransitionCapitals(playerId);
            }
        }

        private void EnforceRebellionCellCap(int playerId, int protectedCapitalId)
        {
            int cap = _state.Config.AscensionProvinceThreshold;
            var removable = new List<int>();
            int totalCells = 0;

            for (int p = 0; p < _state.Provinces.Length; p++)
            {
                if (_state.Provinces[p].GetRebellionCell(playerId) == null) continue;
                totalCells++;
                if (p != protectedCapitalId)
                {
                    removable.Add(p);
                }
            }

            int excess = totalCells - cap;
            while (excess > 0 && removable.Count > 0)
            {
                int pick = _random.Next(removable.Count);
                int provId = removable[pick];
                removable.RemoveAt(pick);

                _state.SetProvinceDirect(_state.Provinces[provId].WithoutRebellionCell(playerId));
                excess--;
            }
        }

        private void SetupGuildTransitionCapitals(int playerId)
        {
            int ownCapitalId = FindCapitalProvinceId(playerId, preferRebelCells: false);
            if (ownCapitalId >= 0)
            {
                var cap = _state.Provinces[ownCapitalId];
                var units = new List<UnitInstance>(cap.Units);
                bool hasTrader = false;
                for (int u = 0; u < units.Count; u++)
                {
                    if (units[u].OwnerPlayerId == playerId && units[u].Type == UnitType.Trader)
                    {
                        hasTrader = true;
                        break;
                    }
                }

                if (!hasTrader)
                {
                    units.Add(
                        new UnitInstance(_state.NextUnitId++, playerId, FactionType.Guilds, UnitType.Trader, 1, 1));
                }

                _state.SetProvince(cap.WithAddedTradingPost(playerId).WithUnits(units));
            }

            EvaluateGuildRecoveryForCurrentPlayer();
        }

        public void EvaluateGuildRecoveryForCurrentPlayer()
        {
            if (_state.SetupPhase != SetupPhase.Completed || _state.IsGameOver)
            {
                ClearPendingGuildRecovery();
                return;
            }

            var player = _state.CurrentPlayer;
            if (_state.PendingGuildRecoveryMode == GuildRecoveryMode.DescendToGuerrillaCells
                && _state.PendingGuildRecoveryPlayerId == player.PlayerId
                && _state.PendingGuildRecoveryRemaining > 0)
            {
                return;
            }

            if (player.Faction == FactionType.Zealots)
            {
                if (CountOwnedChurches(player.PlayerId) < 1 && HasAnyValidFreeChurchTarget(player.PlayerId))
                {
                    _state.PendingGuildRecoveryMode = GuildRecoveryMode.PlaceFreeChurch;
                    _state.PendingGuildRecoveryPlayerId = player.PlayerId;
                    _state.PendingGuildRecoveryRemaining = 1;
                    _state.PendingGuildDescentFirstProvinceId = -1;
                    return;
                }

                ClearPendingGuildRecovery();
                return;
            }

            if (player.Faction == FactionType.Militants)
            {
                if (CountOwnedFortsInRealm(player.PlayerId) < 1 && HasAnyValidFreeFortTarget(player.PlayerId))
                {
                    _state.PendingGuildRecoveryMode = GuildRecoveryMode.PlaceFreeFort;
                    _state.PendingGuildRecoveryPlayerId = player.PlayerId;
                    _state.PendingGuildRecoveryRemaining = 1;
                    _state.PendingGuildDescentFirstProvinceId = -1;
                    return;
                }

                ClearPendingGuildRecovery();
                return;
            }

            if (player.Faction == FactionType.Guerrillas)
            {
                if (CountRebelProvinces(player.PlayerId) < 1 && HasAnyValidFreeRebellionCellTarget(player.PlayerId))
                {
                    _state.PendingGuildRecoveryMode = GuildRecoveryMode.PlaceFreeRebellionCell;
                    _state.PendingGuildRecoveryPlayerId = player.PlayerId;
                    _state.PendingGuildRecoveryRemaining = 1;
                    _state.PendingGuildDescentFirstProvinceId = -1;
                    return;
                }

                if (CountPlayerRegularMilitary(player.PlayerId) < 1 && HasAnyValidFreeGuerrillaUnitTarget(player.PlayerId))
                {
                    _state.PendingGuildRecoveryMode = GuildRecoveryMode.PlaceFreeGuerrillaUnit;
                    _state.PendingGuildRecoveryPlayerId = player.PlayerId;
                    _state.PendingGuildRecoveryRemaining = 1;
                    _state.PendingGuildDescentFirstProvinceId = -1;
                    return;
                }

                ClearPendingGuildRecovery();
                return;
            }

            if (player.Faction != FactionType.Guilds)
            {
                ClearPendingGuildRecovery();
                return;
            }

            int posts = _guildCommerce.CountOwnedTradingPosts(player.PlayerId);
            if (posts < _state.Config.StartingTradingPostCount)
            {
                if (_guildCommerce.HasAnyValidFreeTradingPostTarget(player.PlayerId))
                {
                    _state.PendingGuildRecoveryMode = GuildRecoveryMode.PlaceTradingPost;
                    _state.PendingGuildRecoveryPlayerId = player.PlayerId;
                    _state.PendingGuildRecoveryRemaining = _state.Config.StartingTradingPostCount - posts;
                    _state.PendingGuildDescentFirstProvinceId = -1;
                    return;
                }

                ExecuteGuildDescentToGuerrillas();
                return;
            }

            int traders = _guildCommerce.CountPlayerUnitsOfType(player.PlayerId, UnitType.Trader);
            if (traders < 1)
            {
                _state.PendingGuildRecoveryMode = GuildRecoveryMode.PlaceTrader;
                _state.PendingGuildRecoveryPlayerId = player.PlayerId;
                _state.PendingGuildRecoveryRemaining = 1;
                _state.PendingGuildDescentFirstProvinceId = -1;
                return;
            }

            ClearPendingGuildRecovery();
        }

        public bool CanPlaceGuildDescentCell(int provinceId, int playerId)
        {
            if (_state.PendingGuildRecoveryMode != GuildRecoveryMode.DescendToGuerrillaCells
                || _state.PendingGuildRecoveryPlayerId != playerId
                || _state.PendingGuildRecoveryRemaining <= 0)
            {
                return false;
            }

            if (provinceId < 0 || provinceId >= _state.Provinces.Length) return false;
            if (_state.SetupCapitalIds.Contains(provinceId)) return false;

            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner) return false;
            if (province.GetRebellionCell(playerId) != null) return false;

            if (_state.PendingGuildDescentFirstProvinceId < 0)
            {
                for (int i = 0; i < province.Neighbours.Count; i++)
                {
                    int nId = province.Neighbours[i];
                    if (!_state.SetupCapitalIds.Contains(nId)
                        && _state.Provinces[nId].OwnerId != ProvinceState.NeutralOwner
                        && _state.Provinces[nId].GetRebellionCell(playerId) == null)
                    {
                        return true;
                    }
                }

                return false;
            }

            return provinceId != _state.PendingGuildDescentFirstProvinceId
                   && _state.Provinces[_state.PendingGuildDescentFirstProvinceId].IsAdjacentTo(provinceId);
        }

        public ActionResult PlaceGuildDescentCell(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            var player = _state.CurrentPlayer;
            if (!CanPlaceGuildDescentCell(provinceId, player.PlayerId))
            {
                return ActionResult.InvalidRulesetShift;
            }

            var province = _state.Provinces[provinceId];
            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, player.PlayerId, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1)
            };
            _state.SetProvince(province
                .WithUpsertedRebellionCell(new RebellionCell(player.PlayerId, false))
                .WithUnits(units));

            if (_state.PendingGuildRecoveryRemaining > 1)
            {
                _state.PendingGuildDescentFirstProvinceId = provinceId;
                _state.PendingGuildRecoveryRemaining--;
            }
            else
            {
                ClearPendingGuildRecovery();
            }

            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private void ExecuteGuildDescentToGuerrillas()
        {
            var player = _state.CurrentPlayer;
            int playerId = player.PlayerId;

            RemoveAllGuildAssets(playerId);

            var withUnits = player with { Units = CollectUnits(playerId) };
            var shift = _crisisDirector.ExecuteForcedCrisis(withUnits, isCapitulation: false);
            _state.Players[_state.CurrentPlayerIndex] = shift.UpdatedProfile with { ActionPoints = player.ActionPoints };
            SynchronizeBoardAfterShift(shift);
            _state.UpdateGuildProvinceThresholds();

            if (HasAnyValidDescentPair(playerId))
            {
                _state.PendingGuildRecoveryMode = GuildRecoveryMode.DescendToGuerrillaCells;
                _state.PendingGuildRecoveryPlayerId = playerId;
                _state.PendingGuildRecoveryRemaining = 2;
                _state.PendingGuildDescentFirstProvinceId = -1;
            }
            else
            {
                ClearPendingGuildRecovery();
            }
        }

        private void RemoveAllGuildAssets(int playerId)
        {
            for (int p = 0; p < _state.Provinces.Length; p++)
            {
                var province = _state.Provinces[p];
                bool changed = false;
                var updated = province;

                if (province.HasTradingPostOwnedBy(playerId))
                {
                    updated = updated.WithoutTradingPost(playerId);
                    changed = true;
                }

                var keptUnits = new List<UnitInstance>(province.Units.Count);
                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId == playerId && unit.Type == UnitType.Trader)
                    {
                        _state.ActiveCaravans.Remove(unit.Id);
                        changed = true;
                        continue;
                    }

                    keptUnits.Add(unit);
                }

                if (changed)
                {
                    _state.SetProvinceDirect(updated.WithUnits(keptUnits));
                }
            }
        }

        private bool HasAnyValidDescentPair(int playerId)
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.SetupCapitalIds.Contains(i)) continue;
                var p = _state.Provinces[i];
                if (p.OwnerId == ProvinceState.NeutralOwner || p.GetRebellionCell(playerId) != null) continue;

                for (int n = 0; n < p.Neighbours.Count; n++)
                {
                    int nId = p.Neighbours[n];
                    if (!_state.SetupCapitalIds.Contains(nId)
                        && _state.Provinces[nId].OwnerId != ProvinceState.NeutralOwner
                        && _state.Provinces[nId].GetRebellionCell(playerId) == null)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public bool CanPlaceFreeChurch(int provinceId, int playerId)
        {
            if (provinceId < 0 || provinceId >= _state.Provinces.Length) return false;
            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner || province.HasChurchOwnedBy(playerId)) return false;

            if (province.OwnerId == playerId || province.HasPresenceOwnedBy(playerId)) return true;

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                if (p.OwnerId != ProvinceState.NeutralOwner
                    && !p.HasChurchOwnedBy(playerId)
                    && (p.OwnerId == playerId || p.HasPresenceOwnedBy(playerId)))
                {
                    return false;
                }
            }

            return true;
        }

        public ActionResult PlaceFreeChurch(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            var player = _state.CurrentPlayer;
            if (_state.PendingGuildRecoveryMode != GuildRecoveryMode.PlaceFreeChurch
                || _state.PendingGuildRecoveryPlayerId != player.PlayerId
                || player.Faction != FactionType.Zealots)
            {
                return ActionResult.InvalidRulesetShift;
            }

            if (!CanPlaceFreeChurch(provinceId, player.PlayerId))
            {
                return ActionResult.NoReligiousPresence;
            }

            var province = _state.Provinces[provinceId];
            var updated = province.WithAddedChurch(player.PlayerId);
            if (province.OwnerId == player.PlayerId)
            {
                updated = updated.WithAddedPresence(player.PlayerId);
            }

            _state.SetProvince(updated);
            EvaluateGuildRecoveryForCurrentPlayer();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public bool CanPlaceFreeFort(int provinceId, int playerId)
        {
            if (provinceId < 0 || provinceId >= _state.Provinces.Length) return false;
            var province = _state.Provinces[provinceId];
            if (province.OwnerId != playerId || province.HasFort) return false;

            if (HasPlayerRegularMilitary(province, playerId)) return true;

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                if (p.OwnerId == playerId && !p.HasFort && HasPlayerRegularMilitary(p, playerId))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HasPlayerRegularMilitary(ProvinceState province, int playerId)
        {
            for (int i = 0; i < province.Units.Count; i++)
            {
                if (province.Units[i].OwnerPlayerId == playerId
                    && province.Units[i].Type == UnitType.RegularMilitary)
                {
                    return true;
                }
            }

            return false;
        }

        public ActionResult PlaceFreeFort(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            var player = _state.CurrentPlayer;
            if (_state.PendingGuildRecoveryMode != GuildRecoveryMode.PlaceFreeFort
                || _state.PendingGuildRecoveryPlayerId != player.PlayerId
                || player.Faction != FactionType.Militants)
            {
                return ActionResult.InvalidRulesetShift;
            }

            if (!CanPlaceFreeFort(provinceId, player.PlayerId))
            {
                return ActionResult.NotYourProvince;
            }

            _state.SetProvince(_state.Provinces[provinceId].WithFort(true));
            EvaluateGuildRecoveryForCurrentPlayer();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public bool CanPlaceFreeRebellionCell(int provinceId, int playerId) =>
            provinceId >= 0
            && provinceId < _state.Provinces.Length
            && _state.Provinces[provinceId].OwnerId != ProvinceState.NeutralOwner
            && _state.Provinces[provinceId].GetRebellionCell(playerId) == null;

        public ActionResult PlaceFreeRebellionCell(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            var player = _state.CurrentPlayer;
            if (_state.PendingGuildRecoveryMode != GuildRecoveryMode.PlaceFreeRebellionCell
                || _state.PendingGuildRecoveryPlayerId != player.PlayerId
                || player.Faction != FactionType.Guerrillas)
            {
                return ActionResult.InvalidRulesetShift;
            }

            if (!CanPlaceFreeRebellionCell(provinceId, player.PlayerId))
            {
                return _state.Provinces[provinceId].OwnerId == ProvinceState.NeutralOwner
                    ? ActionResult.NeutralProvince
                    : ActionResult.AlreadyBuilt;
            }

            _state.SetProvince(_state.Provinces[provinceId]
                .WithUpsertedRebellionCell(new RebellionCell(player.PlayerId, false)));
            EvaluateGuildRecoveryForCurrentPlayer();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public bool CanPlaceFreeGuerrillaUnit(int provinceId, int playerId) =>
            provinceId >= 0
            && provinceId < _state.Provinces.Length
            && _state.Provinces[provinceId].GetRebellionCell(playerId) != null;

        public ActionResult PlaceFreeGuerrillaUnit(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;

            var player = _state.CurrentPlayer;
            if (_state.PendingGuildRecoveryMode != GuildRecoveryMode.PlaceFreeGuerrillaUnit
                || _state.PendingGuildRecoveryPlayerId != player.PlayerId
                || player.Faction != FactionType.Guerrillas)
            {
                return ActionResult.InvalidRulesetShift;
            }

            if (!CanPlaceFreeGuerrillaUnit(provinceId, player.PlayerId))
            {
                return ActionResult.NoRebellionCell;
            }

            var province = _state.Provinces[provinceId];
            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, player.PlayerId, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1)
            };
            _state.SetProvince(province.WithUnits(units));
            EvaluateGuildRecoveryForCurrentPlayer();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private bool HasAnyValidFreeRebellionCellTarget(int playerId)
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (CanPlaceFreeRebellionCell(i, playerId)) return true;
            }

            return false;
        }

        private bool HasAnyValidFreeGuerrillaUnitTarget(int playerId)
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (CanPlaceFreeGuerrillaUnit(i, playerId)) return true;
            }

            return false;
        }

        private int CountPlayerRegularMilitary(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var units = _state.Provinces[i].Units;
                for (int u = 0; u < units.Count; u++)
                {
                    if (units[u].OwnerPlayerId == playerId && units[u].Type == UnitType.RegularMilitary) count++;
                }
            }

            return count;
        }

        private int CountOwnedChurches(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.Provinces[i].HasChurchOwnedBy(playerId)) count++;
            }

            return count;
        }

        private bool HasAnyValidFreeChurchTarget(int playerId)
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (CanPlaceFreeChurch(i, playerId)) return true;
            }

            return false;
        }

        private int CountOwnedFortsInRealm(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                if (p.OwnerId == playerId && p.HasFort) count++;
            }

            return count;
        }

        private bool HasAnyValidFreeFortTarget(int playerId)
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (CanPlaceFreeFort(i, playerId)) return true;
            }

            return false;
        }

        private int CountForeignTradingPostsInRealm(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                if (p.OwnerId != playerId) continue;

                for (int tp = 0; tp < p.TradingPostOwnerIds.Count; tp++)
                {
                    if (p.TradingPostOwnerIds[tp] != playerId) count++;
                }
            }

            return count;
        }

        private void ClearPendingGuildRecovery()
        {
            _state.PendingGuildRecoveryMode = GuildRecoveryMode.None;
            _state.PendingGuildRecoveryPlayerId = -1;
            _state.PendingGuildRecoveryRemaining = 0;
            _state.PendingGuildDescentFirstProvinceId = -1;
        }

        private int FindCapitalProvinceId(int playerId, bool preferRebelCells)
        {
            int bestId = -1;
            int bestScore = -1;

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                bool candidate = preferRebelCells
                    ? (p.RebellionCell != null && p.RebellionCell.OwnerId == playerId) || p.OwnerId == playerId
                    : p.OwnerId == playerId;
                if (!candidate) continue;

                int score = BoardHegemonyEvaluator.CalculateStrength(p, playerId) * 10
                            + (p.OwnerId == playerId ? 5 : 0)
                            + (p.HasFort || p.HasChurch ? 2 : 0);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = i;
                }
            }

            if (bestId >= 0) return bestId;

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (!_state.Provinces[i].HasTradingPost) return i;
            }

            return _state.Provinces.Length > 0 ? 0 : -1;
        }

        private int GetMaxEnemyStrength(ProvinceState province, int playerId)
        {
            int maxEnemy = 0;
            for (int i = 0; i < _state.Players.Length; i++)
            {
                int otherId = _state.Players[i].PlayerId;
                if (otherId == playerId) continue;
                int s = BoardHegemonyEvaluator.CalculateStrength(province, otherId);
                if (s > maxEnemy) maxEnemy = s;
            }

            return maxEnemy;
        }

        private int CalculateTurnEndVictoryPoints(PlayerProfile player, int controlledProvinces, int bankedGold) =>
            player.Faction switch
            {
                FactionType.Militants => controlledProvinces == 3 ? 1 : controlledProvinces / 5,
                FactionType.Zealots => CalculateZealotTurnEndVp(player.PlayerId),
                FactionType.Guilds => CalculateGuildTurnEndVp(player.PlayerId, bankedGold),
                FactionType.Guerrillas => CalculateGuerrillaTurnEndVp(player.PlayerId),
                _ => controlledProvinces * _state.Config.VictoryPointsPerProvince
            };

        private int CalculateGuildTurnEndVp(int playerId, int bankedGold)
        {
            int posts = _guildCommerce.CountOwnedTradingPosts(playerId);
            int postVp = posts >= 3 ? posts + 2 : posts / 2;
            int goldVp = Math.Min(10, Math.Max(0, bankedGold) / 21);
            return postVp + goldVp + _state.QualifyingCaravanRoutesThisTurn;
        }

        private int CalculateGuerrillaTurnEndVp(int playerId)
        {
            int active = CountActiveRebellionProvinces(playerId);
            return active == 1 ? 1 : active / 2;
        }

        private int CalculateZealotTurnEndVp(int playerId)
        {
            int count = CountScoringPresenceProvinces(playerId);
            return count >= 4 ? (count + 1) / 2 : count / 3;
        }

        private int CountScoringPresenceProvinces(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var p = _state.Provinces[i];
                if (!p.HasPresenceOwnedBy(playerId)) continue;

                bool connected = p.OwnerId == playerId || p.HasChurchOwnedBy(playerId);
                if (!connected)
                {
                    for (int n = 0; n < p.Neighbours.Count; n++)
                    {
                        var neighbour = _state.Provinces[p.Neighbours[n]];
                        if (neighbour.OwnerId == playerId || neighbour.HasChurchOwnedBy(playerId))
                        {
                            connected = true;
                            break;
                        }
                    }
                }

                if (connected) count++;
            }

            return count;
        }

        /// <summary>
        /// The current non-Zealot player pays a tithe for their soldiers standing in provinces with a
        /// Zealot church. A unit the treasury cannot cover is disbanded.
        /// </summary>
        private void CollectChurchTithes()
        {
            var payer = _state.CurrentPlayer;
            if (payer.Faction == FactionType.Zealots || payer.Faction == FactionType.Guerrillas) return;

            var paidUnitsPerChurchOwner = new Dictionary<int, int>();

            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var province = _state.Provinces[i];
                if (!province.HasChurch) continue;

                for (int c = 0; c < province.ChurchOwnerIds.Count; c++)
                {
                    int churchOwnerId = province.ChurchOwnerIds[c];
                    int churchOwnerIndex = _state.IndexOfPlayer(churchOwnerId);
                    if (churchOwnerIndex < 0) continue;

                    var churchOwner = _state.Players[churchOwnerIndex];
                    bool isFullZealot = churchOwner.Faction == FactionType.Zealots;
                    bool isCapitulatedZealot = churchOwner.Faction == FactionType.Guerrillas
                                               && _state.CapitulatedZealots.Contains(churchOwnerId);
                    if (!isFullZealot && !isCapitulatedZealot) continue;

                    paidUnitsPerChurchOwner.TryGetValue(churchOwnerId, out int paidUnits);

                    var kept = new List<UnitInstance>(province.Units.Count);
                    for (int u = 0; u < province.Units.Count; u++)
                    {
                        var unit = province.Units[u];
                        if (unit.OwnerPlayerId != payer.PlayerId || unit.Type != UnitType.RegularMilitary)
                        {
                            kept.Add(unit);
                            continue;
                        }

                        int due = TitheForNextUnit(paidUnits, halfRate: isCapitulatedZealot);
                        if (_state.CurrentPlayer.Gold < due) continue;

                        PayTithe(churchOwnerIndex, due);
                        paidUnits++;
                        kept.Add(unit);
                    }

                    paidUnitsPerChurchOwner[churchOwnerId] = paidUnits;

                    if (kept.Count != province.Units.Count)
                    {
                        province = province.WithUnits(kept);
                        _state.SetProvince(province);
                    }
                }
            }
        }

        /// <summary>
        /// Gold due for one more unit when <paramref name="paidUnits"/> units have already paid
        /// the same church owner this turn: the difference between the two running totals.
        /// </summary>
        private int TitheForNextUnit(int paidUnits, bool halfRate) =>
            TitheTotal(paidUnits + 1, halfRate) - TitheTotal(paidUnits, halfRate);

        /// <summary>
        /// Full rate: <c>ChurchTithe</c> per started pair of units, i.e. ceil(units / 2) * ChurchTithe.
        /// Half rate (church owner has capitulated): that total divided by 2 and rounded down.
        /// Rounding is applied to the running total, not to each payment, so with ChurchTithe = 1
        /// the half-rate totals for 1..4 units are 0, 0, 1, 1 and nothing is lost to repeated rounding.
        /// </summary>
        private int TitheTotal(int units, bool halfRate)
        {
            int fullTotal = (units + 1) / 2 * _state.Config.ChurchTithe;
            return halfRate ? fullTotal / 2 : fullTotal;
        }

        private void PayTithe(int churchOwnerIndex, int amount)
        {
            if (amount <= 0) return;
            _state.AddGold(_state.CurrentPlayerIndex, -amount);
            _state.AddGold(churchOwnerIndex, amount);
        }

        private void TickLevyDurations()
        {
            int currentPlayerId = _state.CurrentPlayer.PlayerId;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var province = _state.Provinces[i];
                bool changed = false;
                var updated = new List<UnitInstance>(province.Units.Count);

                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId == currentPlayerId && unit.RemainingLevyTurns > 0)
                    {
                        changed = true;
                        int nextTurns = unit.RemainingLevyTurns - 1;
                        if (nextTurns > 0)
                        {
                            updated.Add(unit with { RemainingLevyTurns = nextTurns });
                        }
                        else if (unit.OriginalOwnerPlayerId >= 0)
                        {
                            updated.Add(unit with
                            {
                                OwnerPlayerId = unit.OriginalOwnerPlayerId,
                                HasActed = false,
                                RemainingLevyTurns = -1,
                                OriginalOwnerPlayerId = -1
                            });
                        }
                    }
                    else
                    {
                        updated.Add(unit);
                    }
                }

                if (changed)
                {
                    _state.SetProvince(province.WithUnits(updated));
                }
            }
        }

        private void ResetUnitActionFlags()
        {
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var province = _state.Provinces[i];
                bool changed = false;
                var resetUnits = new List<UnitInstance>(province.Units.Count);
                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.HasActed)
                    {
                        resetUnits.Add(unit with { HasActed = false });
                        changed = true;
                    }
                    else
                    {
                        resetUnits.Add(unit);
                    }
                }

                if (changed) _state.Provinces[i] = province.WithUnits(resetUnits);
            }
        }

        private List<UnitInstance> CollectUnits(int playerId)
        {
            var units = new List<UnitInstance>();
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                var provinceUnits = _state.Provinces[i].Units;
                for (int u = 0; u < provinceUnits.Count; u++)
                {
                    if (provinceUnits[u].OwnerPlayerId == playerId) units.Add(provinceUnits[u]);
                }
            }

            return units;
        }
    }
}