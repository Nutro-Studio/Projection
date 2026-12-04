using System;
using System.Collections.Generic;
using Core.Combat;
using Core.Simulation;
using Core.Actions;

namespace Presentation.Hud
{
    public enum TargetingMode
    {
        None,
        Move,
        Caravan,
        SelectGuildPostCapital,
        SelectGuildTrader,
        SelectGuildDescentCell,
        SelectFreeChurch,
        SelectFreeFort,
        SelectFreeRebellionCell,
        SelectFreeGuerrillaUnit
    }

    /// <summary>
    /// Selection and targeting state shared by the map input and the HUD buttons.
    /// </summary>
    public sealed class HudInteraction
    {
        public const int NoSelection = -1;

        private readonly GameSession _session;
        private readonly List<int> _caravanPath = new();
        private int _unitsToMove = int.MaxValue;
        private int _missionariesToConvert = 1;

        public event Action Changed;

        public int SelectedProvinceId { get; private set; } = NoSelection;
        public TargetingMode Targeting { get; private set; } = TargetingMode.None;
        public UnitType? SelectedUnitType { get; private set; }
        public bool HasUnitSelection => SelectedProvinceId != NoSelection && SelectedUnitType.HasValue;
        public bool IsShiftDialogOpen { get; private set; }
        public bool IsDiplomacyDialogOpen { get; private set; }
        public const int NoDiplomacyTarget = -1;
        public int SelectedDiplomacyTargetId { get; private set; } = NoDiplomacyTarget;
        public ActionResult LastResult { get; private set; } = ActionResult.Ok;

        public bool IsTargetingMove => Targeting == TargetingMode.Move;
        public bool IsTargetingCaravan => Targeting == TargetingMode.Caravan;
        public bool IsSelectingGuildCapital => Targeting == TargetingMode.SelectGuildPostCapital;
        public bool IsSelectingGuildRecovery =>
            Targeting == TargetingMode.SelectGuildPostCapital
            || Targeting == TargetingMode.SelectGuildTrader
            || Targeting == TargetingMode.SelectGuildDescentCell
            || Targeting == TargetingMode.SelectFreeChurch
            || Targeting == TargetingMode.SelectFreeFort
            || Targeting == TargetingMode.SelectFreeRebellionCell
            || Targeting == TargetingMode.SelectFreeGuerrillaUnit;
        public IReadOnlyList<int> CaravanPath => _caravanPath;

        public int MovableUnitCount =>
            SelectedProvinceId == NoSelection ? 0 : GetFilteredMovableUnitIds(SelectedProvinceId).Count;

        /// <summary>
        /// How many of the selected province's filtered movable units the next move takes. Defaults to all of them.
        /// </summary>
        public int UnitsToMove => Math.Clamp(_unitsToMove, Math.Min(1, MovableUnitCount), MovableUnitCount);

        public HudInteraction(GameSession session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
        }

        public void ClickUnitOnMap(int provinceId, int ownerPlayerId, UnitType unitType)
        {
            if (!_session.IsSetupComplete || Targeting != TargetingMode.None)
            {
                ClickProvince(provinceId);
                return;
            }

            LastResult = ActionResult.Ok;
            if (ownerPlayerId != _session.CurrentPlayer.PlayerId)
            {
                Select(provinceId);
                Changed?.Invoke();
                return;
            }

            if (SelectedProvinceId == provinceId && SelectedUnitType == unitType)
            {
                SelectedUnitType = null;
                Targeting = TargetingMode.None;
                _caravanPath.Clear();
            }
            else
            {
                Select(provinceId);
                SelectedUnitType = unitType;
            }

            Changed?.Invoke();
        }

        public void SelectUnit(UnitType unitType)
        {
            if (SelectedProvinceId == NoSelection) return;

            var units = _session.GetUnitsForPlayer(SelectedProvinceId, _session.CurrentPlayer.PlayerId, unitType);
            if (units.Count == 0) return;

            LastResult = ActionResult.Ok;
            if (Targeting == TargetingMode.Move || Targeting == TargetingMode.Caravan)
            {
                Targeting = TargetingMode.None;
                _caravanPath.Clear();
            }

            SelectedUnitType = SelectedUnitType == unitType ? null : unitType;
            _unitsToMove = int.MaxValue;
            _missionariesToConvert = 1;
            Changed?.Invoke();
        }

