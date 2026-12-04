using System;
using System.Collections.Generic;
using Core.Actions;
using Core.Board;
using Core.Combat;
using Core.Crisis;

namespace Core.Simulation
{
    public sealed class GameSession
    {
        public const int StartingGold = 10;
        public const int UnitCost = 3;
        public const int GuildUnitCost = 4;
        public const int ZealotUnitCost = 4;
        public const int MissionaryCost = 3;
        public const int TraderCost = 2;
        public const int ChurchCost = 4;
        public const int ChurchTithe = 1;
        public const int RebellionCellCost = 2;
        public const int ConversionLimit = 2;
        public const int VictoryPointsPerProvince = 1;
        public const int TradingPostCost = 4;
        public const int StartingTradingPostCount = 2;
        public const int CaravanBaseGainPerProvince = 2;
        public const int CaravanTransitToll = 1;
        public const int CaravanMinTraversedForVp = 3;
        public const int HostileBuyoutBaseCost = 6;
        public const int HostileBuyoutUnitPremium = 2;
        public const int HostileBuyoutBuildingPremium = 2;
        public const int DefaultLevyPrice = 4;
        public const int LevyDurationTurns = 5;
        public const int FortCost = 5;
        public const int BuildFortVp = 1;
        public const int CaptureOrCrushRebellionVp = 2;
        public const int BuildChurchVp = 2;
        public const int DefendRebellionVp = 2;

        private readonly GameSessionState _state;
        private readonly ICrisisDirector _crisisDirector;
        private readonly SetupHandler _setup;
        private readonly MovementAndCombatHandler _movement;
        private readonly FactionActionHandler _factionActions;
        private readonly GuildCommerceHandler _guildCommerce;
        private readonly TurnAndCrisisHandler _turnAndCrisis;
        private readonly DiplomacyHandler _diplomacy;

        public event Action StateChanged
        {
            add => _state.StateChanged += value;
            remove => _state.StateChanged -= value;
        }

        public event Action<CombatReport> BattleResolved
        {
            add => _state.BattleResolved += value;
            remove => _state.BattleResolved -= value;
        }

        public event Action<ConversionReport> ConversionResolved
        {
            add => _state.ConversionResolved += value;
            remove => _state.ConversionResolved -= value;
        }

        public event Action<ProvinceState> OnProvinceStateChanged
        {
            add => _state.ProvinceStateChanged += value;
            remove => _state.ProvinceStateChanged -= value;
        }

        public event Action<UnitMovementReport> UnitsMoved
        {
            add => _state.UnitsMoved += value;
            remove => _state.UnitsMoved -= value;
        }

        public GameBalanceConfig Config => _state.Config;
        public IReadOnlyList<PlayerProfile> Players => _state.Players;
        public IReadOnlyList<ProvinceState> Provinces => _state.Provinces;
        public PlayerProfile CurrentPlayer => _state.CurrentPlayer;
        public int TurnNumber => _state.TurnNumber;
        public bool IsGameOver => _state.IsGameOver;
        public SetupPhase SetupPhase => _state.SetupPhase;
        public bool IsSetupComplete => _setup.IsSetupComplete;

        public GameSession(
            ICombatService combatService,
            ICrisisDirector crisisDirector,
            IReadOnlyDictionary<FactionType, IFactionRuleset> rulesets,
            IDiceRoller contestDice,
            IReadOnlyList<PlayerProfile> players,
            IReadOnlyList<ProvinceState> provinces,
            bool crisisEnabled,
            GameBalanceConfig config = null,
            IReadOnlyList<int> edgeProvinceIds = null,
            SetupPhase initialSetupPhase = SetupPhase.Completed)
        {
            if (combatService == null) throw new ArgumentNullException(nameof(combatService));
            _crisisDirector = crisisDirector ?? throw new ArgumentNullException(nameof(crisisDirector));
            if (rulesets == null) throw new ArgumentNullException(nameof(rulesets));
            if (contestDice == null) throw new ArgumentNullException(nameof(contestDice));

            _state = new GameSessionState(
                players, provinces, crisisEnabled, config, edgeProvinceIds, initialSetupPhase);
            _setup = new SetupHandler(_state);
            _movement = new MovementAndCombatHandler(_state, combatService, rulesets, OnPossibleCrisisTrigger);
            _factionActions = new FactionActionHandler(_state, contestDice, OnPossibleCrisisTrigger);
            _guildCommerce = new GuildCommerceHandler(_state, _movement, OnPossibleCrisisTrigger);
            _turnAndCrisis = new TurnAndCrisisHandler(_state, crisisDirector, rulesets, _guildCommerce);
            _diplomacy = new DiplomacyHandler(_state);
            _state.VictoryAchieved += winner => _crisisDirector.CheckVictory(winner);
        }

