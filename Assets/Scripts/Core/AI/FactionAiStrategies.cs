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
            float aggression = snap.AreWeLeading && snap.OurVpRatio >= 0.25f ? 0.76f : 0.98f;
            AiUtilityEvaluator.AddBattleActions(snap, candidates, aggressionBias: aggression);

            // 2. Military recruitment utility (scaled by military need & treasury)
            AddRecruitCandidates(snap, helper, candidates);

            // 3. Fortification utility (border threat & capital protection vs expansion)
            AddFortCandidates(snap, candidates);

            // 4. Strategic military movement utility (capture, reinforce, hunt leaders)
            AddMoveCandidates(snap, helper, candidates);

            return AiUtilityEvaluator.ExecuteBest(candidates, helper, snap.OurVpRatio);
        }

        private static void AddRecruitCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            var config = snap.Config;
            if (snap.Actor.Gold < config.UnitCost) return;

            float needFactor = snap.MilitaryRatio < 1.0f ? 28f : (snap.MilitaryRatio < 1.25f ? 10f : -10f);
            float warFactor = snap.ActiveWarCount * 10f;
            float economyFactor = snap.TreasuryRatio >= 1.5f ? 12f : (snap.TreasuryRatio < 0.8f ? -18f : 0f);
            float postureFactor = snap.DefensivePosture * 10f;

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

                int rebellionRisk = helper.EstimateRebellionRisk(session, provinceId, snap.PlayerId);
                float antiRebelBonus = rebellionRisk >= 2 && localUnits < 2 ? rebellionRisk * 3.5f + 8f : 0f;
                bool isCapital = session.IsSetupCapital(provinceId);
                float score = 18f + needFactor + warFactor + economyFactor + postureFactor + antiRebelBonus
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

                float score = 14f + safetyNeed + snap.DefensivePosture * 14f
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
                int fromRisk = fromProv.OwnerId == playerId ? helper.EstimateRebellionRisk(session, fromId, playerId) : 0;
                bool leaveGarrison = fromProv.OwnerId == playerId
                                     && (session.IsSetupCapital(fromId) || fromRisk >= 3)
                                     && movableMilitary.Count > 1;
                int garrisonCount = fromRisk >= 4 && movableMilitary.Count > 2 ? 2 : (leaveGarrison ? 1 : 0);
                int sendCount = movableMilitary.Count - garrisonCount;
                if (sendCount <= 0) continue;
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
                        float leadDampen = snap.AreWeLeading && snap.OurVpRatio >= 0.32f ? 20f : 0f;
                        targetScore = 38f + snap.VpUrgency * 14f - enemyDefence * 4f - leadDampen;
                    }
                    else if (helper.IsHostileProvinceTarget(session, playerId, toProv.OwnerId) && sendCount >= enemyDefence)
                    {
                        float prio = snap.GetRivalPriority(toProv.OwnerId);
                        bool isEnemyCapital = session.IsSetupCapital(toId);
                        bool hasOpenReb = helper.HasOpenRebellion(toProv);
                        float leaderOverextendDampen = snap.AreWeLeading && snap.OurVpRatio >= 0.35f ? 18f : 0f;
                        targetScore = (44f + (isEnemyCapital ? 20f : 0f) + (hasOpenReb ? 14f : 0f) + snap.VpUrgency * 12f - leaderOverextendDampen) * prio;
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

                        if (hasOpenRebellion) targetScore = 62f;
                        else if (session.GetInquisitionTargetIds(toId).Count > 0) targetScore = 38f;
                        else if (session.GetCoexistingEnemyIds(toId).Count > 0) targetScore = 36f;
                        else
                        {
                            int toRisk = helper.EstimateRebellionRisk(session, toId, playerId);
                            int toUnits = session.GetUnitsForPlayer(toId, playerId, UnitType.RegularMilitary).Count;
                            if (toRisk >= 3 && toUnits < 2) targetScore = 34f + toRisk * 3f;
                        }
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
                            if (helper.EstimateRebellionRisk(session, pid, playerId) >= 3
                                && session.GetUnitsForPlayer(pid, playerId, UnitType.RegularMilitary).Count < 2)
                            {
                                return true;
                            }
                        }
                        if (helper.HasOpenRebellion(p)) return true;
                        if (p.OwnerId == ProvinceState.NeutralOwner) return true;
                        if (helper.IsHostileProvinceTarget(session, playerId, p.OwnerId)) return true;
                        return false;
                    },
                    pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                if (nextStep >= 0)
                {
                    float leadBfsDampen = snap.AreWeLeading && snap.OurProvinceCount >= 5 && snap.OurVpRatio >= 0.25f ? 18f : 0f;
                    float bfsScore = 24f + snap.VpUrgency * 8f - leadBfsDampen;
                    candidates.Add(new AiCandidateAction(
                        bfsScore,
                        () => session.MoveArmy(new MoveUnitsCommand(fromId, nextStep, sendIds))));
                }

                // Dedicated VP leader containment march
                if (!snap.AreWeLeading && snap.LeaderPlayerId >= 0 && snap.LeaderVpRatio >= 0.32f)
                {
                    int leaderStep = helper.FindNextStepToward(
                        session,
                        fromId,
                        pid =>
                        {
                            var p = session.Provinces[pid];
                            return p.OwnerId == snap.LeaderPlayerId
                                   || p.HasOpenRebellionOwnedBy(snap.LeaderPlayerId)
                                   || p.HasChurchOwnedBy(snap.LeaderPlayerId)
                                   || p.HasTradingPostOwnedBy(snap.LeaderPlayerId);
                        },
                        pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                    if (leaderStep >= 0)
                    {
                        float containmentScore = 44f + snap.LeaderVpRatio * 26f;
                        candidates.Add(new AiCandidateAction(
                            containmentScore,
                            () => session.MoveArmy(new MoveUnitsCommand(fromId, leaderStep, sendIds))));
                    }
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
            AddRecruitCandidates(snap, helper, candidates);

            // 4. Movement (Missionaries to unchurched provinces; Military to defend / attack / cleanse)
            AddMovementCandidates(snap, helper, candidates);

            return AiUtilityEvaluator.ExecuteBest(candidates, helper, snap.OurVpRatio);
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

            float churchNeed = totalChurches < 7 ? 36f : (snap.VpUrgency * 22f);
            if (snap.TreasuryRatio < 0.9f) churchNeed += 12f; // Church tithes help recover from low gold
            // If militarily outgunned and at war, slightly dampen church greed in favor of defence
            if (snap.ActiveWarCount > 0 && snap.MilitaryRatio < 0.75f) churchNeed -= 10f;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId == ProvinceState.NeutralOwner) continue;
                if (p.HasChurchOwnedBy(snap.PlayerId)) continue;
                if (p.OwnerId != snap.PlayerId && !p.HasPresenceOwnedBy(snap.PlayerId)) continue;

                bool rivalZealot = p.OwnerId != snap.PlayerId
                                   && session.GetPlayer(p.OwnerId)?.Faction == FactionType.Zealots;
                bool hasMilitaryHere = session.GetUnitsForPlayer(provinceId, snap.PlayerId, UnitType.RegularMilitary).Count > 0;
                int titheUnits = 0;
                for (int u = 0; u < p.Units.Count; u++)
                {
                    var unit = p.Units[u];
                    if (unit.Type != UnitType.RegularMilitary) continue;
                    var uOwner = session.GetPlayer(unit.OwnerPlayerId);
                    if (uOwner != null && (uOwner.Faction == FactionType.Militants || uOwner.Faction == FactionType.Guilds))
                    {
                        titheUnits++;
                    }
                }

                float score = 64f + churchNeed
                              + titheUnits * 7f
                              + (p.OwnerId == snap.PlayerId ? 16f : 10f)
                              + (hasMilitaryHere ? 8f : 0f)
                              + (rivalZealot ? 8f : 0f)
                              - snap.DefensivePosture * 6f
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
                if (p.OwnerId == ProvinceState.NeutralOwner) continue;
                if (p.HasPresenceOwnedBy(snap.PlayerId)) continue;
                if (session.GetUnitsForPlayer(provinceId, snap.PlayerId, UnitType.Missionary).Count == 0) continue;

                float prio = snap.GetRivalPriority(p.OwnerId);
                float foreignBonus = p.OwnerId != snap.PlayerId ? 16f : 0f;
                float score = (66f + foreignBonus + snap.VpUrgency * 16f) * prio;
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

                float score = (46f + (snap.MilitaryRatio < 1.0f ? 14f : 0f) + snap.VpUrgency * 10f) * maxPrio;
                candidates.Add(new AiCandidateAction(score, () => session.DivineConversion(provinceId)));
            }
        }

        private static void AddRecruitCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            var config = snap.Config;
            int missionaryCount = session.CountPlayerUnitsOfType(snap.PlayerId, UnitType.Missionary);

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId != snap.PlayerId) continue;

                if (snap.Actor.Gold >= config.MissionaryCost && missionaryCount < 5)
                {
                    float mScore = 44f + (missionaryCount == 0 ? 24f : (4 - missionaryCount) * 7f);
                    if (session.IsSetupCapital(provinceId)) mScore += 4f;
                    candidates.Add(new AiCandidateAction(mScore, () => session.BuyMissionary(provinceId)));
                }

                if (snap.Actor.Gold >= config.ZealotUnitCost)
                {
                    int localUnits = session.GetUnitsForPlayer(provinceId, snap.PlayerId, UnitType.RegularMilitary).Count;
                    int risk = helper.EstimateRebellionRisk(session, provinceId, snap.PlayerId);
                    bool nearbyOpenReb = helper.HasOpenRebellion(p);
                    if (!nearbyOpenReb)
                    {
                        for (int n = 0; n < p.Neighbours.Count; n++)
                        {
                            if (helper.HasOpenRebellion(session.Provinces[p.Neighbours[n]]))
                            {
                                nearbyOpenReb = true;
                                break;
                            }
                        }
                    }

                    float zeroMilBoost = snap.OurMilitary == 0 ? 28f : 0f;
                    float crisisAvoidBoost = snap.OurProvinceCount < 4 && snap.OurMilitary < 4 ? 38f : 0f;
                    float rebelResponseBoost = helper.HasOpenRebellion(p) && snap.OurMilitary < 3 ? 16f : 0f;
                    float antiRebelBonus = risk >= 2 && localUnits < 2 ? risk * 2.5f + 4f : 0f;
                    float milNeed = snap.MilitaryRatio < 0.95f ? 22f : 6f;
                    float warNeed = snap.ActiveWarCount * 14f;
                    float treasuryPenalty = snap.TreasuryRatio < 1.0f && snap.OurMilitary >= 2 && snap.OurProvinceCount >= 4 ? -14f : 0f;
                    float zScore = 20f + milNeed + warNeed + zeroMilBoost + crisisAvoidBoost + rebelResponseBoost + snap.DefensivePosture * 8f
                                   + antiRebelBonus + treasuryPenalty - localUnits * 2f;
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
                    int titheStep = helper.FindNextStepToward(
                        session,
                        fromId,
                        pid =>
                        {
                            var p = session.Provinces[pid];
                            if (p.OwnerId == ProvinceState.NeutralOwner || p.HasChurchOwnedBy(playerId)) return false;
                            if (p.OwnerId == playerId || session.HasOpenBorders(playerId, p.OwnerId)) return true;
                            for (int u = 0; u < p.Units.Count; u++)
                            {
                                var unit = p.Units[u];
                                if (unit.Type != UnitType.RegularMilitary) continue;
                                var uOwner = session.GetPlayer(unit.OwnerPlayerId);
                                if (uOwner != null && (uOwner.Faction == FactionType.Militants || uOwner.Faction == FactionType.Guilds))
                                {
                                    return true;
                                }
                            }
                            return false;
                        },
                        _ => true);

                    int step = titheStep >= 0
                        ? titheStep
                        : helper.FindNextStepToward(
                            session,
                            fromId,
                            pid => session.Provinces[pid].OwnerId != ProvinceState.NeutralOwner
                                   && !session.Provinces[pid].HasChurchOwnedBy(playerId),
                            _ => true);

                    if (step >= 0)
                    {
                        var sendIds = new List<int> { missionaries[0] };
                        float score = (titheStep >= 0 ? 58f : 48f) + snap.VpUrgency * 12f;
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
                                if (helper.EstimateRebellionRisk(session, pid, playerId) >= 3
                                    && session.GetUnitsForPlayer(pid, playerId, UnitType.RegularMilitary).Count < 2)
                                {
                                    return true;
                                }
                            }
                            if (helper.HasOpenRebellion(p)) return true;
                            if (p.OwnerId != playerId && (p.HasPresenceOwnedBy(playerId) || p.HasChurchOwnedBy(playerId))) return true;
                            if (p.OwnerId == ProvinceState.NeutralOwner) return true;
                            if (helper.IsHostileProvinceTarget(session, playerId, p.OwnerId)) return true;
                            if (session.GetInquisitionTargetIds(pid).Count > 0) return true;
                            return false;
                        },
                        pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                    if (step >= 0)
                    {
                        int fromRisk = session.Provinces[fromId].OwnerId == playerId
                            ? helper.EstimateRebellionRisk(session, fromId, playerId)
                            : 0;
                        bool keepGarrison = (session.IsSetupCapital(fromId) || fromRisk >= 3) && military.Count > 1;
                        int sendCount = keepGarrison ? military.Count - 1 : military.Count;
                        var sendIds = military.GetRange(0, sendCount);
                        float score = 28f + snap.ActiveWarCount * 6f
                                      + (snap.OurProvinceCount < 4 && session.Provinces[step].OwnerId == ProvinceState.NeutralOwner ? 36f : 0f);
                        candidates.Add(new AiCandidateAction(
                            score,
                            () => session.MoveArmy(new MoveUnitsCommand(fromId, step, sendIds))));
                    }

                    if (!snap.AreWeLeading && snap.LeaderPlayerId >= 0 && snap.LeaderVpRatio >= 0.32f)
                    {
                        int leaderStep = helper.FindNextStepToward(
                            session,
                            fromId,
                            pid =>
                            {
                                var p = session.Provinces[pid];
                                return p.OwnerId == snap.LeaderPlayerId
                                       || p.HasOpenRebellionOwnedBy(snap.LeaderPlayerId)
                                       || p.HasChurchOwnedBy(snap.LeaderPlayerId)
                                       || p.HasTradingPostOwnedBy(snap.LeaderPlayerId);
                            },
                            pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                        if (leaderStep >= 0)
                        {
                            int sendCount = session.IsSetupCapital(fromId) && military.Count > 1
                                ? military.Count - 1
                                : military.Count;
                            var sendIds = military.GetRange(0, sendCount);
                            float containmentScore = 40f + snap.LeaderVpRatio * 24f;
                            candidates.Add(new AiCandidateAction(
                                containmentScore,
                                () => session.MoveArmy(new MoveUnitsCommand(fromId, leaderStep, sendIds))));
                        }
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

            // 1. Shared hostile & battle utility (early: low aggression to focus on gold; mid+: contest territory)
            bool midOrLateGame = snap.OurVpRatio >= 0.30f || snap.LeaderVpRatio >= 0.35f;
            AiUtilityEvaluator.AddHostilePresenceActions(snap, candidates);
            AiUtilityEvaluator.AddBattleActions(snap, candidates, aggressionBias: midOrLateGame ? 0.92f : 0.65f);

            // 2. Caravans & commerce
            AddCaravanCandidates(snap, helper, candidates);
            AddTradingPostCandidates(snap, helper, candidates);
            AddTraderRecruitCandidates(snap, candidates);
            AddBuyoutCandidates(snap, candidates);

            // 3. Military & escort levies for defence / disrupting leaders
            AddMilitaryAndEscortCandidates(snap, helper, candidates);

            return AiUtilityEvaluator.ExecuteBest(candidates, helper, snap.OurVpRatio);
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
                var traders = session.GetUnitsForPlayer(provinceId, playerId, UnitType.Trader);
                if (traders.Count == 0) continue;

                bool hasReadyTrader = false;
                for (int t = 0; t < traders.Count; t++)
                {
                    if (!traders[t].HasActed)
                    {
                        hasReadyTrader = true;
                        break;
                    }
                }
                if (!hasReadyTrader) continue;

                if (session.HasAssignedCaravan(provinceId, playerId)
                    && !session.HasCaravanNeedingReassignment(provinceId, playerId))
                {
                    float advScore = 135f + snap.VpUrgency * 12f;
                    candidates.Add(new AiCandidateAction(advScore, () => session.AdvanceCaravan(provinceId)));
                    continue;
                }

                var route = helper.FindBestCaravanRoute(session, provinceId, playerId, snap.Actor.Gold);
                if (route == null || route.Count < 2) continue;

                bool isEarlyGame = snap.OurVpRatio < 0.30f && snap.LeaderVpRatio < 0.35f;
                float goldBoost = isEarlyGame ? 28f : (snap.TreasuryRatio < 1.5f ? 22f : 10f);
                float vpRouteBonus = route.Count - 1 >= snap.Config.CaravanMinTraversedForVp ? 28f : 0f;
                float score = 92f + route.Count * 6f + goldBoost + vpRouteBonus + snap.VpUrgency * 16f;
                candidates.Add(new AiCandidateAction(score, () => session.RunCaravan(route)));
            }
        }

        private static void AddTradingPostCandidates(
            AiSituationSnapshot snap,
            AiBoardHelper helper,
            List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;
            int postCost = session.GetTradingPostBuildCost(playerId);
            if (snap.Actor.Gold < postCost) return;

            int ownedPosts = session.CountOwnedTradingPosts(playerId);
            float expansionNeed = ownedPosts <= 2 ? 75f : (ownedPosts < 4 ? 65f : (ownedPosts < 6 ? 48f : 16f));
            float excessGoldBonus = snap.Actor.Gold >= 50 ? 22f : 0f;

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
                int assetsInOwnerRealm = helper.CountGuildAssetsInRealm(session, p.OwnerId, playerId);
                float diversifyBonus = p.OwnerId != playerId && assetsInOwnerRealm == 0 ? 12f : 0f;
                float score = 52f + expansionNeed + diversifyBonus + excessGoldBonus
                              + (p.OwnerId == playerId ? 10f : 14f)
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

                float score = 105f + (posts - traders) * 12f + (session.IsSetupCapital(provinceId) ? 4f : 0f);
                candidates.Add(new AiCandidateAction(score, () => session.BuyTrader(provinceId)));
            }
        }

        private static void AddBuyoutCandidates(AiSituationSnapshot snap, List<AiCandidateAction> candidates)
        {
            var session = snap.Session;
            int playerId = snap.PlayerId;
            int ownedPosts = session.CountOwnedTradingPosts(playerId);
            if (ownedPosts < 4 || snap.Actor.Gold < 28) return;
            bool midOrLateGame = snap.OurVpRatio >= 0.30f || snap.LeaderVpRatio >= 0.35f;
            if (!midOrLateGame && snap.Actor.Gold < 55) return;
            if (snap.OurProvinceCount >= 2 && snap.OurMilitary < 4) return;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                int provinceId = i;
                var p = session.Provinces[provinceId];
                if (p.OwnerId == ProvinceState.NeutralOwner || p.OwnerId == playerId) continue;
                if (p.HasFort) continue;
                if (session.HasOpenBorders(playerId, p.OwnerId) || session.IsEmbargoedBy(p.OwnerId, playerId)) continue;
                if (session.HasAdjacentTradingPost(provinceId, playerId)) continue;
                if (session.GetUnitsForPlayer(provinceId, playerId, UnitType.Trader).Count == 0) continue;

                int buyoutCost = session.GetHostileBuyoutCost(provinceId);
                if (snap.Actor.Gold < buyoutCost + 8) continue;

                float prio = snap.GetRivalPriority(p.OwnerId);
                bool rivalGuild = p.TradingPostOwnerId >= 0 && p.TradingPostOwnerId != playerId
                                  && session.GetPlayer(p.TradingPostOwnerId)?.Faction == FactionType.Guilds;
                float excessGoldBonus = snap.Actor.Gold >= 50 + buyoutCost ? 48f : (snap.Actor.Gold >= 25 + buyoutCost ? 18f : 0f);
                float leaderTargetBonus = !snap.AreWeLeading && p.OwnerId == snap.LeaderPlayerId ? 28f : 0f;
                float score = (52f + snap.VpUrgency * 12f + snap.CatchUpAggression * 14f + excessGoldBonus + leaderTargetBonus + (rivalGuild ? 12f : 0f)) * prio;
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

            // Recruit Guild military when threatened, responding to own rebellions, or treasury is healthy
            if (snap.Actor.Gold >= snap.Config.GuildUnitCost && (snap.OurMilitary == 0 || snap.Actor.Gold >= snap.Config.GuildUnitCost + 2))
            {
                float milNeed = snap.MilitaryRatio < 0.75f ? 16f : 2f;
                float warNeed = snap.ActiveWarCount * 10f;
                float zeroMilBoost = snap.OurMilitary == 0 ? 20f : 0f;
                float treasuryAdj = snap.TreasuryRatio > 1.8f ? 10f : (snap.OurMilitary >= 1 ? -14f : 0f);

                for (int i = 0; i < session.Provinces.Count; i++)
                {
                    int provinceId = i;
                    var p = session.Provinces[provinceId];
                    if (p.OwnerId != playerId) continue;

                    float rebelResponseBoost = helper.HasOpenRebellion(p) && snap.OurMilitary < 3 ? 16f : 0f;
                    int localUnits = session.GetUnitsForPlayer(provinceId, playerId, UnitType.RegularMilitary).Count;
                    int risk = helper.EstimateRebellionRisk(session, provinceId, playerId);
                    float antiRebelBonus = risk >= 2 && localUnits < 2 ? risk * 2.5f + 4f : 0f;
                    float score = 14f + milNeed + warNeed + zeroMilBoost + rebelResponseBoost + snap.DefensivePosture * 8f
                                  + antiRebelBonus + treasuryAdj - localUnits * 2f;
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

                        float score = 58f + (snap.MilitaryRatio < 0.9f ? 12f : 0f);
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
                            if (helper.EstimateRebellionRisk(session, pid, playerId) >= 3
                                && session.GetUnitsForPlayer(pid, playerId, UnitType.RegularMilitary).Count < 2)
                            {
                                return true;
                            }
                        }
                        if (helper.HasOpenRebellion(p)) return true;
                        if (session.GetInquisitionTargetIds(pid).Count > 0) return true;
                        if (helper.IsHostileProvinceTarget(session, playerId, p.OwnerId)) return true;
                        if (p.OwnerId == ProvinceState.NeutralOwner && milIds.Count >= 2) return true;
                        return false;
                    },
                    pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                if (step >= 0)
                {
                    bool midOrLateGame = snap.OurVpRatio >= 0.30f || snap.LeaderVpRatio >= 0.35f;
                    float moveScore = helper.HasOpenRebellion(session.Provinces[step])
                        ? 44f
                        : (midOrLateGame && session.Provinces[step].OwnerId != playerId
                            ? 38f + snap.ActiveWarCount * 6f
                            : 26f + snap.ActiveWarCount * 6f);
                    candidates.Add(new AiCandidateAction(
                        moveScore,
                        () => session.MoveArmy(new MoveUnitsCommand(fromId, step, milIds))));
                }

                if (!snap.AreWeLeading && snap.LeaderPlayerId >= 0 && snap.LeaderVpRatio >= 0.35f)
                {
                    int leaderStep = helper.FindNextStepToward(
                        session,
                        fromId,
                        pid =>
                        {
                            var p = session.Provinces[pid];
                            return p.OwnerId == snap.LeaderPlayerId
                                   || p.HasOpenRebellionOwnedBy(snap.LeaderPlayerId)
                                   || p.HasChurchOwnedBy(snap.LeaderPlayerId)
                                   || p.HasTradingPostOwnedBy(snap.LeaderPlayerId);
                        },
                        pid => session.CanMilitaryEnter(playerId, session.Provinces[pid].OwnerId));

                    if (leaderStep >= 0)
                    {
                        candidates.Add(new AiCandidateAction(
                            38f + snap.LeaderVpRatio * 20f,
                            () => session.MoveArmy(new MoveUnitsCommand(fromId, leaderStep, milIds))));
                    }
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
                float ascendScore = 27f + snap.VpUrgency * 14f;
                candidates.Add(new AiCandidateAction(ascendScore, () => session.Ascend(FactionType.Militants)));
            }

            return AiUtilityEvaluator.ExecuteBest(candidates, helper, snap.OurVpRatio);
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
                float leadDampen = snap.AreWeLeading && snap.OurVpRatio >= 0.45f ? 10f : 0f;
                float leaderBonus = !snap.AreWeLeading && p.OwnerId == snap.LeaderPlayerId && snap.LeaderVpRatio >= 0.30f ? 18f : 0f;
                float score = (54f + mil * 8f + (isOwnerCapital ? 16f : 0f) + (p.HasFort ? 6f : 0f) + snap.CatchUpAggression * 14f + leaderBonus - leadDampen) * prio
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
                float leaderTunnelBonus = 0f;
                if (!snap.AreWeLeading && snap.LeaderPlayerId >= 0 && snap.LeaderVpRatio >= 0.30f)
                {
                    if (p.OwnerId == snap.LeaderPlayerId)
                    {
                        leaderTunnelBonus = 22f;
                    }
                    else
                    {
                        for (int n = 0; n < p.Neighbours.Count; n++)
                        {
                            if (session.Provinces[p.Neighbours[n]].OwnerId == snap.LeaderPlayerId)
                            {
                                leaderTunnelBonus = 12f;
                                break;
                            }
                        }
                    }
                }

                float score = (44f + (isOwnerCapital ? 14f : 0f) + (p.ChurchOwnerIds.Count > 0 ? 8f : 0f) + snap.CatchUpAggression * 10f + leaderTunnelBonus - cost * 1.5f) * prio;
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
