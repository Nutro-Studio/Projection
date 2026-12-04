using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Setup;

namespace Core.Simulation
{
    internal sealed class GameSessionState
    {
        public readonly PlayerProfile[] Players;
        public readonly ProvinceState[] Provinces;
        public readonly int[] LastLandedOwnerIds;
        public readonly Dictionary<(int PlayerA, int PlayerB), WarRelation> WarRelations = new();
        public readonly Dictionary<(int PlayerA, int PlayerB), OpenBordersAgreement> OpenBorders = new();
        public readonly HashSet<(int ProposerId, int TargetId)> PendingOpenBordersOffers = new();
        public readonly Dictionary<(int EmbargoerId, int TargetId), EmbargoAgreement> Embargoes = new();
        public readonly Dictionary<int, int> MartialLawTurnByProvince = new();
        public readonly HashSet<int> EdgeProvinceIds = new();
        public readonly bool CrisisEnabled;
        public readonly GameBalanceConfig Config;
        public readonly Dictionary<int, ActiveCaravanRoute> ActiveCaravans = new();

        public SetupPhase SetupPhase;
        public int SetupCursor;
        public readonly HashSet<int> SetupCapitalIds = new();
        public readonly Dictionary<int, int> PlayerCapitalIds = new();
        public readonly HashSet<int> GuildsReachedProvinceThreshold = new();
        public readonly HashSet<int> CapitulatedZealots = new();
        public int MilitantCapitalId = -1;
        public int ZealotCapitalId = -1;
        public int CurrentPlayerIndex;
        public int NextUnitId;
        public int QualifyingCaravanRoutesThisTurn;
        public int TurnNumber = 1;
        public GuildRecoveryMode PendingGuildRecoveryMode = GuildRecoveryMode.None;
        public int PendingGuildRecoveryPlayerId = -1;
        public int PendingGuildRecoveryRemaining = 0;
        public int PendingGuildDescentFirstProvinceId = -1;
        public bool IsGameOver;

        public event Action StateChanged;
        public event Action<PlayerProfile> VictoryAchieved;
        public event Action<CombatReport> BattleResolved;
        public event Action<ConversionReport> ConversionResolved;
        public event Action<ProvinceState> ProvinceStateChanged;
        public event Action<UnitMovementReport> UnitsMoved;

        public PlayerProfile CurrentPlayer => Players[CurrentPlayerIndex];

        public int GetMartialLawCooldownRemaining(int provinceId)
        {
            if (!MartialLawTurnByProvince.TryGetValue(provinceId, out int lastTurn)) return 0;
            int elapsed = TurnNumber - lastTurn;
            return Math.Max(0, Config.MartialLawRebellionCooldownTurns - elapsed);
        }

        public GameSessionState(
            IReadOnlyList<PlayerProfile> players,
            IReadOnlyList<ProvinceState> provinces,
            bool crisisEnabled,
            GameBalanceConfig config = null,
            IReadOnlyList<int> edgeProvinceIds = null,
            SetupPhase initialSetupPhase = SetupPhase.Completed)
        {
            CrisisEnabled = crisisEnabled;
            Config = config ?? GameBalanceConfig.Default;
            SetupPhase = initialSetupPhase;
            if (edgeProvinceIds != null)
            {
                for (int i = 0; i < edgeProvinceIds.Count; i++)
                {
                    EdgeProvinceIds.Add(edgeProvinceIds[i]);
                }
            }
            Players = new PlayerProfile[players.Count];
            for (int i = 0; i < players.Count; i++)
            {
                Players[i] = players[i];
            }

            Provinces = new ProvinceState[provinces.Count];
            LastLandedOwnerIds = new int[provinces.Count];
            for (int i = 0; i < provinces.Count; i++)
            {
                Provinces[i] = provinces[i];
            }

            for (int i = 0; i < provinces.Count; i++)
            {
                var evaluated = BoardHegemonyEvaluator.Evaluate(Provinces[i], Players, CanCaptureProvinceFrom, Provinces);
                Provinces[i] = evaluated;
                LastLandedOwnerIds[i] = IsNonGuerrilla(evaluated.OwnerId)
                    ? evaluated.OwnerId
                    : ProvinceState.NeutralOwner;
                for (int u = 0; u < provinces[i].Units.Count; u++)
                {
                    NextUnitId = Math.Max(NextUnitId, provinces[i].Units[u].Id + 1);
                }
            }

            UpdateGuildProvinceThresholds();
        }

