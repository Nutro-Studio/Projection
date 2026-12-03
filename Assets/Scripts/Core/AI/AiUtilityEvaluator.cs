using System;
using System.Collections.Generic;
using Core.Actions;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;

namespace Core.AI
{
    internal readonly struct AiCandidateAction
    {
        public readonly float Score;
        public readonly Func<ActionResult> Execute;

        public AiCandidateAction(float score, Func<ActionResult> execute)
        {
            Score = score;
            Execute = execute;
        }
    }

    internal sealed class AiSituationSnapshot
    {
        public readonly GameSession Session;
        public readonly PlayerProfile Actor;
        public readonly int PlayerId;
        public readonly GameBalanceConfig Config;
        public readonly int VictoryThreshold;
        public readonly int OurVp;
        public readonly int MaxRivalVp;
        public readonly int LeaderPlayerId;
        public readonly float OurVpRatio;
        public readonly float LeaderVpRatio;
        public readonly float VpUrgency;
        public readonly bool AreWeLeading;
        public readonly int OurMilitary;
        public readonly int MaxEnemyMilitary;
        public readonly float AvgEnemyMilitary;
        public readonly float MilitaryRatio;
        public readonly int OurProvinceCount;
        public readonly int ActiveWarCount;
        public readonly float TreasuryRatio;
        private readonly Dictionary<int, float> _rivalPriorities = new();

        private AiSituationSnapshot(GameSession session, AiBoardHelper helper)
        {
            Session = session;
            Actor = session.CurrentPlayer;
            PlayerId = Actor.PlayerId;
            Config = session.Config;
            VictoryThreshold = Math.Max(1, Config.VictoryPointsThreshold);
            OurVp = Actor.VictoryPoints;
            OurVpRatio = (float)OurVp / VictoryThreshold;

            OurMilitary = helper.CountPlayerMilitary(session, PlayerId);
            OurProvinceCount = helper.CountPlayerProvinces(session, PlayerId);
            ActiveWarCount = helper.CountActiveWars(session, PlayerId);

            int upkeepEstimate = Math.Max(2, OurMilitary + 4);
            TreasuryRatio = (float)Actor.Gold / upkeepEstimate;

            int maxRivalVp = 0;
            int leaderId = -1;
            int maxEnemyMil = 0;
            int totalEnemyMil = 0;
            int enemyCount = 0;

            for (int i = 0; i < session.Players.Count; i++)
            {
                var other = session.Players[i];
                if (other.PlayerId == PlayerId) continue;

                enemyCount++;
                int mil = helper.CountPlayerMilitary(session, other.PlayerId);
                totalEnemyMil += mil;
                if (mil > maxEnemyMil) maxEnemyMil = mil;

                if (other.VictoryPoints >= maxRivalVp)
                {
                    maxRivalVp = other.VictoryPoints;
                    leaderId = other.PlayerId;
                }
            }

            MaxRivalVp = maxRivalVp;
            LeaderPlayerId = leaderId;
            LeaderVpRatio = (float)Math.Max(OurVp, MaxRivalVp) / VictoryThreshold;
            VpUrgency = Math.Clamp(LeaderVpRatio, 0f, 1.25f);
            AreWeLeading = OurVp >= MaxRivalVp;

            MaxEnemyMilitary = maxEnemyMil;
            AvgEnemyMilitary = enemyCount > 0 ? (float)totalEnemyMil / enemyCount : 1f;
            MilitaryRatio = OurMilitary / Math.Max(1f, AvgEnemyMilitary);

            for (int i = 0; i < session.Players.Count; i++)
            {
                var other = session.Players[i];
                if (other.PlayerId == PlayerId) continue;

                float vpShare = (float)other.VictoryPoints / VictoryThreshold;
                float priority = 1.0f + vpShare * 1.1f;
                if (other.PlayerId == LeaderPlayerId && vpShare >= 0.45f && other.VictoryPoints > OurVp)
                {
                    float leadGap = (float)(other.VictoryPoints - OurVp) / VictoryThreshold;
                    priority += 0.65f + leadGap * 1.5f;
                }
                if (session.AreAtWar(PlayerId, other.PlayerId)) priority += 0.25f;
                if (other.Faction == FactionType.Zealots && vpShare >= 0.35f) priority += 0.20f;
                _rivalPriorities[other.PlayerId] = Math.Clamp(priority, 1.0f, 3.2f);
            }
        }

