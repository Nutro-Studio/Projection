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
        public readonly float DefensivePosture;
        public readonly float CatchUpAggression;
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

            float vpDeficitRatio = Math.Max(0f, (float)(MaxRivalVp - OurVp) / VictoryThreshold);
            CatchUpAggression = vpDeficitRatio >= 0.10f
                ? Math.Clamp((vpDeficitRatio - 0.08f) * 2.5f + (LeaderVpRatio >= 0.40f ? 0.20f : 0f), 0f, 1f)
                : 0f;

            float def = 0f;
            if (ActiveWarCount >= 2) def += 0.45f;
            if (MilitaryRatio < 0.85f) def += 0.35f;
            if (AreWeLeading && OurVpRatio >= 0.35f) def += MilitaryRatio < 1.15f ? 0.45f : 0.30f;
            DefensivePosture = Math.Clamp(def - CatchUpAggression * 0.35f, 0f, 1f);

            bool weOverHalf = OurVpRatio >= 0.50f;
            bool anyRivalOverHalf = false;
            for (int i = 0; i < session.Players.Count; i++)
            {
                var other = session.Players[i];
                if (other.PlayerId != PlayerId && (float)other.VictoryPoints / VictoryThreshold >= 0.50f)
                {
                    anyRivalOverHalf = true;
                    break;
                }
            }

            for (int i = 0; i < session.Players.Count; i++)
            {
                var other = session.Players[i];
                if (other.PlayerId == PlayerId) continue;

                float vpShare = (float)other.VictoryPoints / VictoryThreshold;
                float vpDiff = Math.Max(0f, (float)(other.VictoryPoints - OurVp) / VictoryThreshold);
                float priority = 1.0f + vpShare * 1.3f + vpDiff * 3.0f;

                if (other.PlayerId == LeaderPlayerId && vpShare >= 0.28f && other.VictoryPoints > OurVp)
                {
                    priority += 0.75f;
                }

                // Target any rival that starts doing well
                if (vpShare >= 0.35f)
                {
                    priority += (vpShare - 0.30f) * 0.8f;
                }

                // Same-faction competition (except Guerrillas)
                if (Actor.Faction != FactionType.Guerrillas && other.Faction == Actor.Faction)
                {
                    priority += 0.30f;
                }

                // AIs over 50% VP prioritize each other over <50% contenders
                bool otherOverHalf = vpShare >= 0.50f;
                if (weOverHalf)
                {
                    if (otherOverHalf)
                    {
                        priority += 0.65f + (vpShare - 0.50f) * 1.2f;
                    }
                    else if (anyRivalOverHalf)
                    {
                        priority *= 0.68f;
                    }
                }

                if (session.AreAtWar(PlayerId, other.PlayerId)) priority += 0.25f;
                if (other.Faction == FactionType.Zealots && vpShare >= 0.35f) priority += 0.20f;
                _rivalPriorities[other.PlayerId] = Math.Clamp(priority, 0.65f, 3.8f);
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

                // Counter-insurgency against open rebellions (any landed faction with military in the province)
                if (snap.Actor.Faction != FactionType.Guerrillas)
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
                        float score = (72f + openRebellions * 18f + (isOwnProvince ? 22f : 0f) + (isOwnCapital ? 24f : 0f) + snap.DefensivePosture * 12f) * maxRebelPriority;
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
                    float effectiveAggression = aggressionBias + snap.CatchUpAggression * 0.32f - snap.DefensivePosture * 0.18f;
                    if (ourStr < enemyStr && !(ourStr == enemyStr - 1 && effectiveAggression >= 1.15f))
                    {
                        continue;
                    }

                    if (snap.DefensivePosture >= 0.45f && p.OwnerId != playerId && ourStr == enemyStr && snap.GetRivalPriority(enemyId) < 1.8f)
                    {
                        continue;
                    }

                    // Avoid Guilds crossing the 3-province Crisis threshold by capturing foreign provinces
                    if (snap.Actor.Faction == FactionType.Guilds && snap.OurProvinceCount >= 2 && p.OwnerId != playerId)
                    {
                        continue;
                    }

                    int advantage = ourStr - enemyStr;
                    float baseScore = 44f + Math.Min(advantage, 3) * 10f;
                    if (p.OwnerId == playerId) baseScore += 18f + snap.DefensivePosture * 12f; // Defend our land
                    else if (p.OwnerId == enemyId) baseScore += 14f + snap.CatchUpAggression * 14f; // Conquest opportunity
                    if (session.IsSetupCapital(provinceId) && p.OwnerId == enemyId) baseScore += 16f;
                    if (p.HasChurchOwnedBy(enemyId)) baseScore += 8f;
                    if (snap.Actor.Faction != FactionType.Guerrillas && enemy.Faction == FactionType.Guerrillas)
                    {
                        baseScore += p.OwnerId == playerId ? 20f : 12f; // Landed factions actively suppress Guerrillas
                    }

                    float score = baseScore * effectiveAggression * snap.GetRivalPriority(enemyId);
                    score += snap.VpUrgency * 12f;
                    candidates.Add(new AiCandidateAction(score, () => session.InitiateBattle(provinceId, enemyId)));
                }
            }
        }

        public static bool ExecuteBest(
            List<AiCandidateAction> candidates,
            AiBoardHelper helper,
            float ourVpRatio = 0f)
        {
            if (candidates.Count == 0) return false;

            // Starting from 50% VP, increase AI randomness by +5% for every new 10% VP band
            int extraSteps = ourVpRatio >= 0.50f ? (int)Math.Floor((ourVpRatio - 0.50f) / 0.10f) + 1 : 0;
            float extraRandomness = Math.Clamp(extraSteps * 0.05f, 0f, 0.30f);

            // Apply controlled per-step utility jitter so AI choices are genuinely varied across matches
            float halfRange = 0.14f + extraRandomness;
            float minJitter = 1f - halfRange;
            float jitterSpan = halfRange * 2f;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Score > 0f)
                {
                    float jitter = minJitter + (float)helper.Rng.NextDouble() * jitterSpan;
                    candidates[i] = new AiCandidateAction(candidates[i].Score * jitter, candidates[i].Execute);
                }
            }

            // Sort descending by jittered score
            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));

            // Occasional human-like suboptimal choice ("random mistake") from time to time
            double mistakeChance = 0.08 + extraRandomness;
            if (candidates.Count >= 3 && helper.Rng.NextDouble() < mistakeChance)
            {
                int maxMistakeIndex = Math.Min(candidates.Count, 6 + extraSteps);
                int mistakeIndex = helper.Rng.Next(1, maxMistakeIndex);
                if (candidates[mistakeIndex].Score > 0f && candidates[mistakeIndex].Execute() == ActionResult.Ok)
                {
                    return true;
                }
            }

            double temperature = 11.0 * (1.0 + extraRandomness * 2.0);
            float bandRatio = Math.Max(0.35f, 0.58f - extraRandomness * 0.5f);
            while (candidates.Count > 0)
            {
                float bestScore = candidates[0].Score;
                if (bestScore <= 0f) return false;

                float minBandScore = Math.Max(0.1f, bestScore * bandRatio);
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
