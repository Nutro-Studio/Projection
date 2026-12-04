using System;
using System.Collections.Generic;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;

namespace Core.AI
{
    internal sealed class AiDiplomacyPlanner
    {
        private readonly AiBoardHelper _helper;

        public AiDiplomacyPlanner(AiBoardHelper helper)
        {
            _helper = helper;
        }

        public bool TryHandleIncomingOffers(GameSession session)
        {
            var actor = session.CurrentPlayer;
            if (actor.Faction == FactionType.Guerrillas) return false;

            var offers = session.GetIncomingOpenBordersOfferProposerIds(actor.PlayerId);
            if (offers.Count == 0) return false;

            int proposerId = offers[0];
            var proposer = session.GetPlayer(proposerId);
            if (proposer == null)
            {
                return session.RejectOpenBorders(proposerId) == ActionResult.Ok;
            }

            bool accept = ShouldAcceptOpenBorders(session, actor, proposer);
            var result = accept ? session.AcceptOpenBorders(proposerId) : session.RejectOpenBorders(proposerId);
            return result == ActionResult.Ok;
        }

        public bool TryProactiveDiplomacy(GameSession session)
        {
            var actor = session.CurrentPlayer;
            if (actor.ActionPoints <= 0 || actor.Faction == FactionType.Guerrillas) return false;

            int actorId = actor.PlayerId;
            int minTurns = session.Config.DiplomacyDurationTurns;
            int threshold = Math.Max(1, session.Config.VictoryPointsThreshold);
            float actorVpShare = (float)actor.VictoryPoints / threshold;

            var (leader, leaderVpRatio) = FindClearRivalLeader(session, actor);
            bool hasThreateningLeader = leader != null && leaderVpRatio >= 0.35f;

            // 1. Repeal Open Borders with a runaway VP leader so we can attack / block them
            if (hasThreateningLeader && leader.Faction != FactionType.Guerrillas
                && session.HasOpenBorders(actorId, leader.PlayerId))
            {
                if (session.RepealOpenBorders(leader.PlayerId) == ActionResult.Ok) return true;
            }

            // 2. Truce with non-leaders if overextended, collapsing, OR Guilds needs trade corridors, OR a VP leader is threatening
            if (_helper.CountActiveWars(session, actorId) >= 2
                || _helper.CountPlayerProvinces(session, actorId) <= 3
                || actor.Faction == FactionType.Guilds
                || (hasThreateningLeader && leaderVpRatio >= 0.38f))
            {
                for (int i = 0; i < session.Players.Count; i++)
                {
                    var other = session.Players[i];
                    if (other.PlayerId == actorId || !session.AreAtWar(actorId, other.PlayerId)) continue;
                    if (hasThreateningLeader && other.PlayerId == leader.PlayerId) continue;

                    var war = session.GetWarRelation(actorId, other.PlayerId);
                    if (session.TurnNumber - war.StartedTurn >= minTurns)
                    {
                        if (session.MakeTruce(other.PlayerId) == ActionResult.Ok) return true;
                    }
                }
            }

            // 3. Team up against the VP leader (after diplomacy cooldown): embargo / declare war on them
            if (session.TurnNumber > minTurns && hasThreateningLeader && leaderVpRatio >= 0.38f
                && leader.Faction != FactionType.Guerrillas)
            {
                if (leader.Faction == FactionType.Guilds
                    && !session.IsEmbargoedBy(actorId, leader.PlayerId)
                    && !session.HasOpenBorders(actorId, leader.PlayerId)
                    && session.DeclareEmbargo(leader.PlayerId) == ActionResult.Ok)
                {
                    return true;
                }

                if (actor.Faction != FactionType.Guilds
                    && !session.AreAtWar(actorId, leader.PlayerId)
                    && !session.HasOpenBorders(actorId, leader.PlayerId)
                    && _helper.CountActiveWars(session, actorId) <= 1
                    && _helper.CountPlayerMilitary(session, actorId) >= 2)
                {
                    if (session.DeclareWar(leader.PlayerId) == ActionResult.Ok) return true;
                }
            }

            // 4. Mid/late-game coalition Open Borders against VP leader (all landed factions)
            if (hasThreateningLeader && leaderVpRatio >= 0.35f && session.TurnNumber >= Math.Min(3, minTurns))
            {
                for (int i = 0; i < session.Players.Count; i++)
                {
                    var other = session.Players[i];
                    if (other.PlayerId == actorId || other.Faction == FactionType.Guerrillas) continue;
                    if (other.PlayerId == leader.PlayerId) continue;
                    if (session.HasOpenBorders(actorId, other.PlayerId)
                        || session.AreAtWar(actorId, other.PlayerId)
                        || session.HasEmbargoBetween(actorId, other.PlayerId)
                        || session.HasPendingOpenBordersOffer(actorId, other.PlayerId))
                    {
                        continue;
                    }

                    if (session.SignOpenBorders(other.PlayerId) == ActionResult.Ok) return true;
                }
            }

            // 4b. Guilds proactively offer Open Borders to non-leading, non-rival-Guild landed neighbours from Turn 1
            if (actor.Faction == FactionType.Guilds)
            {
                for (int i = 0; i < session.Players.Count; i++)
                {
                    var other = session.Players[i];
                    if (other.PlayerId == actorId || other.Faction == FactionType.Guerrillas) continue;
                    if (other.Faction == FactionType.Guilds && !hasThreateningLeader) continue;
                    if (hasThreateningLeader && other.PlayerId == leader.PlayerId) continue;
                    if (session.HasOpenBorders(actorId, other.PlayerId)
                        || session.AreAtWar(actorId, other.PlayerId)
                        || session.HasEmbargoBetween(actorId, other.PlayerId)
                        || session.HasPendingOpenBordersOffer(actorId, other.PlayerId))
                    {
                        continue;
                    }

                    if (_helper.CountGuildAssetsInRealm(session, other.PlayerId, actorId) > 0
                        || session.CountOwnedTradingPosts(actorId) < 4)
                    {
                        if (session.SignOpenBorders(other.PlayerId) == ActionResult.Ok) return true;
                    }
                }

                return false;
            }

            // 5. Landed factions embargo or declare war after initial cooldown
            if (session.TurnNumber <= minTurns) return false;

            for (int i = 0; i < session.Players.Count; i++)
            {
                var other = session.Players[i];
                if (other.PlayerId == actorId || other.Faction != FactionType.Guilds) continue;
                if (session.IsEmbargoedBy(actorId, other.PlayerId) || session.HasOpenBorders(actorId, other.PlayerId))
                {
                    continue;
                }

                int assetsInRealm = _helper.CountGuildAssetsInRealm(session, actorId, other.PlayerId);
                float vpShare = (float)other.VictoryPoints / threshold;
                if (vpShare >= 0.45f && assetsInRealm >= 1)
                {
                    if (session.DeclareEmbargo(other.PlayerId) == ActionResult.Ok) return true;
                }
            }

            // Do not start opportunistic wars against non-leaders if a clear VP leader already exists
            if (hasThreateningLeader && leaderVpRatio >= 0.50f) return false;

            int ourMilTotal = _helper.CountPlayerMilitary(session, actorId);
            bool needCatchUp = leader != null && (float)(leader.VictoryPoints - actor.VictoryPoints) / threshold >= 0.12f;
            int minMilForWar = needCatchUp ? 2 : 3;

            bool anyRivalOverHalf = false;
            for (int i = 0; i < session.Players.Count; i++)
            {
                var p = session.Players[i];
                if (p.PlayerId != actorId && (float)p.VictoryPoints / threshold >= 0.50f)
                {
                    anyRivalOverHalf = true;
                    break;
                }
            }

            if (_helper.CountActiveWars(session, actorId) == 0 && ourMilTotal >= minMilForWar)
            {
                var candidates = new List<(int Id, int Score)>();

                for (int i = 0; i < session.Players.Count; i++)
                {
                    var other = session.Players[i];
                    if (other.PlayerId == actorId || other.Faction == FactionType.Guerrillas) continue;
                    if (session.AreAtWar(actorId, other.PlayerId) || session.HasOpenBorders(actorId, other.PlayerId))
                    {
                        continue;
                    }

                    if (!_helper.AreRealmsAdjacent(session, actorId, other.PlayerId)
                        && other.Faction != FactionType.Guilds)
                    {
                        continue;
                    }

                    int theirMil = _helper.CountPlayerMilitary(session, other.PlayerId);
                    float otherVpShare = (float)other.VictoryPoints / threshold;
                    float vpDiff = Math.Max(0f, otherVpShare - actorVpShare);
                    if (actor.Faction == FactionType.Zealots
                        && other.Faction != FactionType.Zealots
                        && ourMilTotal <= theirMil
                        && otherVpShare < 0.45f)
                    {
                        continue;
                    }

                    int leaderBonus = otherVpShare >= 0.35f ? 18 : 0;
                    int sameFactionBonus = other.Faction == actor.Faction ? 18 : 0;
                    int halfVpBonus = 0;
                    if (actorVpShare >= 0.50f && anyRivalOverHalf)
                    {
                        halfVpBonus = otherVpShare >= 0.50f ? 32 : -24;
                    }

                    int score = (ourMilTotal - theirMil) * 10
                                + (int)(otherVpShare * 35f + vpDiff * 45f)
                                + leaderBonus
                                + sameFactionBonus
                                + halfVpBonus;
                    candidates.Add((other.PlayerId, score));
                }

                int bestTargetId = _helper.PickNearBest(candidates, tolerance: 12);
                if (bestTargetId >= 0 && session.DeclareWar(bestTargetId) == ActionResult.Ok)
                {
                    return true;
                }
            }

            return false;
        }