        public void ClearUnitSelection()
        {
            if (!SelectedUnitType.HasValue) return;

            SelectedUnitType = null;
            if (Targeting == TargetingMode.Move || Targeting == TargetingMode.Caravan)
            {
                Targeting = TargetingMode.None;
                _caravanPath.Clear();
            }

            Changed?.Invoke();
        }

        public void ToggleShiftDialog()
        {
            IsShiftDialogOpen = !IsShiftDialogOpen;
            if (IsShiftDialogOpen) IsDiplomacyDialogOpen = false;
            Changed?.Invoke();
        }

        public void CloseShiftDialog()
        {
            if (!IsShiftDialogOpen) return;

            IsShiftDialogOpen = false;
            Changed?.Invoke();
        }

        public void ToggleDiplomacyDialog()
        {
            IsDiplomacyDialogOpen = !IsDiplomacyDialogOpen;
            if (IsDiplomacyDialogOpen) IsShiftDialogOpen = false;
            SelectedDiplomacyTargetId = NoDiplomacyTarget;
            Changed?.Invoke();
        }

        public void CloseDiplomacyDialog()
        {
            if (!IsDiplomacyDialogOpen) return;

            IsDiplomacyDialogOpen = false;
            SelectedDiplomacyTargetId = NoDiplomacyTarget;
            Changed?.Invoke();
        }

        public void SelectDiplomacyTarget(int playerId)
        {
            SelectedDiplomacyTargetId = playerId;
            Changed?.Invoke();
        }

        public void ClearDiplomacyTarget()
        {
            if (SelectedDiplomacyTargetId == NoDiplomacyTarget) return;

            SelectedDiplomacyTargetId = NoDiplomacyTarget;
            Changed?.Invoke();
        }

        public void ClickProvince(int provinceId)
        {
            LastResult = ActionResult.Ok;

            if (!_session.IsSetupComplete)
            {
                Targeting = TargetingMode.None;
                LastResult = _session.SelectSetupProvince(provinceId);
                SelectedProvinceId = _session.IsSetupComplete ? NoSelection : provinceId;
                Changed?.Invoke();
                return;
            }

            if (Targeting == TargetingMode.None)
            {
                Select(provinceId);
                Changed?.Invoke();
                return;
            }

            if (Targeting == TargetingMode.Caravan)
            {
                HandleCaravanWaypointClick(provinceId);
                Changed?.Invoke();
                return;
            }

            if (IsSelectingGuildRecovery)
            {
                LastResult = Targeting switch
                {
                    TargetingMode.SelectGuildPostCapital => _session.PlaceTransitionTradingPost(provinceId),
                    TargetingMode.SelectGuildTrader => _session.PlaceFreeTrader(provinceId),
                    TargetingMode.SelectGuildDescentCell => _session.PlaceGuildDescentCell(provinceId),
                    TargetingMode.SelectFreeChurch => _session.PlaceFreeChurch(provinceId),
                    TargetingMode.SelectFreeFort => _session.PlaceFreeFort(provinceId),
                    TargetingMode.SelectFreeRebellionCell => _session.PlaceFreeRebellionCell(provinceId),
                    TargetingMode.SelectFreeGuerrillaUnit => _session.PlaceFreeGuerrillaUnit(provinceId),
                    _ => ActionResult.Ok
                };
                if (LastResult == ActionResult.Ok)
                {
                    Select(provinceId);
                    SyncPendingTargeting();
                }

                Changed?.Invoke();
                return;
            }

            int origin = SelectedProvinceId;
            Targeting = TargetingMode.None;

            if (provinceId == origin || origin == NoSelection)
            {
                Changed?.Invoke();
                return;
            }

            LastResult = _session.MoveArmy(new MoveUnitsCommand(origin, provinceId, TakeUnitsToMove(origin)));
            if (LastResult == ActionResult.Ok)
            {
                Select(provinceId);
            }

            Changed?.Invoke();
        }

        private void HandleCaravanWaypointClick(int provinceId)
        {
            int lastNode = _caravanPath[_caravanPath.Count - 1];
            if (provinceId == lastNode && _caravanPath.Count >= 2)
            {
                ExecuteCaravan();
                return;
            }

            int existingIdx = _caravanPath.IndexOf(provinceId);
            if (existingIdx > 0)
            {
                _caravanPath.RemoveRange(existingIdx + 1, _caravanPath.Count - (existingIdx + 1));
                return;
            }

            if (existingIdx < 0 && _session.Provinces[lastNode].IsAdjacentTo(provinceId))
            {
                _caravanPath.Add(provinceId);
                return;
            }

            LastResult = ActionResult.NotAdjacent;
        }

