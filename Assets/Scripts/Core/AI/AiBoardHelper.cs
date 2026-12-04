using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;

namespace Core.AI
{
    internal sealed class AiBoardHelper
    {
        public readonly Random Rng;

        public AiBoardHelper(Random rng = null)
        {
            Rng = rng ?? new Random();
        }

        public int PickNearBest(IReadOnlyList<(int Id, int Score)> candidates, int tolerance = 4)
        {
            if (candidates.Count == 0) return -1;

            int bestScore = int.MinValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Score > bestScore) bestScore = candidates[i].Score;
            }

            var top = new List<int>();
            int threshold = bestScore - tolerance;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (candidates[i].Score >= threshold) top.Add(candidates[i].Id);
            }

            return top[Rng.Next(top.Count)];
        }
        public int CountPlayerMilitary(GameSession session, int playerId)
        {
            int count = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                count += session.GetUnitsForPlayer(i, playerId, UnitType.RegularMilitary).Count;
            }

            return count;
        }

        public int CountPlayerProvinces(GameSession session, int playerId)
        {
            int count = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.Provinces[i].OwnerId == playerId) count++;
            }

            return count;
        }

        public int CountActiveWars(GameSession session, int playerId)
        {
            int wars = 0;
            for (int i = 0; i < session.Players.Count; i++)
            {
                int otherId = session.Players[i].PlayerId;
                if (otherId != playerId && session.AreAtWar(playerId, otherId)) wars++;
            }

            return wars;
        }

        public bool AreRealmsAdjacent(GameSession session, int playerA, int playerB)
        {
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                var p = session.Provinces[i];
                if (p.OwnerId != playerA) continue;
                for (int n = 0; n < p.Neighbours.Count; n++)
                {
                    if (session.Provinces[p.Neighbours[n]].OwnerId == playerB) return true;
                }
            }

            return false;
        }

        public int CountGuildAssetsInRealm(GameSession session, int realmOwnerId, int guildId)
        {
            int assets = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                var p = session.Provinces[i];
                if (p.OwnerId != realmOwnerId) continue;
                if (p.HasTradingPostOwnedBy(guildId)) assets++;
                assets += session.GetUnitsForPlayer(i, guildId, UnitType.Trader).Count;
            }

            return assets;
        }

        public int EstimateEnemyProvinceDefence(GameSession session, int provinceId, int attackerId)
        {
            var province = session.Provinces[provinceId];
            int ownerId = province.OwnerId;
            if (ownerId == ProvinceState.NeutralOwner || ownerId == attackerId) return 0;

            int strength = session.GetProvinceStrength(provinceId, ownerId);
            var owner = session.GetPlayer(ownerId);
            if (owner != null && owner.Faction == FactionType.Militants && province.HasFort)
            {
                strength += 1;
            }

            return strength;
        }

        public bool IsHostileProvinceTarget(GameSession session, int actorId, int provinceOwnerId)
        {
            if (provinceOwnerId == actorId || provinceOwnerId == ProvinceState.NeutralOwner) return false;
            if (session.AreAtWar(actorId, provinceOwnerId)) return true;
            return session.GetPlayer(provinceOwnerId)?.Faction == FactionType.Guerrillas;
        }

        public bool HasOpenRebellion(ProvinceState province)
        {
            for (int c = 0; c < province.RebellionCells.Count; c++)
            {
                if (province.RebellionCells[c].IsOpenRebellion) return true;
            }

            return false;
        }

        public bool HasAnyGuerrillaOpponent(GameSession session, int playerId)
        {
            for (int i = 0; i < session.Players.Count; i++)
            {
                var p = session.Players[i];
                if (p.PlayerId != playerId && p.Faction == FactionType.Guerrillas) return true;
            }

            return false;
        }

        public int EstimateRebellionRisk(GameSession session, int provinceId, int ownerId)
        {
            var p = session.Provinces[provinceId];
            if (p.OwnerId != ownerId || !HasAnyGuerrillaOpponent(session, ownerId)) return 0;

            int risk = 0;
            for (int c = 0; c < p.RebellionCells.Count; c++)
            {
                if (p.RebellionCells[c].IsOpenRebellion)
                {
                    risk += 4;
                    break;
                }
            }

            for (int n = 0; n < p.Neighbours.Count; n++)
            {
                var neighbour = session.Provinces[p.Neighbours[n]];
                bool hasOpen = false;
                for (int c = 0; c < neighbour.RebellionCells.Count; c++)
                {
                    if (neighbour.RebellionCells[c].IsOpenRebellion)
                    {
                        hasOpen = true;
                        break;
                    }
                }

                if (hasOpen)
                {
                    risk += 3;
                    break;
                }
            }

            for (int u = 0; u < p.Units.Count; u++)
            {
                var unit = p.Units[u];
                if (unit.OwnerPlayerId == ownerId) continue;
                var unitOwner = session.GetPlayer(unit.OwnerPlayerId);
                if (unitOwner != null && unitOwner.Faction == FactionType.Guerrillas)
                {
                    risk += 3;
                    break;
                }
            }

            if (session.IsSetupCapital(provinceId)) risk += 2;
            if (!p.HasChurch) risk += 1;
            if (p.HasTradingPost || p.HasChurchOwnedBy(ownerId)) risk += 1;
            return risk;
        }

        public int FindNextStepToward(
            GameSession session,
            int originId,
            Func<int, bool> isGoal,
            Func<int, bool> canEnter)
        {
            int n = session.Provinces.Count;
            if (originId < 0 || originId >= n) return -1;

            var visited = new bool[n];
            var firstStep = new int[n];
            var queue = new Queue<int>();

            visited[originId] = true;
            firstStep[originId] = -1;

            var startNeighbours = session.Provinces[originId].Neighbours;
            for (int i = 0; i < startNeighbours.Count; i++)
            {
                int next = startNeighbours[i];
                if (next < 0 || next >= n || visited[next] || !canEnter(next)) continue;
                if (isGoal(next)) return next;

                visited[next] = true;
                firstStep[next] = next;
                queue.Enqueue(next);
            }

            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                var neighbours = session.Provinces[current].Neighbours;
                for (int i = 0; i < neighbours.Count; i++)
                {
                    int next = neighbours[i];
                    if (next < 0 || next >= n || visited[next] || !canEnter(next)) continue;
                    if (isGoal(next)) return firstStep[current];

                    visited[next] = true;
                    firstStep[next] = firstStep[current];
                    queue.Enqueue(next);
                }
            }

            return -1;
        }

        public List<int> FindBestCaravanRoute(
            GameSession session,
            int originId,
            int guildId,
            int maxGold,
            int minPreferredEdges = 3)
        {
            var bestPath = new List<int>();
            int bestScore = int.MinValue;
            var currentPath = new List<int> { originId };
            var visited = new HashSet<int> { originId };

            void Search(int currentId, int legToll)
            {
                int edges = currentPath.Count - 1;
                if (edges >= 1 && session.Provinces[currentId].HasTradingPost)
                {
                    int firstLegToll = CalculateFirstLegToll(session, currentPath, guildId);
                    if (firstLegToll <= maxGold)
                    {
                        int score = edges * 14 + (edges >= minPreferredEdges ? 28 : 0);
                        if (session.Provinces[currentId].HasTradingPostOwnedBy(guildId)) score += 8;
                        else score += 2;
                        score -= legToll * 2;
                        score += Rng.Next(-3, 4);

                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestPath = new List<int>(currentPath);
                        }
                    }
                }

                if (edges >= 5) return;

                var neighbours = session.Provinces[currentId].Neighbours;
                for (int i = 0; i < neighbours.Count; i++)
                {
                    int nextId = neighbours[i];
                    if (visited.Contains(nextId)) continue;

                    var nextProv = session.Provinces[nextId];
                    if (nextProv.OwnerId != ProvinceState.NeutralOwner && nextProv.OwnerId != guildId)
                    {
                        if (session.AreAtWar(guildId, nextProv.OwnerId)
                            || session.HasEmbargoBetween(guildId, nextProv.OwnerId))
                        {
                            continue;
                        }
                    }

                    int stepToll = (nextProv.OwnerId != ProvinceState.NeutralOwner && nextProv.OwnerId != guildId)
                        ? session.Config.CaravanTransitToll
                        : 0;
                    if (legToll + stepToll > maxGold) continue;

                    visited.Add(nextId);
                    currentPath.Add(nextId);
                    Search(nextId, legToll + stepToll);
                    currentPath.RemoveAt(currentPath.Count - 1);
                    visited.Remove(nextId);
                }
            }

            Search(originId, 0);
            return bestPath;
        }

        private static int CalculateFirstLegToll(GameSession session, IReadOnlyList<int> path, int guildId)
        {
            int toll = 0;
            int maxStep = Math.Min(path.Count - 1, 2);
            for (int i = 1; i <= maxStep; i++)
            {
                int ownerId = session.Provinces[path[i]].OwnerId;
                if (ownerId != ProvinceState.NeutralOwner && ownerId != guildId)
                {
                    toll += session.Config.CaravanTransitToll;
                }
            }

            return toll;
        }

        public int ScoreSetupProvince(GameSession session, int provinceId, PlayerProfile player)
        {
            var p = session.Provinces[provinceId];
            int score = p.Neighbours.Count * 10 + Rng.Next(-4, 5);

            if (player.Faction == FactionType.Guerrillas)
            {
                score -= EstimateEnemyProvinceDefence(session, provinceId, player.PlayerId) * 6;
                if (p.HasChurch) score -= 5;
            }
            else if (player.Faction == FactionType.Guilds)
            {
                if (p.OwnerId != ProvinceState.NeutralOwner && p.OwnerId != player.PlayerId) score += 8;
            }

            return score;
        }
    }
}