        public void SetProvince(ProvinceState province)
        {
            var evaluated = BoardHegemonyEvaluator.Evaluate(province, Players, CanCaptureProvinceFrom, Provinces);
            evaluated = EnsureSettlementName(evaluated);
            Provinces[evaluated.Id] = evaluated;
            if (IsNonGuerrilla(evaluated.OwnerId))
            {
                LastLandedOwnerIds[evaluated.Id] = evaluated.OwnerId;
            }
            UpdateGuildProvinceThresholds();
            ProvinceStateChanged?.Invoke(evaluated);
        }

        public void SetProvinceDirect(ProvinceState province)
        {
            province = EnsureSettlementName(province);
            Provinces[province.Id] = province;
            if (IsNonGuerrilla(province.OwnerId))
            {
                LastLandedOwnerIds[province.Id] = province.OwnerId;
            }
            UpdateGuildProvinceThresholds();
            ProvinceStateChanged?.Invoke(province);
        }

        private readonly Random _settlementNameRng = new();

        private ProvinceState EnsureSettlementName(ProvinceState province)
        {
            if (!string.IsNullOrEmpty(province.Name) || province.OwnerId == ProvinceState.NeutralOwner)
            {
                return province;
            }

            var owner = GetPlayer(province.OwnerId);
            if (owner == null) return province;

            var used = new HashSet<string>();
            for (int i = 0; i < Provinces.Length; i++)
            {
                if (!string.IsNullOrEmpty(Provinces[i].Name)) used.Add(Provinces[i].Name);
            }

            string picked = NationCatalog.PickRandomSettlementName(owner.GetNationId(), used, _settlementNameRng);
            return province.WithName(picked);
        }

        public void UpdateGuildProvinceThresholds()
        {
            for (int i = 0; i < Players.Length; i++)
            {
                var p = Players[i];
                if (p.Faction == FactionType.Guilds)
                {
                    if (CountProvinces(p.PlayerId) >= Config.CrisisProvinceThreshold)
                    {
                        GuildsReachedProvinceThreshold.Add(p.PlayerId);
                    }
                }
                else
                {
                    GuildsReachedProvinceThreshold.Remove(p.PlayerId);
                }
            }
        }

        public void AddGold(int playerIndex, int amount)
        {
            var player = Players[playerIndex];
            Players[playerIndex] = player with { Gold = player.Gold + amount };
        }

        public void AddVictoryPoints(int playerIndex, int amount)
        {
            var player = Players[playerIndex];
            Players[playerIndex] = player with { VictoryPoints = Math.Max(0, player.VictoryPoints + amount) };
            if (!IsGameOver && Players[playerIndex].VictoryPoints >= Config.VictoryPointsThreshold)
            {
                IsGameOver = true;
                VictoryAchieved?.Invoke(Players[playerIndex]);
            }
        }

        public void SpendActionPoint()
        {
            var player = CurrentPlayer;
            Players[CurrentPlayerIndex] = player with { ActionPoints = player.ActionPoints - 1 };
        }

        public int IndexOfPlayer(int playerId)
        {
            for (int i = 0; i < Players.Length; i++)
            {
                if (Players[i].PlayerId == playerId) return i;
            }

            return -1;
        }

        public PlayerProfile GetPlayer(int playerId)
        {
            int idx = IndexOfPlayer(playerId);
            return idx >= 0 ? Players[idx] : null;
        }

        public int CountProvinces(int playerId)
        {
            int count = 0;
            for (int i = 0; i < Provinces.Length; i++)
            {
                if (Provinces[i].OwnerId == playerId) count++;
            }

            return count;
        }