        private bool ShouldAcceptOpenBorders(GameSession session, PlayerProfile actor, PlayerProfile proposer)
        {
            int threshold = Math.Max(1, session.Config.VictoryPointsThreshold);
            float proposerVpShare = (float)proposer.VictoryPoints / threshold;

            var (leader, leaderVpRatio) = FindClearRivalLeader(session, actor);
            if (leader != null && leaderVpRatio >= 0.38f)
            {
                if (proposer.PlayerId == leader.PlayerId) return false;
                return _helper.Rng.NextDouble() < 0.90;
            }

            // Same-faction competition (except Guerrillas): reluctant to sign Open Borders
            if (proposer.Faction == actor.Faction && actor.Faction != FactionType.Guerrillas)
            {
                return _helper.Rng.NextDouble() < 0.20;
            }

            if (actor.Faction == FactionType.Guilds) return proposerVpShare < 0.72f;
            if (proposer.Faction == FactionType.Guilds)
            {
                return proposerVpShare < 0.55f && _helper.Rng.NextDouble() < 0.90;
            }

            if (_helper.CountActiveWars(session, actor.PlayerId) > 0) return _helper.Rng.NextDouble() < 0.85;
            int ourMil = _helper.CountPlayerMilitary(session, actor.PlayerId);
            int theirMil = _helper.CountPlayerMilitary(session, proposer.PlayerId);
            bool baseDecision = theirMil >= ourMil ? _helper.Rng.NextDouble() < 0.80 : _helper.Rng.NextDouble() < 0.25;
            // Occasional diplomatic misjudgment (6% chance)
            return _helper.Rng.NextDouble() < 0.06 ? !baseDecision : baseDecision;
        }

        private static (PlayerProfile Leader, float VpRatio) FindClearRivalLeader(GameSession session, PlayerProfile actor)
        {
            int threshold = Math.Max(1, session.Config.VictoryPointsThreshold);
            PlayerProfile best = null;
            int bestVp = actor.VictoryPoints + 2;

            for (int i = 0; i < session.Players.Count; i++)
            {
                var other = session.Players[i];
                if (other.PlayerId == actor.PlayerId) continue;
                if (other.VictoryPoints > bestVp)
                {
                    bestVp = other.VictoryPoints;
                    best = other;
                }
            }

            float ratio = best != null ? (float)best.VictoryPoints / threshold : 0f;
            return (best, ratio);
        }
    }
}
