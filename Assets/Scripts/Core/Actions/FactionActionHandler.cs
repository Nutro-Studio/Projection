using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Simulation;

namespace Core.Actions
{
    internal sealed class FactionActionHandler
    {
        private readonly GameSessionState _state;
        private readonly IDiceRoller _contestDice;
        private readonly Action<int> _onPossibleCrisisTrigger;

        public FactionActionHandler(
            GameSessionState state,
            IDiceRoller contestDice,
            Action<int> onPossibleCrisisTrigger = null)
        {
            _state = state;
            _contestDice = contestDice;
            _onPossibleCrisisTrigger = onPossibleCrisisTrigger;
        }

        public ActionResult BuyUnit(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;

            var player = _state.CurrentPlayer;
            var province = _state.Provinces[provinceId];
            if (player.Faction == FactionType.Guerrillas)
            {
                if (province.GetRebellionCell(player.PlayerId) == null)
                {
                    return ActionResult.NoRebellionCell;
                }
            }
            else if (province.OwnerId != player.PlayerId)
            {
                return ActionResult.NotYourProvince;
            }

            int cost = player.Faction switch
            {
                FactionType.Guilds => _state.Config.GuildUnitCost,
                FactionType.Zealots => _state.Config.ZealotUnitCost,
                _ => _state.Config.UnitCost
            };
            return Recruit(provinceId, cost, UnitType.RegularMilitary);
        }

        public ActionResult BuyMissionary(int provinceId)
        {
            var check = ValidateOwnProvinceAction(provinceId);
            if (check != ActionResult.Ok) return check;
            if (_state.CurrentPlayer.Faction != FactionType.Zealots) return ActionResult.WrongFaction;

            return Recruit(provinceId, _state.Config.MissionaryCost, UnitType.Missionary);
        }