        public void ExecuteCaravan()
        {
            if (_caravanPath.Count < 2)
            {
                CancelTargeting();
                return;
            }

            int landingProvince = _caravanPath[Math.Min(_caravanPath.Count - 1, 2)];
            LastResult = _session.RunCaravan(_caravanPath);
            _caravanPath.Clear();
            Targeting = TargetingMode.None;
            if (LastResult == ActionResult.Ok)
            {
                Select(landingProvince);
            }

            Changed?.Invoke();
        }

        public void AdvanceCaravan()
        {
            if (SelectedProvinceId == NoSelection) return;

            var path = _session.GetAssignedCaravanPath(SelectedProvinceId, _session.CurrentPlayer.PlayerId);
            int currentIdx = -1;
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i] == SelectedProvinceId)
                {
                    currentIdx = i;
                    break;
                }
            }

            LastResult = _session.AdvanceCaravan(SelectedProvinceId);
            if (LastResult == ActionResult.Ok && currentIdx >= 0 && path.Count > 0)
            {
                int landingProvince = path[Math.Min(path.Count - 1, currentIdx + 2)];
                Select(landingProvince);
            }

            Changed?.Invoke();
        }

        public bool IsCaravanWaypoint(int provinceId)
        {
            if (Targeting == TargetingMode.Caravan && _caravanPath.Contains(provinceId))
            {
                return true;
            }

            if (SelectedProvinceId != NoSelection && _session.CurrentPlayer.Faction == FactionType.Guilds)
            {
                var assigned = _session.GetAssignedCaravanPath(SelectedProvinceId, _session.CurrentPlayer.PlayerId);
                for (int i = 0; i < assigned.Count; i++)
                {
                    if (assigned[i] == provinceId) return true;
                }
            }

            return false;
        }

        public void BeginCaravan()
        {
            if (SelectedProvinceId == NoSelection) return;

            _caravanPath.Clear();
            _caravanPath.Add(SelectedProvinceId);
            Targeting = TargetingMode.Caravan;
            Changed?.Invoke();
        }

        public void BuildTradingPost()
        {
            if (SelectedProvinceId == NoSelection) return;
            LastResult = _session.BuildTradingPost(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void HostileBuyout()
        {
            if (SelectedProvinceId == NoSelection) return;
            LastResult = _session.HostileBuyout(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void DeclareEmbargo(int targetPlayerId)
        {
            LastResult = _session.DeclareEmbargo(targetPlayerId);
            Changed?.Invoke();
        }

        public void RepealEmbargo(int targetPlayerId)
        {
            LastResult = _session.RepealEmbargo(targetPlayerId);
            Changed?.Invoke();
        }

        public void DeclareWar(int targetPlayerId)
        {
            LastResult = _session.DeclareWar(targetPlayerId);
            Changed?.Invoke();
        }

        public void MakeTruce(int targetPlayerId)
        {
            LastResult = _session.MakeTruce(targetPlayerId);
            Changed?.Invoke();
        }

        public void SignOpenBorders(int targetPlayerId)
        {
            LastResult = _session.SignOpenBorders(targetPlayerId);
            Changed?.Invoke();
        }

        public void AcceptOpenBorders(int proposerPlayerId)
        {
            LastResult = _session.AcceptOpenBorders(proposerPlayerId);
            Changed?.Invoke();
        }

        public void RejectOpenBorders(int proposerPlayerId)
        {
            LastResult = _session.RejectOpenBorders(proposerPlayerId);
            Changed?.Invoke();
        }

        public void RepealOpenBorders(int targetPlayerId)
        {
            LastResult = _session.RepealOpenBorders(targetPlayerId);
            Changed?.Invoke();
        }

        public void RaidCaravan(int guildPlayerId)
        {
            if (SelectedProvinceId == NoSelection) return;
            LastResult = _session.RaidCaravan(SelectedProvinceId, guildPlayerId);
            Changed?.Invoke();
        }

        public void LevyEscort(int sourcePlayerId)
        {
            if (SelectedProvinceId == NoSelection) return;
            LastResult = _session.LevyEscort(SelectedProvinceId, sourcePlayerId);
            Changed?.Invoke();
        }

        public void ClickEmptySpace()
        {
            if (IsSelectingGuildRecovery) return;

            LastResult = ActionResult.Ok;
            Targeting = TargetingMode.None;
            _caravanPath.Clear();
            IsShiftDialogOpen = false;
            IsDiplomacyDialogOpen = false;
            SelectedDiplomacyTargetId = NoDiplomacyTarget;
            Select(NoSelection);
            Changed?.Invoke();
        }

        public void CancelTargeting()
        {
            if (Targeting == TargetingMode.None || IsSelectingGuildRecovery) return;

            Targeting = TargetingMode.None;
            _caravanPath.Clear();
            Changed?.Invoke();
        }

        public void IncreaseUnitsToMove()
        {
            _unitsToMove = Math.Min(MovableUnitCount, UnitsToMove + 1);
            Changed?.Invoke();
        }

        public void DecreaseUnitsToMove()
        {
            _unitsToMove = Math.Max(1, UnitsToMove - 1);
            Changed?.Invoke();
        }

        public void BeginMove()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.ValidateMoveOrigin(SelectedProvinceId);
            if (LastResult == ActionResult.Ok && MovableUnitCount == 0)
            {
                LastResult = ActionResult.NoUnitsSelected;
            }

            Targeting = LastResult == ActionResult.Ok ? TargetingMode.Move : TargetingMode.None;
            Changed?.Invoke();
        }

        public void Attack(int defenderPlayerId)
        {
            if (SelectedProvinceId == NoSelection) return;

            Targeting = TargetingMode.None;
            LastResult = _session.InitiateBattle(SelectedProvinceId, defenderPlayerId);
            Changed?.Invoke();
        }

        public void AttackMissionaries(int defenderPlayerId)
        {
            if (SelectedProvinceId == NoSelection) return;

            Targeting = TargetingMode.None;
            LastResult = _session.AttackMissionaries(SelectedProvinceId, defenderPlayerId);
            Changed?.Invoke();
        }

        public void BuyUnit()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.BuyUnit(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void BuyMissionary()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.BuyMissionary(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void BuyTrader()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.BuyTrader(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void BuildFort()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.BuildFort(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void BuildChurch()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.BuildChurch(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void Consecrate()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.Consecrate(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void DivineConversion(int missionaryCount = 1)
        {
            if (SelectedProvinceId == NoSelection) return;

            Targeting = TargetingMode.None;
            LastResult = _session.DivineConversion(SelectedProvinceId, missionaryCount);
            Changed?.Invoke();
        }

        public void PlaceRebellionCell()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.PlaceRebellionCell(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void InciteRebellion()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.InciteRebellion(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void MartialLaw()
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.MartialLaw(SelectedProvinceId);
            Changed?.Invoke();
        }

        public void Inquisition(int? targetPlayerId = null)
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.Inquisition(SelectedProvinceId, targetPlayerId);
            Changed?.Invoke();
        }

        public void CleanseProvince(int? targetPlayerId = null)
        {
            if (SelectedProvinceId == NoSelection) return;

            LastResult = _session.CleanseProvince(SelectedProvinceId, targetPlayerId);
            Changed?.Invoke();
        }

        public void VoluntaryShift(FactionType targetFaction)
        {
            Targeting = TargetingMode.None;
            IsShiftDialogOpen = false;
            LastResult = _session.VoluntaryShift(targetFaction);
            Changed?.Invoke();
        }

        public void Ascend(FactionType targetLandedFaction)
        {
            Targeting = TargetingMode.None;
            IsShiftDialogOpen = false;
            LastResult = _session.Ascend(targetLandedFaction);
            Changed?.Invoke();
        }

        public void EndTurn()
        {
            LastResult = _session.EndTurn();
            Targeting = TargetingMode.None;
            IsShiftDialogOpen = false;
            IsDiplomacyDialogOpen = false;
            SelectedDiplomacyTargetId = NoDiplomacyTarget;
            _caravanPath.Clear();
            Select(NoSelection);
            Changed?.Invoke();
        }

        public bool IsValidMoveTarget(int provinceId)
        {
            if (Targeting == TargetingMode.Move)
            {
                return provinceId != SelectedProvinceId
                       && _session.Provinces[SelectedProvinceId].IsAdjacentTo(provinceId);
            }

            if (Targeting == TargetingMode.Caravan && _caravanPath.Count > 0)
            {
                int tail = _caravanPath[_caravanPath.Count - 1];
                return !_caravanPath.Contains(provinceId) && _session.Provinces[tail].IsAdjacentTo(provinceId);
            }

            if (Targeting == TargetingMode.SelectGuildPostCapital)
            {
                return _session.CanPlaceRecoveryTradingPost(provinceId);
            }

            if (Targeting == TargetingMode.SelectGuildTrader)
            {
                return _session.CanPlaceRecoveryTrader(provinceId);
            }

            if (Targeting == TargetingMode.SelectGuildDescentCell)
            {
                return _session.CanPlaceGuildDescentCell(provinceId);
            }

            if (Targeting == TargetingMode.SelectFreeChurch)
            {
                return _session.CanPlaceFreeChurch(provinceId);
            }

            if (Targeting == TargetingMode.SelectFreeFort)
            {
                return _session.CanPlaceFreeFort(provinceId);
            }

            if (Targeting == TargetingMode.SelectFreeRebellionCell)
            {
                return _session.CanPlaceFreeRebellionCell(provinceId);
            }

            if (Targeting == TargetingMode.SelectFreeGuerrillaUnit)
            {
                return _session.CanPlaceFreeGuerrillaUnit(provinceId);
            }

            return false;
        }

        private void Select(int provinceId)
        {
            SelectedProvinceId = provinceId;
            SelectedUnitType = null;
            _unitsToMove = int.MaxValue;
            _missionariesToConvert = 1;
        }

        private List<int> GetFilteredMovableUnitIds(int provinceId)
        {
            var units = _session.Provinces[provinceId].Units;
            int currentPlayerId = _session.CurrentPlayer.PlayerId;
            var ids = new List<int>(units.Count);

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.OwnerPlayerId != currentPlayerId || unit.HasActed) continue;
                if (SelectedUnitType.HasValue && unit.Type != SelectedUnitType.Value) continue;
                ids.Add(unit.Id);
            }

            return ids;
        }

        private List<int> TakeUnitsToMove(int provinceId)
        {
            int count = UnitsToMove;
            var movable = GetFilteredMovableUnitIds(provinceId);
            if (movable.Count > count)
            {
                movable.RemoveRange(count, movable.Count - count);
            }

            return movable;
        }

        public void Capitulate(int? targetPlayerId = null)
        {
            Targeting = TargetingMode.None;
            _caravanPath.Clear();
            LastResult = _session.Capitulate(targetPlayerId);
            if (LastResult == ActionResult.Ok)
            {
                IsDiplomacyDialogOpen = false;
                SelectedDiplomacyTargetId = NoDiplomacyTarget;
            }
            Changed?.Invoke();
        }

        public void SyncPendingTargeting()
        {
            switch (_session.PendingGuildRecoveryMode)
            {
                case GuildRecoveryMode.PlaceTradingPost:
                    Targeting = TargetingMode.SelectGuildPostCapital;
                    break;
                case GuildRecoveryMode.PlaceTrader:
                    Targeting = TargetingMode.SelectGuildTrader;
                    break;
                case GuildRecoveryMode.DescendToGuerrillaCells:
                    Targeting = TargetingMode.SelectGuildDescentCell;
                    break;
                case GuildRecoveryMode.PlaceFreeChurch:
                    Targeting = TargetingMode.SelectFreeChurch;
                    break;
                case GuildRecoveryMode.PlaceFreeFort:
                    Targeting = TargetingMode.SelectFreeFort;
                    break;
                case GuildRecoveryMode.PlaceFreeRebellionCell:
                    Targeting = TargetingMode.SelectFreeRebellionCell;
                    break;
                case GuildRecoveryMode.PlaceFreeGuerrillaUnit:
                    Targeting = TargetingMode.SelectFreeGuerrillaUnit;
                    break;
                default:
                    if (IsSelectingGuildRecovery)
                    {
                        Targeting = TargetingMode.None;
                    }
                    break;
            }
        }

        public int AvailableMissionaries =>
            SelectedProvinceId == NoSelection
                ? 0
                : _session.GetUnitsForPlayer(SelectedProvinceId, _session.CurrentPlayer.PlayerId, UnitType.Missionary)
                    .Count;

        public int MissionariesToConvert =>
            Math.Clamp(_missionariesToConvert, Math.Min(1, AvailableMissionaries), Math.Max(1, AvailableMissionaries));

        public void IncreaseMissionariesToConvert()
        {
            _missionariesToConvert = Math.Min(AvailableMissionaries, MissionariesToConvert + 1);
            Changed?.Invoke();
        }

        public void DecreaseMissionariesToConvert()
        {
            _missionariesToConvert = Math.Max(1, MissionariesToConvert - 1);
            Changed?.Invoke();
        }
    }
}