        private void OnPossibleCrisisTrigger(int forcingPlayerId) =>
            _turnAndCrisis.CheckAndApplyForcedCrisis(forcingPlayerId);

        // Pre-Game Setup
        public bool IsValidSetupTarget(int provinceId) => _setup.IsValidSetupTarget(provinceId);
        public ActionResult SelectSetupProvince(int provinceId) => _setup.SelectSetupProvince(provinceId);
        public bool IsSetupCapital(int provinceId) => _state.SetupCapitalIds.Contains(provinceId);

        // Queries
        public PlayerProfile GetPlayer(int playerId) => _state.GetPlayer(playerId);
        public int CountOwnedTradingPosts(int playerId) => _guildCommerce.CountOwnedTradingPosts(playerId);

        public int CountPlayerUnitsOfType(int playerId, UnitType type) =>
            _guildCommerce.CountPlayerUnitsOfType(playerId, type);

        public bool IsEmbargoedBy(int targetOwnerId, int guildPlayerId) =>
            _state.IsEmbargoedBy(targetOwnerId, guildPlayerId);

        public bool HasEmbargoBetween(int playerA, int playerB) =>
            _state.HasEmbargoBetween(playerA, playerB);

        public bool AreAtWar(int playerA, int playerB) =>
            _state.AreAtWar(playerA, playerB);

        public bool HasOpenBorders(int playerA, int playerB) =>
            _state.HasOpenBorders(playerA, playerB);

        public WarRelation GetWarRelation(int playerA, int playerB) =>
            _state.GetWarRelation(playerA, playerB);

        public OpenBordersAgreement GetOpenBordersAgreement(int playerA, int playerB) =>
            _state.GetOpenBordersAgreement(playerA, playerB);

        public EmbargoAgreement GetEmbargoAgreement(int embargoerId, int targetId) =>
            _state.GetEmbargoAgreement(embargoerId, targetId);

        public bool CanMilitaryEnter(int moverId, int targetOwnerId) =>
            _state.CanMilitaryEnter(moverId, targetOwnerId);

        public int GetProvinceStrength(int provinceId, int playerId) =>
            GetPlayer(playerId) == null
                ? 0
                : BoardHegemonyEvaluator.CalculateStrength(_state.Provinces[provinceId], playerId, _state.Provinces);

        public List<UnitInstance> GetUnitsForPlayer(int provinceId, int playerId, UnitType? typeFilter = null) =>
            _movement.GetUnitsForPlayer(provinceId, playerId, typeFilter);

        public int GetRebellionCellCost(int provinceId) => _factionActions.GetRebellionCellCost(provinceId);

        public int GetMartialLawCooldownRemaining(int provinceId) => _state.GetMartialLawCooldownRemaining(provinceId);

        public int GetHostileBuyoutCost(int provinceId) => _guildCommerce.GetHostileBuyoutCost(provinceId);
        public int CountRebelProvinces(int playerId) => _turnAndCrisis.CountRebelProvinces(playerId);
        public int CountPresenceProvinces(int playerId) => _turnAndCrisis.CountPresenceProvinces(playerId);

        public int CountActiveRebellionProvinces(int playerId) =>
            _turnAndCrisis.CountActiveRebellionProvinces(playerId);