        public static AiSituationSnapshot Capture(GameSession session, AiBoardHelper helper) =>
            new AiSituationSnapshot(session, helper);

        public float GetRivalPriority(int targetPlayerId) =>
            _rivalPriorities.TryGetValue(targetPlayerId, out float p) ? p : 1.0f;
    }

    internal static class AiUtilityEvaluator
    {
        public static void AddHostilePresenceActions(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (session.GetUnitsForPlayer(provinceId, playerId, UnitType.RegularMilitary).Count == 0)
                {
                    continue;
                }

                bool isOwnProvince = p.OwnerId == playerId;
                bool isOwnCapital = session.IsSetupCapital(provinceId) && isOwnProvince;

                // Counter-insurgency against open rebellions in own provinces (all landed factions)
                if (isOwnProvince && snap.Actor.Faction != FactionType.Guerrillas)
                {
                    int openRebellions = 0;
                    float maxRebelPriority = 1f;
                    for (int c = 0; c < p.RebellionCells.Count; c++)
                    {
                        var cell = p.RebellionCells[c];
                        if (cell.IsOpenRebellion)
                        {
                            openRebellions++;
                            maxRebelPriority = Math.Max(maxRebelPriority, snap.GetRivalPriority(cell.OwnerId));
                        }
                    }

                    if (openRebellions > 0)
                    {
                        float score = (68f + openRebellions * 16f + (isOwnCapital ? 24f : 0f)) * maxRebelPriority;
                        candidates.Add(new AiCandidateAction(score, () => session.MartialLaw(provinceId)));
                    }
                }

                // Inquisition against enemy churches (any military unit can perform this, including rival Zealots)
                var inqTargets = session.GetInquisitionTargetIds(provinceId);
                for (int t = 0; t < inqTargets.Count; t++)
                {
                    int targetId = inqTargets[t];
                    if (session.HasOpenBorders(playerId, targetId)) continue;

                    float priority = snap.GetRivalPriority(targetId);
                    float score = (44f + (isOwnProvince ? 22f : 6f) + (isOwnCapital ? 14f : 0f)) * priority;
                    if (snap.Actor.Faction == FactionType.Zealots) score += 10f; // Deny rival Zealot church VP
                    candidates.Add(new AiCandidateAction(score, () => session.Inquisition(provinceId, targetId)));
                }

                // Cleanse enemy presence tokens (any military unit can perform this)
                var cleanseTargets = session.GetCleanseTargetIds(provinceId);
                for (int t = 0; t < cleanseTargets.Count; t++)
                {
                    int targetId = cleanseTargets[t];
                    if (session.HasOpenBorders(playerId, targetId)) continue;

                    float priority = snap.GetRivalPriority(targetId);
                    float score = (32f + (isOwnProvince ? 18f : 4f)) * priority;
                    candidates.Add(new AiCandidateAction(score, () => session.CleanseProvince(provinceId, targetId)));
                }

                // Attack enemy missionaries
                var missionaryEnemies = session.GetCoexistingMissionaryEnemyIds(provinceId);
                for (int m = 0; m < missionaryEnemies.Count; m++)
                {
                    int enemyId = missionaryEnemies[m];
                    var enemy = session.GetPlayer(enemyId);
                    if (enemy == null) continue;
                    if (snap.Actor.Faction != FactionType.Guerrillas
                        && enemy.Faction != FactionType.Guerrillas
                        && session.HasOpenBorders(playerId, enemyId))
                    {
                        continue;
                    }

                    float priority = snap.GetRivalPriority(enemyId);
                    float score = (36f + (isOwnProvince ? 16f : 4f)) * priority;
                    candidates.Add(new AiCandidateAction(score, () => session.AttackMissionaries(provinceId, enemyId)));
                }

                // Raid unescorted Guild traders
                for (int u = 0; u < p.Units.Count; u++)
                {
                    var unit = p.Units[u];
                    if (unit.Type != UnitType.Trader || unit.OwnerPlayerId == playerId) continue;

                    int guildId = unit.OwnerPlayerId;
                    bool canRaid = snap.Actor.Faction == FactionType.Guerrillas
                                   || session.AreAtWar(playerId, guildId);
                    if (!canRaid) continue;

                    float priority = snap.GetRivalPriority(guildId);
                    float lowGoldBoost = snap.TreasuryRatio < 1.2f ? 14f : 0f;
                    float score = (38f + lowGoldBoost) * priority;
                    candidates.Add(new AiCandidateAction(score, () => session.RaidCaravan(provinceId, guildId)));
                    break;
                }
            }
        }

