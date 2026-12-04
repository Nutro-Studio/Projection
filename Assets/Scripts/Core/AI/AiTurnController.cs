using System.Collections.Generic;
using Core.Combat;
using Core.Simulation;

namespace Core.AI
{
    public sealed class AiTurnController
    {
        private readonly AiBoardHelper _helper;
        private readonly AiDiplomacyPlanner _diplomacy;
        private readonly IReadOnlyDictionary<FactionType, IFactionAiStrategy> _strategies;

        public AiTurnController(int? seed = null)
        {
            _helper = new AiBoardHelper(seed.HasValue ? new System.Random(seed.Value) : new System.Random());
            _diplomacy = new AiDiplomacyPlanner(_helper);
            _strategies = new Dictionary<FactionType, IFactionAiStrategy>
            {
                { FactionType.Militants, new MilitantAiStrategy() },
                { FactionType.Zealots, new ZealotAiStrategy() },
                { FactionType.Guilds, new GuildAiStrategy() },
                { FactionType.Guerrillas, new GuerrillaAiStrategy() }
            };
        }

        public bool ExecuteNextStep(GameSession session)
        {
            if (session == null || session.IsGameOver) return false;

            if (!session.IsSetupComplete)
            {
                return ExecuteSetupStep(session);
            }

            if (TryExecuteRecoveryStep(session))
            {
                return true;
            }

            if (_diplomacy.TryHandleIncomingOffers(session))
            {
                return true;
            }

            if (session.CurrentPlayer.ActionPoints > 0)
            {
                if (_diplomacy.TryProactiveDiplomacy(session))
                {
                    return true;
                }

                if (_strategies.TryGetValue(session.CurrentPlayer.Faction, out var strategy)
                    && strategy.TryExecuteNextAction(session, _helper))
                {
                    return true;
                }
            }

            return session.EndTurn() == ActionResult.Ok;
        }

        public void PlayFullTurn(GameSession session, int maxActions = 32)
        {
            if (session == null || session.IsGameOver) return;

            int startingPlayerId = session.CurrentPlayer.PlayerId;
            for (int step = 0; step < maxActions && !session.IsGameOver; step++)
            {
                if (!ExecuteNextStep(session)) break;
                if (session.IsSetupComplete && session.CurrentPlayer.PlayerId != startingPlayerId) break;
            }
        }

        private bool ExecuteSetupStep(GameSession session)
        {
            var player = session.CurrentPlayer;
            int bestProv = -1;
            int bestScore = int.MinValue;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (!session.IsValidSetupTarget(i)) continue;
                int score = _helper.ScoreSetupProvince(session, i, player);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestProv = i;
                }
            }

            return bestProv >= 0 && session.SelectSetupProvince(bestProv) == ActionResult.Ok;
        }

        private bool TryExecuteRecoveryStep(GameSession session)
        {
            switch (session.PendingGuildRecoveryMode)
            {
                case GuildRecoveryMode.PlaceTradingPost:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceRecoveryTradingPost,
                        id => session.Provinces[id].Neighbours.Count * 5
                              + (session.HasOpenBorders(session.CurrentPlayer.PlayerId, session.Provinces[id].OwnerId) ? 10 : 0),
                        session.PlaceTransitionTradingPost);

                case GuildRecoveryMode.PlaceTrader:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceRecoveryTrader,
                        id => session.Provinces[id].Neighbours.Count,
                        session.PlaceFreeTrader);

                case GuildRecoveryMode.DescendToGuerrillaCells:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceGuildDescentCell,
                        id => session.Provinces[id].Neighbours.Count * 4
                              - _helper.EstimateEnemyProvinceDefence(session, id, session.CurrentPlayer.PlayerId) * 5,
                        session.PlaceGuildDescentCell);

                case GuildRecoveryMode.PlaceFreeChurch:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceFreeChurch,
                        id => (session.Provinces[id].OwnerId == session.CurrentPlayer.PlayerId ? 10 : 20)
                              + session.Provinces[id].Neighbours.Count,
                        session.PlaceFreeChurch);

                case GuildRecoveryMode.PlaceFreeFort:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceFreeFort,
                        id => session.Provinces[id].Neighbours.Count * 3
                              + session.GetUnitsForPlayer(id, session.CurrentPlayer.PlayerId, UnitType.RegularMilitary).Count * 5,
                        session.PlaceFreeFort);

                case GuildRecoveryMode.PlaceFreeRebellionCell:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceFreeRebellionCell,
                        id => session.Provinces[id].Neighbours.Count * 4
                              - _helper.EstimateEnemyProvinceDefence(session, id, session.CurrentPlayer.PlayerId) * 5,
                        session.PlaceFreeRebellionCell);

                case GuildRecoveryMode.PlaceFreeGuerrillaUnit:
                    return PickBestRecoveryProvince(
                        session,
                        session.CanPlaceFreeGuerrillaUnit,
                        id => session.Provinces[id].Neighbours.Count * 4,
                        session.PlaceFreeGuerrillaUnit);

                default:
                    return false;
            }
        }

        private static bool PickBestRecoveryProvince(
            GameSession session,
            System.Func<int, bool> isValid,
            System.Func<int, int> scoreFn,
            System.Func<int, ActionResult> execute)
        {
            int bestId = -1;
            int bestScore = int.MinValue;

            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (!isValid(i)) continue;
                int score = scoreFn(i);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestId = i;
                }
            }

            return bestId >= 0 && execute(bestId) == ActionResult.Ok;
        }
    }
}