        public static (int PlayerA, int PlayerB) PairKey(int playerA, int playerB) =>
            playerA <= playerB ? (playerA, playerB) : (playerB, playerA);

        public bool IsNonGuerrilla(int playerId)
        {
            var p = GetPlayer(playerId);
            return p != null && p.Faction != FactionType.Guerrillas;
        }

        public WarRelation GetWarRelation(int playerA, int playerB) =>
            WarRelations.TryGetValue(PairKey(playerA, playerB), out var rel) ? rel : WarRelation.None;

        public OpenBordersAgreement GetOpenBordersAgreement(int playerA, int playerB) =>
            OpenBorders.TryGetValue(PairKey(playerA, playerB), out var ob) ? ob : OpenBordersAgreement.None;

        public EmbargoAgreement GetEmbargoAgreement(int embargoerId, int targetId) =>
            Embargoes.TryGetValue((embargoerId, targetId), out var emb) ? emb : EmbargoAgreement.None;

        public bool AreAtWar(int playerA, int playerB) =>
            playerA != playerB
            && IsNonGuerrilla(playerA)
            && IsNonGuerrilla(playerB)
            && GetWarRelation(playerA, playerB).IsAtWar;

        public bool HasOpenBorders(int playerA, int playerB) =>
            playerA != playerB
            && IsNonGuerrilla(playerA)
            && IsNonGuerrilla(playerB)
            && GetOpenBordersAgreement(playerA, playerB).IsActive;

        public bool IsEmbargoedBy(int embargoerId, int targetId) =>
            embargoerId != targetId
            && IsNonGuerrilla(embargoerId)
            && IsNonGuerrilla(targetId)
            && GetEmbargoAgreement(embargoerId, targetId).IsActive;

        public bool HasEmbargoBetween(int playerA, int playerB) =>
            IsEmbargoedBy(playerA, playerB) || IsEmbargoedBy(playerB, playerA);

        public bool IsEmbargoedByAny(int targetId)
        {
            if (!IsNonGuerrilla(targetId)) return false;
            for (int i = 0; i < Players.Length; i++)
            {
                int otherId = Players[i].PlayerId;
                if (otherId != targetId && IsEmbargoedBy(otherId, targetId))
                {
                    return true;
                }
            }

            return false;
        }

        public bool CanMilitaryEnter(int moverId, int targetOwnerId)
        {
            if (targetOwnerId == ProvinceState.NeutralOwner || targetOwnerId == moverId) return true;
            if (!IsNonGuerrilla(moverId) || !IsNonGuerrilla(targetOwnerId)) return true;
            return HasOpenBorders(moverId, targetOwnerId) || AreAtWar(moverId, targetOwnerId);
        }

        public bool CanCaptureProvinceFrom(int attackerId, int ownerId)
        {
            if (ownerId == ProvinceState.NeutralOwner || attackerId == ownerId) return true;
            if (!IsNonGuerrilla(attackerId) || !IsNonGuerrilla(ownerId)) return true;
            return AreAtWar(attackerId, ownerId);
        }

        public sealed class ActiveCaravanRoute
        {
            public readonly int TraderUnitId;
            public readonly List<int> Path;
            public readonly List<int> PriorProvinces;
            public readonly int PriorTraversedCount;
            public int CurrentStepIndex;

            public ActiveCaravanRoute(
                int traderUnitId,
                List<int> path,
                int currentStepIndex = 0,
                int priorTraversedCount = 0,
                List<int> priorProvinces = null)
            {
                TraderUnitId = traderUnitId;
                Path = path;
                CurrentStepIndex = currentStepIndex;
                PriorTraversedCount = priorTraversedCount;
                PriorProvinces = priorProvinces ?? new List<int>();
            }
        }

        public void NotifyStateChanged() => StateChanged?.Invoke();
        public void NotifyBattleResolved(CombatReport report) => BattleResolved?.Invoke(report);
        public void NotifyConversionResolved(ConversionReport report) => ConversionResolved?.Invoke(report);
        public void NotifyUnitsMoved(UnitMovementReport report) => UnitsMoved?.Invoke(report);
    }
}