        public static void AddBattleActions(
            AiSituationSnapshot snap,
            List<AiCandidateAction> candidates,
            float aggressionBias)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                int ourCount = session.GetUnitsForPlayer(provinceId, playerId, UnitType.RegularMilitary).Count;
                if (ourCount == 0) continue;

                var p = session.Provinces[provinceId];
                var enemies = session.GetCoexistingEnemyIds(provinceId);
                int ourStr = session.GetProvinceStrength(provinceId, playerId);

                for (int e = 0; e < enemies.Count; e++)
                {
                    int enemyId = enemies[e];
                    var enemy = session.GetPlayer(enemyId);
                    if (enemy == null) continue;

                    bool canFight = snap.Actor.Faction == FactionType.Guerrillas
                                    || enemy.Faction == FactionType.Guerrillas
                                    || session.AreAtWar(playerId, enemyId);
                    if (!canFight) continue;

                    int enemyStr = session.GetProvinceStrength(provinceId, enemyId);
                    if (p.HasFort && p.OwnerId == enemyId) enemyStr += 1;

                    // Avoid suicidal attacks unless desperate
                    if (ourStr < enemyStr && !(ourStr == enemyStr - 1 && aggressionBias >= 1.15f))
                    {
                        continue;
                    }

                    int advantage = ourStr - enemyStr;
                    float baseScore = 44f + Math.Min(advantage, 3) * 10f;
                    if (p.OwnerId == playerId) baseScore += 18f; // Defend our land
                    else if (p.OwnerId == enemyId) baseScore += 14f; // Conquest opportunity
                    if (session.IsSetupCapital(provinceId) && p.OwnerId == enemyId) baseScore += 16f;
                    if (p.HasChurchOwnedBy(enemyId)) baseScore += 8f;
                    if (snap.Actor.Faction != FactionType.Guerrillas && enemy.Faction == FactionType.Guerrillas)
                    {
                        baseScore += p.OwnerId == playerId ? 20f : 12f; // Landed factions actively suppress Guerrillas
                    }

                    float score = baseScore * aggressionBias * snap.GetRivalPriority(enemyId);
                    score += snap.VpUrgency * 12f;
                    candidates.Add(new AiCandidateAction(score, () => session.InitiateBattle(provinceId, enemyId)));
                }
            }
        }

        public static bool ExecuteBest(
            List<AiCandidateAction> candidates,
            AiBoardHelper helper)
        {
            if (candidates.Count == 0) return false;

            // Apply controlled per-step utility jitter so AI choices are genuinely varied across matches
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Score > 0f)
                {
                    float jitter = 0.86f + (float)helper.Rng.NextDouble() * 0.28f;
                    candidates[i] = new AiCandidateAction(candidates[i].Score * jitter, candidates[i].Execute);
                }
            }

            // Sort descending by jittered score
            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

            const double temperature = 11.0;
            while (candidates.Count > 0)
            {
                float bestScore = candidates[0].Score;
                if (bestScore <= 0f) return false;

                float minBandScore = Math.Max(0.1f, bestScore * 0.58f);
                int bandCount = 0;
                double totalWeight = 0;

                for (int i = 0; i < candidates.Count; i++)
                {
                    if (candidates[i].Score < minBandScore) break;
                    bandCount++;
                    totalWeight += Math.Exp((candidates[i].Score - bestScore) / temperature);
                }

                int chosenIndex = 0;
                if (bandCount > 1 && totalWeight > 0)
                {
                    double roll = helper.Rng.NextDouble() * totalWeight;
                    double acc = 0;
                    for (int i = 0; i < bandCount; i++)
                    {
                        acc += Math.Exp((candidates[i].Score - bestScore) / temperature);
                        if (roll <= acc)
                        {
                            chosenIndex = i;
                            break;
                        }
                    }
                }

                var chosen = candidates[chosenIndex];
                if (chosen.Execute() == ActionResult.Ok)
                {
                    return true;
                }

                candidates.RemoveAt(chosenIndex);
            }

            return false;
        }
    }
}