        public int CountMovableUnits(int provinceId)
        {
            var units = _state.Provinces[provinceId].Units;
            int currentPlayerId = CurrentPlayer.PlayerId;
            int movable = 0;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].OwnerPlayerId == currentPlayerId && !units[i].HasActed) movable++;
            }

            return movable;
        }

        public List<int> GetMovableUnitIds(int provinceId)
        {
            var units = _state.Provinces[provinceId].Units;
            int currentPlayerId = CurrentPlayer.PlayerId;
            var ids = new List<int>(units.Count);
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].OwnerPlayerId == currentPlayerId && !units[i].HasActed) ids.Add(units[i].Id);
            }

            return ids;
        }

        public bool HasAdjacentTradingPost(int provinceId, int playerId) =>
            ProvinceVisibility.HasAdjacentTradingPost(_state.Provinces, provinceId, playerId);

        public bool IsUnitVisibleTo(int provinceId, UnitInstance unit, int viewerPlayerId)
        {
            var owner = GetPlayer(unit.OwnerPlayerId);
            var ownerFaction = owner?.Faction ?? unit.OriginalFaction;
            var viewerFaction = GetPlayer(viewerPlayerId)?.Faction;
            return ProvinceVisibility.IsUnitVisibleTo(
                _state.Provinces[provinceId], unit, ownerFaction, viewerPlayerId, viewerFaction);
        }

        public List<int> GetCoexistingEnemyIds(int provinceId)
        {
            var province = _state.Provinces[provinceId];
            var units = province.Units;
            int currentPlayerId = CurrentPlayer.PlayerId;
            var currentFaction = CurrentPlayer.Faction;
            var enemyIds = new List<int>();
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.OwnerPlayerId != currentPlayerId
                    && unit.Type == UnitType.RegularMilitary
                    && !enemyIds.Contains(unit.OwnerPlayerId))
                {
                    var owner = _state.GetPlayer(unit.OwnerPlayerId);
                    if (owner != null && ProvinceVisibility.IsGuerrillaHiddenInProvince(
                            province, unit.OwnerPlayerId, owner.Faction, currentPlayerId, currentFaction))
                    {
                        continue;
                    }

                    enemyIds.Add(unit.OwnerPlayerId);
                }
            }

            return enemyIds;
        }

        public List<int> GetCoexistingMissionaryEnemyIds(int provinceId)
        {
            var units = _state.Provinces[provinceId].Units;
            int currentPlayerId = CurrentPlayer.PlayerId;
            var enemyIds = new List<int>();
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.OwnerPlayerId != currentPlayerId
                    && unit.Type == UnitType.Missionary
                    && !enemyIds.Contains(unit.OwnerPlayerId))
                {
                    enemyIds.Add(unit.OwnerPlayerId);
                }
            }

            return enemyIds;
        }

        public List<int> GetInquisitionTargetIds(int provinceId)
        {
            var province = _state.Provinces[provinceId];
            int currentPlayerId = CurrentPlayer.PlayerId;
            var targets = new List<int>(province.ChurchOwnerIds.Count);
            for (int i = 0; i < province.ChurchOwnerIds.Count; i++)
            {
                int ownerId = province.ChurchOwnerIds[i];
                if (ownerId != currentPlayerId && !targets.Contains(ownerId))
                {
                    targets.Add(ownerId);
                }
            }

            return targets;
        }

        public List<int> GetCleanseTargetIds(int provinceId)
        {
            var province = _state.Provinces[provinceId];
            int currentPlayerId = CurrentPlayer.PlayerId;
            var targets = new List<int>();
            for (int i = 0; i < province.PresenceTokens.Count; i++)
            {
                int ownerId = province.PresenceTokens[i].OwnerId;
                if (ownerId != currentPlayerId && !province.HasChurchOwnedBy(ownerId) && !targets.Contains(ownerId))
                {
                    targets.Add(ownerId);
                }
            }

            return targets;
        }

        public bool CanPlaceRebellionCell(int provinceId, int playerId)
        {
            if (provinceId < 0 || provinceId >= _state.Provinces.Length) return false;
            var province = _state.Provinces[provinceId];
            if (province.OwnerId == ProvinceState.NeutralOwner) return false;
            if (_state.GetMartialLawCooldownRemaining(provinceId) > 0) return false;
            if (province.GetRebellionCell(playerId) != null) return false;

            int cellCount = CountRebelProvinces(playerId);
            if (cellCount >= _state.Config.AscensionProvinceThreshold) return false;
            if (cellCount == 0) return true;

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

        // Movement & Combat
        public ActionResult ValidateMoveOrigin(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _movement.ValidateMoveOrigin(provinceId);

        public ActionResult MoveArmy(MoveUnitsCommand command) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _movement.MoveArmy(command);

        public ActionResult InitiateBattle(int provinceId, int defenderPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _movement.InitiateBattle(provinceId, defenderPlayerId);

        public ActionResult AttackMissionaries(int provinceId, int defenderPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _movement.AttackMissionaries(provinceId, defenderPlayerId);

        // Faction Actions
        public ActionResult BuyUnit(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.BuyUnit(provinceId);

        public ActionResult BuyMissionary(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.BuyMissionary(provinceId);

        public ActionResult BuildFort(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.BuildFort(provinceId);

        public ActionResult BuildChurch(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.BuildChurch(provinceId);

        public ActionResult Consecrate(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.Consecrate(provinceId);

        public ActionResult DivineConversion(int provinceId, int missionaryCount = 1) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.DivineConversion(provinceId, missionaryCount);

        public ActionResult PlaceRebellionCell(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.PlaceRebellionCell(provinceId);

        public ActionResult InciteRebellion(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.InciteRebellion(provinceId);

        public ActionResult MartialLaw(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.MartialLaw(provinceId);

        public ActionResult Inquisition(int provinceId, int? targetPlayerId = null) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.Inquisition(provinceId, targetPlayerId);

        public ActionResult CleanseProvince(int provinceId, int? targetPlayerId = null) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _factionActions.CleanseProvince(provinceId, targetPlayerId);

        // Guild Commerce & Counters
        public ActionResult BuyTrader(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.BuyTrader(provinceId);

        public ActionResult BuildTradingPost(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.BuildTradingPost(provinceId);

        public ActionResult RunCaravan(IReadOnlyList<int> path) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.RunCaravan(path);

        // Diplomacy
        public ActionResult DeclareWar(int targetPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.DeclareWar(targetPlayerId);

        public ActionResult MakeTruce(int targetPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.MakeTruce(targetPlayerId);

        public ActionResult SignOpenBorders(int targetPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.SignOpenBorders(targetPlayerId);

        public ActionResult AcceptOpenBorders(int proposerPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.AcceptOpenBorders(proposerPlayerId);

        public ActionResult RejectOpenBorders(int proposerPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.RejectOpenBorders(proposerPlayerId);

        public bool HasPendingOpenBordersOffer(int proposerId, int targetId) =>
            _state.PendingOpenBordersOffers.Contains((proposerId, targetId))
            && _state.IsNonGuerrilla(proposerId)
            && _state.IsNonGuerrilla(targetId);

        public IReadOnlyList<int> GetIncomingOpenBordersOfferProposerIds(int targetPlayerId)
        {
            var result = new List<int>();
            if (!_state.IsNonGuerrilla(targetPlayerId)) return result;

            for (int i = 0; i < _state.Players.Length; i++)
            {
                int otherId = _state.Players[i].PlayerId;
                if (otherId != targetPlayerId && HasPendingOpenBordersOffer(otherId, targetPlayerId))
                {
                    result.Add(otherId);
                }
            }

            return result;
        }

        public ActionResult RepealOpenBorders(int targetPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.RepealOpenBorders(targetPlayerId);

        public ActionResult DeclareEmbargo(int targetPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.DeclareEmbargo(targetPlayerId);

        public ActionResult RepealEmbargo(int targetPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _diplomacy.RepealEmbargo(targetPlayerId);

        public ActionResult RaidCaravan(int provinceId, int guildPlayerId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.RaidCaravan(provinceId, guildPlayerId);

        public ActionResult HostileBuyout(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.HostileBuyout(provinceId);

        public ActionResult LevyEscort(int provinceId, int sourcePlayerId, int? goldPrice = null) =>
            !IsSetupComplete
                ? ActionResult.SetupInProgress
                : _guildCommerce.LevyEscort(provinceId, sourcePlayerId,
                    goldPrice ?? _state.Config.DefaultLevyPrice);

        // Turn & Crisis
        public bool CanCapitulate() => IsSetupComplete && !IsGameOver && _crisisDirector.CanCapitulate(CurrentPlayer);

        public bool CanCapitulateTo(int targetPlayerId) =>
            CanCapitulate() && _state.AreAtWar(CurrentPlayer.PlayerId, targetPlayerId);

        public bool CanVoluntaryShift(FactionType targetFaction) =>
            IsSetupComplete && !IsGameOver && CurrentPlayer.ActionPoints > 0 &&
            _crisisDirector.CanTriggerVoluntaryShift(CurrentPlayer, targetFaction,
                _state.CountProvinces(CurrentPlayer.PlayerId));

        public bool CanAscend() =>
            IsSetupComplete && !IsGameOver && CurrentPlayer.ActionPoints > 0 &&
            _crisisDirector.CanTriggerAscension(
                CurrentPlayer,
                CountRebelProvinces(CurrentPlayer.PlayerId),
                CountActiveRebellionProvinces(CurrentPlayer.PlayerId));

        public ActionResult EndTurn() =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.EndTurn();

        public ActionResult Capitulate(int? targetPlayerId = null) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.Capitulate(targetPlayerId);

        public ActionResult VoluntaryShift(FactionType targetFaction) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.VoluntaryShift(targetFaction);

        public ActionResult Ascend(FactionType targetLandedFaction) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.Ascend(targetLandedFaction);

        public int GetTradingPostBuildCost(int playerId) => _guildCommerce.GetTradingPostBuildCost(playerId);

        public bool HasAssignedCaravan(int provinceId, int playerId) =>
            _guildCommerce.HasAssignedCaravan(provinceId, playerId);

        public bool HasCaravanNeedingReassignment(int provinceId, int playerId) =>
            _guildCommerce.HasCaravanNeedingReassignment(provinceId, playerId);

        public IReadOnlyList<int> GetAssignedCaravanPath(int provinceId, int playerId) =>
            _guildCommerce.GetAssignedCaravanPath(provinceId, playerId);

        public ActionResult AdvanceCaravan(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.AdvanceCaravan(provinceId);

        public GuildRecoveryMode PendingGuildRecoveryMode =>
            IsSetupComplete && !IsGameOver && _state.PendingGuildRecoveryPlayerId == CurrentPlayer.PlayerId
                ? _state.PendingGuildRecoveryMode
                : GuildRecoveryMode.None;

        public bool IsAwaitingGuildCapitalSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.PlaceTradingPost
            && _state.PendingGuildRecoveryRemaining > 0;

        public int PendingGuildTransitionPostsRemaining =>
            IsAwaitingGuildCapitalSelection ? _state.PendingGuildRecoveryRemaining : 0;

        public bool IsAwaitingGuildTraderSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.PlaceTrader;

        public bool IsAwaitingGuildDescentSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.DescendToGuerrillaCells
            && _state.PendingGuildRecoveryRemaining > 0;

        public bool IsAwaitingFreeChurchSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.PlaceFreeChurch;

        public bool IsAwaitingFreeFortSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.PlaceFreeFort;

        public bool IsAwaitingFreeRebellionCellSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.PlaceFreeRebellionCell;

        public bool IsAwaitingFreeGuerrillaUnitSelection =>
            PendingGuildRecoveryMode == GuildRecoveryMode.PlaceFreeGuerrillaUnit;

        public int PendingGuildDescentRemaining =>
            IsAwaitingGuildDescentSelection ? _state.PendingGuildRecoveryRemaining : 0;

        public bool CanPlaceRecoveryTradingPost(int provinceId) =>
            IsAwaitingGuildCapitalSelection && _guildCommerce.CanPlaceFreeTradingPost(provinceId, CurrentPlayer.PlayerId);

        public bool CanPlaceRecoveryTrader(int provinceId) =>
            IsAwaitingGuildTraderSelection && _guildCommerce.CanPlaceFreeTrader(provinceId, CurrentPlayer.PlayerId);

        public bool CanPlaceGuildDescentCell(int provinceId) =>
            IsAwaitingGuildDescentSelection && _turnAndCrisis.CanPlaceGuildDescentCell(provinceId, CurrentPlayer.PlayerId);

        public bool CanPlaceFreeChurch(int provinceId) =>
            IsAwaitingFreeChurchSelection && _turnAndCrisis.CanPlaceFreeChurch(provinceId, CurrentPlayer.PlayerId);

        public bool CanPlaceFreeFort(int provinceId) =>
            IsAwaitingFreeFortSelection && _turnAndCrisis.CanPlaceFreeFort(provinceId, CurrentPlayer.PlayerId);

        public bool CanPlaceFreeRebellionCell(int provinceId) =>
            IsAwaitingFreeRebellionCellSelection && _turnAndCrisis.CanPlaceFreeRebellionCell(provinceId, CurrentPlayer.PlayerId);

        public bool CanPlaceFreeGuerrillaUnit(int provinceId) =>
            IsAwaitingFreeGuerrillaUnitSelection && _turnAndCrisis.CanPlaceFreeGuerrillaUnit(provinceId, CurrentPlayer.PlayerId);

        public ActionResult PlaceTransitionTradingPost(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.PlaceTransitionTradingPost(provinceId);

        public ActionResult PlaceFreeTrader(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _guildCommerce.PlaceFreeTrader(provinceId);

        public ActionResult PlaceGuildDescentCell(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.PlaceGuildDescentCell(provinceId);

        public ActionResult PlaceFreeChurch(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.PlaceFreeChurch(provinceId);

        public ActionResult PlaceFreeFort(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.PlaceFreeFort(provinceId);

        public ActionResult PlaceFreeRebellionCell(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.PlaceFreeRebellionCell(provinceId);

        public ActionResult PlaceFreeGuerrillaUnit(int provinceId) =>
            !IsSetupComplete ? ActionResult.SetupInProgress : _turnAndCrisis.PlaceFreeGuerrillaUnit(provinceId);
    }
}