using System;
using System.Collections.Generic;
using Core.Actions;
using Core.Board;
using Core.Combat;
using Core.Simulation;

namespace Core.AI
{
    internal interface IFactionAiStrategy
    {
        bool TryExecuteNextAction(GameSession session, AiBoardHelper helper);
    }

    internal sealed class MilitantAiStrategy : IFactionAiStrategy
    {
        public bool TryExecuteNextAction(GameSession session, AiBoardHelper helper)
        {
            if (session.CurrentPlayer.ActionPoints <= 0) return false;

            var snap = AiSituationSnapshot.Capture(session, helper);
            var candidates = new List<AiCandidateAction>();

            // 1. Shared hostile & battle utility
            AiUtilityEvaluator.AddHostilePresenceActions(snap, candidates);
            AiUtilityEvaluator.AddBattleActions(snap, candidates, aggressionBias: 1.08f);

            // 2. Military recruitment utility (scaled by military need & treasury)
            AddRecruitCandidates(snap, candidates);

            // 3. Fortification utility (border threat & capital protection vs expansion)
            AddFortCandidates(snap, candidates);

            // 4. Strategic military movement utility (capture, reinforce, hunt leaders)
            AddMoveCandidates(snap, helper, candidates);

            return AiUtilityEvaluator.ExecuteBest(candidates, helper);
        }

        private static void AddRecruitCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            var config = snap.Config;
            if (snap.Actor.Gold < config.UnitCost) return;

            float needFactor = snap.MilitaryRatio < 1.0f ? 28f : (snap.MilitaryRatio < 1.4f ? 14f : 4f);
            float warFactor = snap.ActiveWarCount * 10f;
            float economyFactor = snap.TreasuryRatio >= 1.5f ? 12f : (snap.TreasuryRatio < 0.8f ? -18f : 0f);

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId != snap.PlayerId) continue;

                int localUnits = session.GetUnitsForPlayer(provinceId, snap.PlayerId, UnitType.RegularMilitary).Count;
                bool isFrontline = false;
                for (int n = 0; n < p.Neighbours.Count; n++)
                {
                    int owner = session.Provinces[p.Neighbours[n]].OwnerId;
                    if (owner != snap.PlayerId && (owner == ProvinceState.NeutralOwner || session.AreAtWar(snap.PlayerId, owner)))
                    {
                        isFrontline = true;
                        break;
                    }
                }