        public ActionResult BuildFort(int provinceId)
        {
            var check = ValidateOwnProvinceAction(provinceId);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            var player = _state.CurrentPlayer;
            if (player.Faction != FactionType.Militants) return ActionResult.WrongFaction;
            if (province.HasFort) return ActionResult.AlreadyBuilt;
            if (player.Gold < _state.Config.FortCost) return ActionResult.NotEnoughGold;

            _state.SetProvince(province.WithFort(true));
            _state.AddGold(_state.CurrentPlayerIndex, -_state.Config.FortCost);
            _state.AddVictoryPoints(_state.CurrentPlayerIndex, _state.Config.BuildFortVp);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult BuildChurch(int provinceId)
        {
            var check = ValidateAction(FactionType.Zealots);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            var player = _state.CurrentPlayer;
            if (province.OwnerId == ProvinceState.NeutralOwner)
            {
                return ActionResult.NeutralProvince;
            }

            bool isOwnProvince = province.OwnerId == player.PlayerId;
            if (!isOwnProvince && !province.HasPresenceOwnedBy(player.PlayerId))
            {
                return ActionResult.NoReligiousPresence;
            }
            if (province.HasChurchOwnedBy(player.PlayerId)) return ActionResult.AlreadyBuilt;
            if (player.Gold < _state.Config.ChurchCost) return ActionResult.NotEnoughGold;

            var updated = province.WithAddedChurch(player.PlayerId);
            if (isOwnProvince)
            {
                updated = updated.WithAddedPresence(player.PlayerId);
            }

            _state.SetProvince(updated);
            _state.AddGold(_state.CurrentPlayerIndex, -_state.Config.ChurchCost);
            int churchVp = isOwnProvince ? 1 : _state.Config.BuildChurchVp;
            _state.AddVictoryPoints(_state.CurrentPlayerIndex, churchVp);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult Consecrate(int provinceId)
        {
            var check = ValidateAction(FactionType.Zealots);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner)
            {
                return ActionResult.NeutralProvince;
            }

            int playerId = _state.CurrentPlayer.PlayerId;
            if (IndexOfPlayerUnitType(province.Units, playerId, UnitType.Missionary) < 0)
            {
                return ActionResult.NoMissionary;
            }

            if (province.HasPresenceOwnedBy(playerId)) return ActionResult.AlreadyBuilt;

            _state.SetProvince(province.WithAddedPresence(playerId));
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult DivineConversion(int provinceId, int missionaryCount = 1)
        {
            var check = ValidateAction(FactionType.Zealots);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            var player = _state.CurrentPlayer;

            int missionariesPresent = 0;
            int enemyMilitaryCount = 0;
            bool hasOpenBordersTarget = false;
            for (int i = 0; i < province.Units.Count; i++)
            {
                var unit = province.Units[i];
                if (unit.OwnerPlayerId == player.PlayerId && unit.Type == UnitType.Missionary)
                {
                    missionariesPresent++;
                }
                else if (unit.OwnerPlayerId != player.PlayerId && unit.Type == UnitType.RegularMilitary)
                {
                    var owner = _state.GetPlayer(unit.OwnerPlayerId);
                    if (owner != null && ProvinceVisibility.IsGuerrillaHiddenInProvince(
                            province, unit.OwnerPlayerId, owner.Faction, player.PlayerId, player.Faction))
                    {
                        continue;
                    }

                    if (_state.HasOpenBorders(player.PlayerId, unit.OwnerPlayerId))
                    {
                        hasOpenBordersTarget = true;
                        continue;
                    }

                    enemyMilitaryCount++;
                }
            }

            if (missionariesPresent == 0) return ActionResult.NoMissionary;
            if (missionaryCount <= 0 || missionaryCount > missionariesPresent) return ActionResult.InvalidUnitSelection;
            if (enemyMilitaryCount == 0)
            {
                return hasOpenBordersTarget ? ActionResult.OpenBordersActive : ActionResult.NoTargetUnits;
            }

            var (z1, z2, z3) = _contestDice.Roll3D4();
            var (e1, e2, e3) = _contestDice.Roll3D4();
            int zealotRawSum = z1 + z2 + z3;
            int enemyRawSum = e1 + e2 + e3;
            int zealotAssigned = Math.Max(zealotRawSum, enemyRawSum);
            int enemyAssigned = Math.Min(zealotRawSum, enemyRawSum);
            int rollGain = zealotAssigned - enemyAssigned;
            int maxGain = missionaryCount + 1;
            int toConvert = Math.Min(Math.Min(rollGain, maxGain), enemyMilitaryCount);

            var updatedUnits = new List<UnitInstance>(province.Units.Count - missionaryCount);
            int expendedSoFar = 0;
            int convertedSoFar = 0;

            for (int i = 0; i < province.Units.Count; i++)
            {
                var unit = province.Units[i];
                if (expendedSoFar < missionaryCount
                    && unit.OwnerPlayerId == player.PlayerId
                    && unit.Type == UnitType.Missionary)
                {
                    expendedSoFar++;
                    continue;
                }

                if (convertedSoFar < toConvert
                    && unit.OwnerPlayerId != player.PlayerId
                    && unit.Type == UnitType.RegularMilitary)
                {
                    var owner = _state.GetPlayer(unit.OwnerPlayerId);
                    bool isHidden = owner != null && ProvinceVisibility.IsGuerrillaHiddenInProvince(
                        province, unit.OwnerPlayerId, owner.Faction, player.PlayerId, player.Faction);
                    if (!isHidden && !_state.HasOpenBorders(player.PlayerId, unit.OwnerPlayerId))
                    {
                        updatedUnits.Add(unit with { OwnerPlayerId = player.PlayerId, HasActed = true });
                        convertedSoFar++;
                        continue;
                    }
                }

                updatedUnits.Add(unit);
            }

            _state.SetProvince(province.WithUnits(updatedUnits));
            _state.SpendActionPoint();
            _onPossibleCrisisTrigger?.Invoke(player.PlayerId);
            _state.NotifyConversionResolved(new ConversionReport(
                province.Name, province.Id, player.PlayerId,
                missionaryCount, convertedSoFar,
                zealotRawSum, enemyRawSum,
                (z1, z2, z3), (e1, e2, e3),
                zealotAssigned, enemyAssigned));
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public int GetRebellionCellCost(int provinceId)
        {
            var province = _state.Provinces[provinceId];
            int baseCost = province.HasChurch ? _state.Config.RebellionCellCost * 2 : _state.Config.RebellionCellCost;
            int ownerMilitary = 0;
            if (province.OwnerId != ProvinceState.NeutralOwner)
            {
                for (int i = 0; i < province.Units.Count; i++)
                {
                    var unit = province.Units[i];
                    if (unit.OwnerPlayerId == province.OwnerId && unit.Type == UnitType.RegularMilitary)
                    {
                        ownerMilitary++;
                    }
                }
            }

            return baseCost + ownerMilitary / 2;
        }

        /// <summary>
        /// Board rules for placing a new rebellion cell for <paramref name="playerId"/>. Does not change state.
        /// The current player, AP and gold are checked separately by <see cref="PlaceRebellionCell"/>.
        /// </summary>
        public ActionResult ValidateRebellionCellTarget(int provinceId, int playerId)
        {
            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner) return ActionResult.NeutralProvince;
            if (_state.GetMartialLawCooldownRemaining(provinceId) > 0) return ActionResult.MartialLawCooldownActive;
            if (province.GetRebellionCell(playerId) != null) return ActionResult.AlreadyBuilt;

            int existingCellCount = CountRebellionCellsForPlayer(playerId);
            if (existingCellCount >= _state.Config.AscensionProvinceThreshold)
            {
                return ActionResult.RebellionCellLimitReached;
            }

            if (existingCellCount > 0 && !IsAdjacentToOwnedRebellionCell(province, playerId))
            {
                return ActionResult.NotAdjacent;
            }

            return ActionResult.Ok;
        }

        public ActionResult PlaceRebellionCell(int provinceId)
        {
            var check = ValidateAction(FactionType.Guerrillas);
            if (check != ActionResult.Ok) return check;

            int playerId = _state.CurrentPlayer.PlayerId;
            check = ValidateRebellionCellTarget(provinceId, playerId);
            if (check != ActionResult.Ok) return check;

            int cost = GetRebellionCellCost(provinceId);
            if (_state.CurrentPlayer.Gold < cost) return ActionResult.NotEnoughGold;

            var province = _state.Provinces[provinceId];
            _state.SetProvince(province.WithUpsertedRebellionCell(new RebellionCell(playerId, false)));
            _state.AddGold(_state.CurrentPlayerIndex, -cost);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult InciteRebellion(int provinceId)
        {
            var check = ValidateAction(FactionType.Guerrillas);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner) return ActionResult.NeutralProvince;

            int playerId = _state.CurrentPlayer.PlayerId;
            var cell = province.GetRebellionCell(playerId);
            if (cell == null) return ActionResult.NoRebellionCell;
            if (cell.IsOpenRebellion) return ActionResult.AlreadyBuilt;

            var outcome = ResolveRebellion(province, playerId);

            // Board first, then VP: reaching the VP target ends the game and observers should see the new board.
            _state.SetProvince(outcome.Province);
            for (int i = 0; i < outcome.RemovedTraderIds.Count; i++)
            {
                _state.ActiveCaravans.Remove(outcome.RemovedTraderIds[i]);
            }

            _state.AddVictoryPoints(_state.CurrentPlayerIndex, outcome.VictoryPoints);
            _state.SpendActionPoint();
            _onPossibleCrisisTrigger?.Invoke(playerId);
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private sealed class RebellionOutcome
        {
            public ProvinceState Province;
            public List<int> RemovedTraderIds;
            public int VictoryPoints;
        }

        /// <summary>
        /// Works out what an open rebellion does to the province as it is now, without changing state:
        /// every unit, presence token, church, trading post and fort of other players is removed,
        /// and the rebel earns 1 VP plus 1 VP per removed item (units only count if they belong to Guerrillas).
        /// </summary>
        private RebellionOutcome ResolveRebellion(ProvinceState province, int playerId)
        {
            int victoryPoints = 1;
            var keptUnits = new List<UnitInstance>(province.Units.Count);
            var removedTraderIds = new List<int>();
            for (int i = 0; i < province.Units.Count; i++)
            {
                var unit = province.Units[i];
                if (unit.OwnerPlayerId == playerId)
                {
                    keptUnits.Add(unit);
                    continue;
                }

                if (unit.Type == UnitType.Trader) removedTraderIds.Add(unit.Id);

                var unitOwner = _state.GetPlayer(unit.OwnerPlayerId);
                if (unitOwner != null && unitOwner.Faction == FactionType.Guerrillas) victoryPoints++;
            }

            var keptPresence = KeepOwnedBy(province.PresenceTokens, token => token.OwnerId, playerId, ref victoryPoints);
            var keptChurches = KeepOwnedBy(province.ChurchOwnerIds, ownerId => ownerId, playerId, ref victoryPoints);
            var keptTradingPosts = KeepOwnedBy(province.TradingPostOwnerIds, ownerId => ownerId, playerId, ref victoryPoints);

            bool removeFort = province.HasFort && province.OwnerId != playerId;
            if (removeFort) victoryPoints++;

            var updated = province
                .WithOccupation(playerId, keptUnits)
                .WithRebellionCells(new[] { new RebellionCell(playerId, true) })
                .WithPresenceTokens(keptPresence)
                .WithChurches(keptChurches)
                .WithTradingPosts(keptTradingPosts);
            if (removeFort) updated = updated.WithFort(false);

            return new RebellionOutcome
            {
                Province = updated,
                RemovedTraderIds = removedTraderIds,
                VictoryPoints = victoryPoints
            };
        }

        private static List<T> KeepOwnedBy<T>(IReadOnlyList<T> items, Func<T, int> ownerOf, int playerId,
            ref int removedCount)
        {
            var kept = new List<T>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                if (ownerOf(items[i]) == playerId)
                {
                    kept.Add(items[i]);
                }
                else
                {
                    removedCount++;
                }
            }

            return kept;
        }

        public ActionResult MartialLaw(int provinceId)
        {
            var check = ValidatePresence(provinceId, _state.CurrentPlayer.Faction != FactionType.Guerrillas);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            var remainingCells = new List<RebellionCell>(province.RebellionCells.Count);
            bool removedAny = false;
            for (int i = 0; i < province.RebellionCells.Count; i++)
            {
                if (province.RebellionCells[i].IsOpenRebellion)
                {
                    removedAny = true;
                }
                else
                {
                    remainingCells.Add(province.RebellionCells[i]);
                }
            }

            if (!removedAny)
            {
                return ActionResult.NothingToPurge;
            }

            _state.SetProvince(province.WithRebellionCells(remainingCells));
            _state.MartialLawTurnByProvince[provinceId] = _state.TurnNumber;
            _state.AddVictoryPoints(_state.CurrentPlayerIndex, _state.Config.CaptureOrCrushRebellionVp);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult Inquisition(int provinceId, int? targetPlayerId = null)
        {
            var check = ValidatePresence(provinceId, true);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner)
            {
                return ActionResult.NeutralProvince;
            }

            int playerId = _state.CurrentPlayer.PlayerId;

            int resolvedTarget;
            if (targetPlayerId.HasValue)
            {
                resolvedTarget = targetPlayerId.Value;
                if (resolvedTarget == playerId || !province.HasChurchOwnedBy(resolvedTarget))
                {
                    return ActionResult.NothingToPurge;
                }
            }
            else
            {
                var targets = new List<int>(province.ChurchOwnerIds.Count);
                for (int i = 0; i < province.ChurchOwnerIds.Count; i++)
                {
                    int ownerId = province.ChurchOwnerIds[i];
                    if (ownerId != playerId && !targets.Contains(ownerId))
                    {
                        targets.Add(ownerId);
                    }
                }

                if (targets.Count == 0) return ActionResult.NothingToPurge;
                if (targets.Count > 1) return ActionResult.InvalidBattleTarget;
                resolvedTarget = targets[0];
            }

            if (_state.HasOpenBorders(playerId, resolvedTarget))
            {
                return ActionResult.OpenBordersActive;
            }

            _state.SetProvince(province.WithoutChurch(resolvedTarget).WithoutPresence(resolvedTarget));
            _state.AddVictoryPoints(_state.CurrentPlayerIndex, 1);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        public ActionResult CleanseProvince(int provinceId, int? targetPlayerId = null)
        {
            var player = _state.CurrentPlayer;
            var check = ValidatePresence(provinceId, true);
            if (check != ActionResult.Ok) return check;

            var province = _state.Provinces[provinceId];
            int resolvedTarget;
            if (targetPlayerId.HasValue)
            {
                resolvedTarget = targetPlayerId.Value;
                if (resolvedTarget == player.PlayerId || !HasCleanseTargetForPlayer(province, resolvedTarget))
                {
                    return ActionResult.NothingToPurge;
                }
            }
            else
            {
                var targets = GetCleanseTargetPlayerIds(province, player.PlayerId);
                if (targets.Count == 0) return ActionResult.NothingToPurge;
                if (targets.Count > 1) return ActionResult.InvalidBattleTarget;
                resolvedTarget = targets[0];
            }

            if (_state.HasOpenBorders(player.PlayerId, resolvedTarget))
            {
                return ActionResult.OpenBordersActive;
            }

            _state.SetProvince(province.WithoutPresence(resolvedTarget));
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private int CountRebellionCellsForPlayer(int playerId)
        {
            int count = 0;
            for (int i = 0; i < _state.Provinces.Length; i++)
            {
                if (_state.Provinces[i].GetRebellionCell(playerId) != null) count++;
            }

            return count;
        }

        private bool IsAdjacentToOwnedRebellionCell(ProvinceState province, int playerId)
        {
            for (int i = 0; i < province.Neighbours.Count; i++)
            {
                int neighbourId = province.Neighbours[i];
                if (neighbourId >= 0 && neighbourId < _state.Provinces.Length
                    && _state.Provinces[neighbourId].GetRebellionCell(playerId) != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasCleanseTargetForPlayer(ProvinceState province, int targetPlayerId) =>
            province.HasPresenceOwnedBy(targetPlayerId) && !province.HasChurchOwnedBy(targetPlayerId);

        private static List<int> GetCleanseTargetPlayerIds(ProvinceState province, int actingPlayerId)
        {
            var targets = new List<int>();
            for (int i = 0; i < province.PresenceTokens.Count; i++)
            {
                int id = province.PresenceTokens[i].OwnerId;
                if (id != actingPlayerId && !province.HasChurchOwnedBy(id) && !targets.Contains(id))
                {
                    targets.Add(id);
                }
            }

            return targets;
        }

        private ActionResult ValidateOwnProvinceAction(int provinceId)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;
            if (_state.Provinces[provinceId].OwnerId != _state.CurrentPlayer.PlayerId)
                return ActionResult.NotYourProvince;
            return ActionResult.Ok;
        }

        private ActionResult ValidateAction(FactionType requiredFaction)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;
            if (_state.CurrentPlayer.Faction != requiredFaction) return ActionResult.WrongFaction;
            return ActionResult.Ok;
        }

        private ActionResult ValidatePresence(int provinceId, bool factionAllowed)
        {
            if (_state.IsGameOver) return ActionResult.GameOver;
            if (_state.CurrentPlayer.ActionPoints <= 0) return ActionResult.NoActionPoints;
            if (!factionAllowed) return ActionResult.WrongFaction;
            if (IndexOfPlayerUnitType(_state.Provinces[provinceId].Units, _state.CurrentPlayer.PlayerId,
                    UnitType.RegularMilitary) < 0)
            {
                return ActionResult.NoMilitaryUnits;
            }

            return ActionResult.Ok;
        }

        private ActionResult Recruit(int provinceId, int cost, UnitType type)
        {
            var province = _state.Provinces[provinceId];
            var player = _state.CurrentPlayer;
            if (player.Gold < cost) return ActionResult.NotEnoughGold;

            var units = new List<UnitInstance>(province.Units)
            {
                new(_state.NextUnitId++, player.PlayerId, player.Faction, type, 1, 1)
            };

            _state.SetProvince(province.WithUnits(units));
            _state.AddGold(_state.CurrentPlayerIndex, -cost);
            _state.SpendActionPoint();
            _state.NotifyStateChanged();
            return ActionResult.Ok;
        }

        private static int IndexOfPlayerUnitType(IReadOnlyList<UnitInstance> units, int playerId, UnitType type)
        {
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].OwnerPlayerId == playerId && units[i].Type == type) return i;
            }

            return -1;
        }
    }
}