                bool isCapital = session.IsSetupCapital(provinceId);
                float score = 18f + needFactor + warFactor + economyFactor
                              + (isCapital ? 8f : 0f)
                              + (isFrontline ? 10f : 0f)
                              - localUnits * 2.5f;
                candidates.Add(new AiCandidateAction(score, () => session.BuyUnit(provinceId)));
            }
        }

        private static void AddFortCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            var config = snap.Config;
            if (snap.Actor.Gold < config.FortCost) return;

            float safetyNeed = snap.ActiveWarCount > 0 ? 12f : 0f;
            if (snap.MilitaryRatio < 0.9f) safetyNeed += 10f;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId != snap.PlayerId || p.HasFort) continue;

                bool bordersHostile = false;
                for (int n = 0; n < p.Neighbours.Count; n++)
                {
                    int owner = session.Provinces[p.Neighbours[n]].OwnerId;
                    if (owner != snap.PlayerId && owner != ProvinceState.NeutralOwner)
                    {
                        bordersHostile = true;
                        break;
                    }
                }

                bool isCapital = session.IsSetupCapital(provinceId);
                if (!isCapital && !bordersHostile) continue;

                float score = 14f + safetyNeed
                              + (isCapital ? 18f : 8f)
                              + (snap.TreasuryRatio > 1.8f ? 10f : -6f)
                              + (snap.VpUrgency * 6f);
                candidates.Add(new AiCandidateAction(score, () => session.BuildFort(provinceId)));
            }
        }

        private static void AddMoveCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int fromId = i;
                if (session.ValidateMoveOrigin(fromId) != ActionResult.Ok) continue;

                var movableIds = session.GetMovableUnitIds(fromId);
                var movableMilitary = new List<int>();
                for (int u = 0; u < movableIds.Count; u++)
                {
                    var units = session.Provinces[fromId].Units;
                    for (int k = 0; k < units.Count; k++)
                    {
                        if (units[k].Id == movableIds[u] && units[k].Type == UnitType.RegularMilitary)
                        {
                            movableMilitary.Add(movableIds[u]);
                            break;
                        }
                    }
                }

                if (movableMilitary.Count == 0) continue;

                var fromProv = session.Provinces[fromId];
                bool leaveGarrison = fromProv.OwnerId == playerId && session.IsSetupCapital(fromId) && movableMilitary.Count > 1;
                int sendCount = leaveGarrison ? movableMilitary.Count - 1 : movableMilitary.Count;
                var sendIds = movableMilitary.GetRange(0, sendCount);

                // Direct neighbour targets
                for (int n = 0; n < fromProv.Neighbours.Count; n++)
                {
                    int toId = fromProv.Neighbours[n];
                    var toProv = session.Provinces[toId];
                    if (!session.CanMilitaryEnter(playerId, toProv.OwnerId)) continue;

                    int enemyDefence = toProv.OwnerId == playerId
                        ? 0
                        : helper.EstimateEnemyProvinceDefence(session, toId, playerId);

                    float targetScore = 0f;
                    if (toProv.OwnerId == ProvinceState.NeutralOwner && sendCount >= enemyDefence)
                    {
                        targetScore = 44f + snap.VpUrgency * 16f - enemyDefence * 4f;
                    }
                    else if (toProv.OwnerId != playerId && session.AreAtWar(playerId, toProv.OwnerId) && sendCount >= enemyDefence)
                    {
                        float prio = snap.GetRivalPriority(toProv.OwnerId);
                        bool isEnemyCapital = session.IsSetupCapital(toId);
                        targetScore = (46f + (isEnemyCapital ? 20f : 0f) + snap.VpUrgency * 14f) * prio;
                    }
                    else if (toProv.OwnerId == playerId)
                    {
                        // Reinforce own province with open rebellion, Guerrillas, rival church, or enemy army
                        bool hasOpenRebellion = false;
                        for (int c = 0; c < toProv.RebellionCells.Count; c++)
                        {
                            if (toProv.RebellionCells[c].IsOpenRebellion)
                            {
                                hasOpenRebellion = true;
                                break;
                            }
                        }

                        if (hasOpenRebellion) targetScore = 48f;
                        else if (session.GetInquisitionTargetIds(toId).Count > 0) targetScore = 38f;
                        else if (session.GetCoexistingEnemyIds(toId).Count > 0) targetScore = 36f;
                    }

                    if (targetScore > 0f)
                    {
                        candidates.Add(new AiCandidateAction(
                            targetScore,
                            () => session.MoveArmy(new MoveUnitsCommand(fromId, toId, sendIds))));
                    }
                }

                // BFS advance toward best distant target if not already next to a great target
                int nextStep = helper.FindNextStepToward(
                    session,
                    fromId,
                    pid =>
                    {
                        var p = session.Provinces[pid];
                        if (p.OwnerId == playerId)
                        {
                            for (int c = 0; c < p.RebellionCells.Count; c++)
                            {
                                if (p.RebellionCells[c].IsOpenRebellion) return true;
                            }
                            if (session.GetInquisitionTargetIds(pid).Count > 0) return true;
                            if (session.GetCoexistingEnemyIds(pid).Count > 0) return true;
                        }
                        if (p.OwnerId == ProvinceState.NeutralOwner) return true;
                        if (p.OwnerId != playerId && session.AreAtWar(playerId, p.OwnerId)) return true;
                        return false;
                    },
                    pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                if (nextStep >= 0)
                {
                    float bfsScore = 24f + snap.VpUrgency * 8f;
                    candidates.Add(new AiCandidateAction(
                        bfsScore,
                        () => session.MoveArmy(new MoveUnitsCommand(fromId, nextStep, sendIds))));
                }
            }
        }
    }

    internal sealed class ZealotAiStrategy : IFactionAiStrategy
    {
        public bool TryExecuteNextAction(GameSession session, AiBoardHelper helper)
        {
            if (session.CurrentPlayer.ActionPoints <= 0) return false;

            var snap = AiSituationSnapshot.Capture(session, helper);
            var candidates = new List<AiCandidateAction>();

            // 1. Shared hostile & battle utility (including rival Zealots: Inquisition, Cleanse, AttackMissionaries, Battle!)
            AiUtilityEvaluator.AddHostilePresenceActions(snap, candidates);
            AiUtilityEvaluator.AddBattleActions(snap, candidates, aggressionBias: 1.0f);

            // 2. Religious infrastructure & conversion
            AddChurchCandidates(snap, candidates);
            AddConsecrateCandidates(snap, candidates);
            AddDivineConversionCandidates(snap, candidates);

            // 3. Recruitment (Missionaries vs RegularMilitary dynamically balanced by threat)
            AddRecruitCandidates(snap, candidates);

            // 4. Movement (Missionaries to unchurched provinces; Military to defend / attack / cleanse)
            AddMovementCandidates(snap, helper, candidates);

            return AiUtilityEvaluator.ExecuteBest(candidates, helper);
        }

        private static void AddChurchCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            var config = snap.Config;
            if (snap.Actor.Gold < config.ChurchCost) return;

            int totalChurches = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.Provinces[i].HasChurchOwnedBy(snap.PlayerId)) totalChurches++;
            }

            float churchNeed = totalChurches < 3 ? 24f : (snap.VpUrgency * 20f);
            // If militarily outgunned and at war, slightly dampen church greed in favor of defence
            if (snap.ActiveWarCount > 0 && snap.MilitaryRatio < 0.75f) churchNeed -= 10f;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId == ProvinceState.NeutralOwner) continue;
                if (p.HasChurchOwnedBy(snap.PlayerId)) continue;
                if (p.OwnerId != snap.PlayerId && !p.HasPresenceOwnedBy(snap.PlayerId)) continue;

                float score = 46f + churchNeed
                              + (p.OwnerId == snap.PlayerId ? 8f : 12f)
                              + (p.ChurchOwnerIds.Count > 0 ? 6f : 0f);
                candidates.Add(new AiCandidateAction(score, () => session.BuildChurch(provinceId)));
            }
        }

        private static void AddConsecrateCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId == snap.PlayerId) continue;
                if (!p.HasPresenceOwnedBy(snap.PlayerId) && !p.HasChurchOwnedBy(snap.PlayerId)) continue;
                if (session.GetUnitsForPlayer(provinceId, snap.PlayerId, UnitType.RegularMilitary).Count == 0) continue;

                float prio = p.OwnerId == ProvinceState.NeutralOwner ? 1.1f : snap.GetRivalPriority(p.OwnerId);
                float score = (46f + snap.VpUrgency * 16f) * prio;
                candidates.Add(new AiCandidateAction(score, () => session.Consecrate(provinceId)));
            }
        }

        private static void AddDivineConversionCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                if (session.GetUnitsForPlayer(provinceId, snap.PlayerId, UnitType.Missionary).Count == 0) continue;

                var enemies = session.GetCoexistingEnemyIds(provinceId);
                if (enemies.Count == 0) continue;

                float maxPrio = 1f;
                for (int e = 0; e < enemies.Count; e++)
                {
                    maxPrio = Math.Max(maxPrio, snap.GetRivalPriority(enemies[e]));
                }

                float score = (34f + (snap.MilitaryRatio < 1.0f ? 14f : 0f)) * maxPrio;
                candidates.Add(new AiCandidateAction(score, () => session.DivineConversion(provinceId)));
            }
        }

        private static void AddRecruitCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            var config = snap.Config;
            int missionaryCount = session.CountPlayerUnitsOfType(snap.PlayerId, UnitType.Missionary);

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId != snap.PlayerId) continue;

                if (snap.Actor.Gold >= config.MissionaryCost && missionaryCount < 4)
                {
                    float mScore = 40f + (missionaryCount == 0 ? 22f : (3 - missionaryCount) * 7f);
                    if (session.IsSetupCapital(provinceId)) mScore += 4f;
                    candidates.Add(new AiCandidateAction(mScore, () => session.BuyMissionary(provinceId)));
                }

                if (snap.Actor.Gold >= config.ZealotUnitCost)
                {
                    float milNeed = snap.MilitaryRatio < 0.95f ? 22f : 6f;
                    float warNeed = snap.ActiveWarCount * 10f;
                    float zScore = 18f + milNeed + warNeed + (snap.TreasuryRatio < 0.9f ? -14f : 0f);
                    candidates.Add(new AiCandidateAction(zScore, () => session.BuyUnit(provinceId)));
                }
            }
        }

        private static void AddMovementCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int fromId = i;
                if (session.ValidateMoveOrigin(fromId) != ActionResult.Ok) continue;

                var movableIds = session.GetMovableUnitIds(fromId);
                var missionaries = new List<int>();
                var military = new List<int>();
                var units = session.Provinces[fromId].Units;

                for (int u = 0; u < movableIds.Count; u++)
                {
                    int uid = movableIds[u];
                    for (int k = 0; k < units.Count; k++)
                    {
                        if (units[k].Id != uid) continue;
                        if (units[k].Type == UnitType.Missionary) missionaries.Add(uid);
                        else if (units[k].Type == UnitType.RegularMilitary) military.Add(uid);
                        break;
                    }
                }

                if (missionaries.Count > 0)
                {
                    int step = helper.FindNextStepToward(
                        session,
                        fromId,
                        pid => session.Provinces[pid].OwnerId != ProvinceState.NeutralOwner
                               && !session.Provinces[pid].HasChurchOwnedBy(playerId),
                        _ => true);

                    if (step >= 0)
                    {
                        var sendIds = new List<int> { missionaries[0] };
                        float score = 44f + snap.VpUrgency * 12f;
                        candidates.Add(new AiCandidateAction(
                            score,
                            () => session.MoveArmy(new MoveUnitsCommand(fromId, step, sendIds))));
                    }
                }

                if (military.Count > 0)
                {
                    int step = helper.FindNextStepToward(
                        session,
                        fromId,
                        pid =>
                        {
                            var p = session.Provinces[pid];
                            if (p.OwnerId == playerId)
                            {
                                for (int c = 0; c < p.RebellionCells.Count; c++)
                                {
                                    if (p.RebellionCells[c].IsOpenRebellion) return true;
                                }
                                if (session.GetCoexistingEnemyIds(pid).Count > 0) return true;
                            }
                            if (p.OwnerId == ProvinceState.NeutralOwner) return true;
                            if (p.OwnerId != playerId && session.AreAtWar(playerId, p.OwnerId)) return true;
                            if (session.GetInquisitionTargetIds(pid).Count > 0) return true;
                            return false;
                        },
                        pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                    if (step >= 0)
                    {
                        int sendCount = session.IsSetupCapital(fromId) && military.Count > 1
                            ? military.Count - 1
                            : military.Count;
                        var sendIds = military.GetRange(0, sendCount);
                        float score = 26f + snap.ActiveWarCount * 6f;
                        candidates.Add(new AiCandidateAction(
                            score,
                            () => session.MoveArmy(new MoveUnitsCommand(fromId, step, sendIds))));
                    }
                }
            }
        }
    }

    internal sealed class GuildAiStrategy : IFactionAiStrategy
    {
        public bool TryExecuteNextAction(GameSession session, AiBoardHelper helper)
        {
            if (session.CurrentPlayer.ActionPoints <= 0) return false;

            var snap = AiSituationSnapshot.Capture(session, helper);
            var candidates = new List<AiCandidateAction>();

            // 1. Shared hostile & battle utility (Guild military can also cleanse/inquisition/fight threats)
            AiUtilityEvaluator.AddHostilePresenceActions(snap, candidates);
            AiUtilityEvaluator.AddBattleActions(snap, candidates, aggressionBias: 0.90f);

            // 2. Caravans & commerce
            AddCaravanCandidates(snap, helper, candidates);
            AddTradingPostCandidates(snap, candidates);
            AddTraderRecruitCandidates(snap, candidates);
            AddBuyoutCandidates(snap, candidates);

            // 3. Military & escort levies for defence / disrupting leaders
            AddMilitaryAndEscortCandidates(snap, helper, candidates);

            return AiUtilityEvaluator.ExecuteBest(candidates, helper);
        }

        private static void AddCaravanCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                if (session.GetUnitsForPlayer(provinceId, playerId, UnitType.Trader).Count == 0) continue;

                var route = helper.FindBestCaravanRoute(session, provinceId, playerId, snap.Actor.Gold);
                if (route == null || route.Count < 2) continue;

                float goldBoost = snap.TreasuryRatio < 1.3f ? 18f : 6f;
                float vpRouteBonus = route.Count - 1 >= snap.Config.CaravanMinTraversedForVp ? 16f : 0f;
                float score = 52f + route.Count * 5f + goldBoost + vpRouteBonus + snap.VpUrgency * 16f;
                candidates.Add(new AiCandidateAction(score, () => session.RunCaravan(route)));
            }
        }

        private static void AddTradingPostCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;
            int postCost = session.GetTradingPostBuildCost(playerId);
            if (snap.Actor.Gold < postCost) return;

            int ownedPosts = session.CountOwnedTradingPosts(playerId);
            float expansionNeed = ownedPosts < 3 ? 20f : 8f;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId == ProvinceState.NeutralOwner || p.TradingPostOwnerId >= 0) continue;

                bool hasAdjacent = session.HasAdjacentTradingPost(provinceId, playerId);
                bool valid = p.OwnerId == playerId
                             || (hasAdjacent && session.HasOpenBorders(playerId, p.OwnerId));
                if (!valid) continue;

                bool isOwnerCapital = session.IsSetupCapital(provinceId);
                float score = 46f + expansionNeed
                              + (p.OwnerId == playerId ? 8f : 12f)
                              + (isOwnerCapital ? 6f : 0f)
                              + snap.VpUrgency * 12f;
                candidates.Add(new AiCandidateAction(score, () => session.BuildTradingPost(provinceId)));
            }
        }

        private static void AddTraderRecruitCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;
            if (snap.Actor.Gold < snap.Config.TraderCost) return;

            int traders = session.CountPlayerUnitsOfType(playerId, UnitType.Trader);
            int posts = session.CountOwnedTradingPosts(playerId);
            if (traders >= posts) return;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId != playerId && p.TradingPostOwnerId != playerId) continue;

                float score = 48f + (posts - traders) * 10f + (session.IsSetupCapital(provinceId) ? 4f : 0f);
                candidates.Add(new AiCandidateAction(score, () => session.BuyTrader(provinceId)));
            }
        }

        private static void AddBuyoutCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.TradingPostOwnerId < 0 || p.TradingPostOwnerId == playerId) continue;

                int buyoutCost = session.GetHostileBuyoutCost(provinceId);
                if (snap.Actor.Gold < buyoutCost) continue;

                float prio = snap.GetRivalPriority(p.TradingPostOwnerId);
                float score = (32f + snap.VpUrgency * 12f) * prio;
                candidates.Add(new AiCandidateAction(score, () => session.HostileBuyout(provinceId)));
            }
        }

        private static void AddMilitaryAndEscortCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            // Recruit Guild military when threatened or treasury is healthy
            if (snap.Actor.Gold >= snap.Config.GuildUnitCost)
            {
                float milNeed = snap.MilitaryRatio < 0.8f ? 22f : 4f;
                float warNeed = snap.ActiveWarCount * 10f;

                for (int i = 0; i < session.Provinces.Count; i++)
                {
                    int provinceId = i;
                    var p = session.Provinces[provinceId];
                    if (p.OwnerId != playerId && p.TradingPostOwnerId != playerId) continue;

                    float score = 16f + milNeed + warNeed + (snap.TreasuryRatio > 1.8f ? 10f : -12f);
                    candidates.Add(new AiCandidateAction(score, () => session.BuyUnit(provinceId)));
                }
            }

            // Levy escort when enemy military shares a province with our trader/post
            if (snap.Actor.Gold >= snap.Config.DefaultLevyPrice)
            {
                for (int i = 0; i < session.Provinces.Count; i++)
                {
                    int provinceId = i;
                    var p = session.Provinces[provinceId];
                    bool hasAsset = p.TradingPostOwnerId == playerId
                                    || session.GetUnitsForPlayer(provinceId, playerId, UnitType.Trader).Count > 0;
                    if (!hasAsset) continue;

                    var enemies = session.GetCoexistingEnemyIds(provinceId);
                    for (int e = 0; e < enemies.Count; e++)
                    {
                        int sourceId = enemies[e];
                        if (session.IsEmbargoedBy(sourceId, playerId)) continue;

                        float score = 26f + (snap.MilitaryRatio < 0.9f ? 10f : 0f);
                        candidates.Add(new AiCandidateAction(score, () => session.LevyEscort(provinceId, sourceId)));
                    }
                }
            }

            // Move military to defend posts or attack targets
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int fromId = i;
                if (session.ValidateMoveOrigin(fromId) != ActionResult.Ok) continue;

                var movableIds = session.GetMovableUnitIds(fromId);
                var milIds = new List<int>();
                var units = session.Provinces[fromId].Units;
                for (int u = 0; u < movableIds.Count; u++)
                {
                    for (int k = 0; k < units.Count; k++)
                    {
                        if (units[k].Id == movableIds[u] && units[k].Type == UnitType.RegularMilitary)
                        {
                            milIds.Add(movableIds[u]);
                            break;
                        }
                    }
                }

                if (milIds.Count == 0) continue;

                int step = helper.FindNextStepToward(
                    session,
                    fromId,
                    pid =>
                    {
                        var p = session.Provinces[pid];
                        if (p.OwnerId == playerId)
                        {
                            for (int c = 0; c < p.RebellionCells.Count; c++)
                            {
                                if (p.RebellionCells[c].IsOpenRebellion) return true;
                            }
                            if (session.GetCoexistingEnemyIds(pid).Count > 0) return true;
                        }
                        if (session.GetInquisitionTargetIds(pid).Count > 0) return true;
                        if (p.OwnerId != playerId && session.AreAtWar(playerId, p.OwnerId)) return true;
                        return false;
                    },
                    pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                if (step >= 0)
                {
                    candidates.Add(new AiCandidateAction(
                        24f + snap.ActiveWarCount * 6f,
                        () => session.MoveArmy(new MoveUnitsCommand(fromId, step, milIds))));
                }
            }
        }
    }

    internal sealed class GuerrillaAiStrategy : IFactionAiStrategy
    {
        public bool TryExecuteNextAction(GameSession session, AiBoardHelper helper)
        {
            if (session.CurrentPlayer.ActionPoints <= 0) return false;

            var snap = AiSituationSnapshot.Capture(session, helper);
            var candidates = new List<AiCandidateAction>();

            // 1. Shared hostile & battle utility (Guerrillas can attack anyone, raid traders, inquisition/cleanse Zealots)
            AiUtilityEvaluator.AddHostilePresenceActions(snap, candidates);
            AiUtilityEvaluator.AddBattleActions(snap, candidates, aggressionBias: 0.95f);

            // 2. Incite rebellions
            AddInciteCandidates(snap, candidates);

            // 3. Place rebellion cells
            AddPlaceCellCandidates(snap, candidates);

            // 4. Recruit Guerrilla military & move toward high-value targets
            AddRecruitAndMoveCandidates(snap, helper, candidates);

            // 5. Consider Ascension if in a strong landed position
            if (session.CanAscend() && snap.OurMilitary >= 4 && session.CountActiveRebellionProvinces(snap.PlayerId) >= 2)
            {
                float ascendScore = 28f + snap.VpUrgency * 15f;
                candidates.Add(new AiCandidateAction(ascendScore, () => session.Ascend(FactionType.Militants)));
            }

            return AiUtilityEvaluator.ExecuteBest(candidates, helper);
        }

        private static void AddInciteCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId == ProvinceState.NeutralOwner || p.OwnerId == playerId) continue;

                var cell = p.GetRebellionCell(playerId);
                if (cell == null || cell.IsOpenRebellion) continue;

                int mil = session.GetUnitsForPlayer(provinceId, playerId, UnitType.RegularMilitary).Count;
                float prio = snap.GetRivalPriority(p.OwnerId);
                bool isOwnerCapital = session.IsSetupCapital(provinceId);
                float score = (54f + mil * 8f + (isOwnerCapital ? 16f : 0f) + (p.HasFort ? 6f : 0f)) * prio
                              + snap.VpUrgency * 16f;
                candidates.Add(new AiCandidateAction(score, () => session.InciteRebellion(provinceId)));
            }
        }

        private static void AddPlaceCellCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                if (!session.CanPlaceRebellionCell(provinceId, playerId)) continue;

                int cost = session.GetRebellionCellCost(provinceId);
                if (snap.Actor.Gold < cost) continue;

                var p = session.Provinces[provinceId];
                float prio = p.OwnerId == ProvinceState.NeutralOwner ? 0.9f : snap.GetRivalPriority(p.OwnerId);
                bool isOwnerCapital = p.OwnerId != ProvinceState.NeutralOwner && session.IsSetupCapital(provinceId);
                float score = (44f + (isOwnerCapital ? 14f : 0f) + (p.ChurchOwnerIds.Count > 0 ? 8f : 0f) - cost * 1.5f) * prio;
                candidates.Add(new AiCandidateAction(score, () => session.PlaceRebellionCell(provinceId)));
            }
        }

        private static void AddRecruitAndMoveCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;

            if (snap.Actor.Gold >= snap.Config.UnitCost)
            {
                float milNeed = snap.MilitaryRatio < 1.0f ? 18f : 6f;
                for (int i = 0; i < session.Provinces.Count; i++)
                {
                    int provinceId = i;
                    var p = session.Provinces[provinceId];
                    if (p.GetRebellionCell(playerId) == null) continue;

                    int localMil = session.GetUnitsForPlayer(provinceId, playerId, UnitType.RegularMilitary).Count;
                    float score = 24f + milNeed + (p.OwnerId != ProvinceState.NeutralOwner ? 8f : 0f) - localMil * 4f;
                    candidates.Add(new AiCandidateAction(score, () => session.BuyUnit(provinceId)));
                }
            }

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int fromId = i;
                if (session.ValidateMoveOrigin(fromId) != ActionResult.Ok) continue;

                var movableIds = session.GetMovableUnitIds(fromId);
                var milIds = new List<int>();
                var units = session.Provinces[fromId].Units;
                for (int u = 0; u < movableIds.Count; u++)
                {
                    for (int k = 0; k < units.Count; k++)
                    {
                        if (units[k].Id == movableIds[u] && units[k].Type == UnitType.RegularMilitary)
                        {
                            milIds.Add(movableIds[u]);
                            break;
                        }
                    }
                }

                if (milIds.Count == 0) continue;

                int step = helper.FindNextStepToward(
                    session,
                    fromId,
                    pid =>
                    {
                        var p = session.Provinces[pid];
                        if (session.GetInquisitionTargetIds(pid).Count > 0) return true;
                        if (session.GetCoexistingMissionaryEnemyIds(pid).Count > 0) return true;
                        if (p.OwnerId != ProvinceState.NeutralOwner && p.OwnerId != playerId
                            && helper.EstimateEnemyProvinceDefence(session, pid, playerId) <= milIds.Count)
                        {
                            return true;
                        }

                        return false;
                    },
                    _ => true);

                if (step >= 0)
                {
                    candidates.Add(new AiCandidateAction(
                        26f + snap.VpUrgency * 8f,
                        () => session.MoveArmy(new MoveUnitsCommand(fromId, step, milIds))));
                }
            }
        }
    }
}
