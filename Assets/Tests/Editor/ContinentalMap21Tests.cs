using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Setup;
using Core.Simulation;
using NUnit.Framework;

namespace Tests.Editor
{
    [TestFixture]
    public class ContinentalMap21Tests
    {
        [Test]
        public void GenerateRandomMap21_Has21ConnectedNodes_3To4Connections_AndNonOverlappingEdges()
        {
            for (int seed = 1; seed <= 30; seed++)
            {
                var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(seed));
                Assert.AreEqual(21, map.Seeds.Length);
                Assert.AreEqual(21, map.Positions.Count);
                Assert.GreaterOrEqual(map.EdgeProvinceIds.Count, 8);

                for (int i = 0; i < map.Positions.Count; i++)
                {
                    for (int j = i + 1; j < map.Positions.Count; j++)
                    {
                        float dx = map.Positions[i].X - map.Positions[j].X;
                        float dy = map.Positions[i].Y - map.Positions[j].Y;
                        Assert.GreaterOrEqual(MathF.Sqrt(dx * dx + dy * dy), RandomMapGenerator.MinNodeDistance - 0.01f,
                            $"Seed {seed}: provinces {i} and {j} are too close.");
                    }
                }

                var visited = new HashSet<int> { 0 };
                var queue = new Queue<int>();
                queue.Enqueue(0);

                for (int i = 0; i < map.Seeds.Length; i++)
                {
                    Assert.AreEqual(i, map.Seeds[i].Id);
                    Assert.IsEmpty(map.Seeds[i].Name);
                    Assert.AreEqual(ProvinceState.NeutralOwner, map.Seeds[i].OwnerId);
                    Assert.That(map.Seeds[i].Neighbours.Count, Is.InRange(3, 4),
                        $"Seed {seed}, province {i} must have 3-4 connections.");

                    for (int n = 0; n < map.Seeds[i].Neighbours.Count; n++)
                    {
                        int neighbourId = map.Seeds[i].Neighbours[n];
                        Assert.That(neighbourId, Is.InRange(0, 20));
                        Assert.AreNotEqual(i, neighbourId);

                        bool hasBackEdge = false;
                        var backList = map.Seeds[neighbourId].Neighbours;
                        for (int b = 0; b < backList.Count; b++)
                        {
                            if (backList[b] == i) hasBackEdge = true;
                        }

                        Assert.IsTrue(hasBackEdge, $"Adjacency {i} -> {neighbourId} is missing reverse edge.");
                    }
                }

                while (queue.Count > 0)
                {
                    int current = queue.Dequeue();
                    foreach (int next in map.Seeds[current].Neighbours)
                    {
                        if (visited.Add(next)) queue.Enqueue(next);
                    }
                }

                Assert.AreEqual(21, visited.Count, "All 21 provinces must form a single connected continent.");

                // Verify no two non-adjacent edges intersect
                var edges = new List<(int U, int V)>();
                for (int i = 0; i < map.Seeds.Length; i++)
                {
                    foreach (int nb in map.Seeds[i].Neighbours)
                    {
                        if (i < nb) edges.Add((i, nb));
                    }
                }

                for (int e = 0; e < edges.Count; e++)
                {
                    var edge = edges[e];
                    var pa = map.Positions[edge.U];
                    var pb = map.Positions[edge.V];
                    float edgeLen = MathF.Sqrt((pa.X - pb.X) * (pa.X - pb.X) + (pa.Y - pb.Y) * (pa.Y - pb.Y));
                    Assert.LessOrEqual(edgeLen, RandomMapGenerator.MaxEdgeLength + 0.01f,
                        $"Edge ({edge.U},{edge.V}) is too long ({edgeLen:F2}) on seed {seed}.");

                    for (int w = 0; w < map.Positions.Count; w++)
                    {
                        if (w == edge.U || w == edge.V) continue;
                        float clearance = PointToSegmentDistance(map.Positions[w], pa, pb);
                        Assert.GreaterOrEqual(clearance, RandomMapGenerator.MinEdgeNodeClearance - 0.01f,
                            $"Edge ({edge.U},{edge.V}) passes too close ({clearance:F2}) to province {w} on seed {seed}.");
                    }
                }

                for (int a = 0; a < edges.Count; a++)
                {
                    for (int b = a + 1; b < edges.Count; b++)
                    {
                        var e1 = edges[a];
                        var e2 = edges[b];
                        if (e1.U == e2.U || e1.U == e2.V || e1.V == e2.U || e1.V == e2.V) continue;

                        Assert.IsFalse(
                            SegmentsIntersect(
                                map.Positions[e1.U], map.Positions[e1.V],
                                map.Positions[e2.U], map.Positions[e2.V]),
                            $"Edges ({e1.U},{e1.V}) and ({e2.U},{e2.V}) overlap on seed {seed}.");
                    }
                }
            }
        }

        [Test]
        public void GenerateRandomMap21_ProducesDifferentLayoutsAcrossSeeds()
        {
            var mapA = ContinentalMapBuilder.GenerateRandomMap21(new Random(101));
            var mapB = ContinentalMapBuilder.GenerateRandomMap21(new Random(202));

            bool anyDifference = false;
            for (int i = 0; i < 21; i++)
            {
                if (Math.Abs(mapA.Positions[i].X - mapB.Positions[i].X) > 0.01f
                    || Math.Abs(mapA.Positions[i].Y - mapB.Positions[i].Y) > 0.01f)
                {
                    anyDifference = true;
                    break;
                }
            }

            Assert.IsTrue(anyDifference, "Random map generation should vary between runs.");
        }

        [Test]
        public void InteractiveSetup_AllFourFactionsPlaceStartingPositions_ThenGameStartsAsUsual()
        {
            var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(42));
            var players = ContinentalMapBuilder.CreatePlayers();
            var provinces = ContinentalMapBuilder.BuildProvinces(map.Seeds, players);
            var roller = new SystemRandomDiceRoller();
            var rulesets = TestSessionFactory.CreateRulesets();
            var session = new GameSession(
                new RootCombatService(roller),
                new CrisisDirector(rulesets),
                rulesets,
                roller,
                players,
                provinces,
                crisisEnabled: true,
                edgeProvinceIds: map.EdgeProvinceIds,
                initialSetupPhase: SetupPhase.MilitantCapital);

            Assert.IsFalse(session.IsSetupComplete);
            Assert.AreEqual(SetupPhase.MilitantCapital, session.SetupPhase);
            Assert.AreEqual(ActionResult.SetupInProgress, session.EndTurn());

            // 1. Militant selects an edge province as capital -> 8 provinces total, Fort + 3 Regulars
            int nonEdgeId = FindFirstNonEdgeProvince(map.EdgeProvinceIds);
            Assert.AreEqual(ActionResult.InvalidSetupTarget, session.SelectSetupProvince(nonEdgeId));

            int milCapId = map.EdgeProvinceIds[0];
            Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(milCapId));
            Assert.AreEqual(SetupPhase.ZealotCapital, session.SetupPhase);
            Assert.AreEqual(ContinentalMapBuilder.ZealotsPlayerId, session.CurrentPlayer.PlayerId);
            Assert.AreEqual(8, CountOwnedProvinces(session, ContinentalMapBuilder.MilitantsPlayerId));
            Assert.IsTrue(session.Provinces[milCapId].HasFort);
            Assert.AreEqual(3,
                session.GetUnitsForPlayer(milCapId, ContinentalMapBuilder.MilitantsPlayerId, UnitType.RegularMilitary)
                    .Count);

            // 2. Zealot selects a remaining neutral edge province as capital -> 8 provinces total, Church + Missionary + Presence
            Assert.AreEqual(ActionResult.InvalidSetupTarget, session.SelectSetupProvince(milCapId));
            int zealCapId = FindValidSetupTarget(session);
            Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(zealCapId));
            Assert.AreEqual(SetupPhase.GuerrillaCell, session.SetupPhase);
            Assert.AreEqual(ContinentalMapBuilder.GuerrillasPlayerId, session.CurrentPlayer.PlayerId);
            Assert.AreEqual(8, CountOwnedProvinces(session, ContinentalMapBuilder.ZealotsPlayerId));
            Assert.AreEqual(5, CountOwnedProvinces(session, ProvinceState.NeutralOwner));
            Assert.IsTrue(session.Provinces[zealCapId].HasChurch);
            Assert.IsNotNull(session.Provinces[zealCapId].PresenceToken);
            Assert.AreEqual(1,
                session.GetUnitsForPlayer(zealCapId, ContinentalMapBuilder.ZealotsPlayerId, UnitType.Missionary)
                    .Count);

            // 3. Guerrilla selects any non-neutral, non-capital province -> Cell + 1 Regular, Trading Posts auto-placed
            Assert.AreEqual(ActionResult.InvalidSetupTarget, session.SelectSetupProvince(milCapId));
            Assert.AreEqual(ActionResult.InvalidSetupTarget, session.SelectSetupProvince(zealCapId));
            int rebelId = FindValidSetupTarget(session);
            Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(rebelId));
            Assert.AreEqual(SetupPhase.GuildTrader, session.SetupPhase);
            Assert.AreEqual(ContinentalMapBuilder.GuildsPlayerId, session.CurrentPlayer.PlayerId);
            Assert.IsNotNull(session.Provinces[rebelId].RebellionCell);
            Assert.IsFalse(session.Provinces[rebelId].RebellionCell.IsOpenRebellion);
            Assert.AreEqual(1,
                session.GetUnitsForPlayer(rebelId, ContinentalMapBuilder.GuerrillasPlayerId, UnitType.RegularMilitary)
                    .Count);
            Assert.AreEqual(ContinentalMapBuilder.GuildsPlayerId, session.Provinces[milCapId].TradingPostOwnerId);
            Assert.AreEqual(ContinentalMapBuilder.GuildsPlayerId, session.Provinces[zealCapId].TradingPostOwnerId);
            Assert.AreEqual(2, session.CountOwnedTradingPosts(ContinentalMapBuilder.GuildsPlayerId));

            // 4. Guilds chooses which Trading Post to place their Trader into -> Game starts!
            Assert.AreEqual(ActionResult.InvalidSetupTarget, session.SelectSetupProvince(rebelId));
            Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(zealCapId));
            Assert.IsTrue(session.IsSetupComplete);
            Assert.AreEqual(SetupPhase.Completed, session.SetupPhase);
            Assert.AreEqual(1, session.TurnNumber);
            Assert.AreEqual(ContinentalMapBuilder.MilitantsPlayerId, session.CurrentPlayer.PlayerId);
            Assert.AreEqual(PlayerProfile.BaseActionPoints, session.CurrentPlayer.ActionPoints);
            Assert.AreEqual(1,
                session.GetUnitsForPlayer(zealCapId, ContinentalMapBuilder.GuildsPlayerId, UnitType.Trader).Count);

            // Normal gameplay works once setup finishes
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(milCapId));
        }

        private static int FindFirstNonEdgeProvince(IReadOnlyList<int> edgeIds)
        {
            var edgeSet = new HashSet<int>(edgeIds);
            for (int i = 0; i < 21; i++)
            {
                if (!edgeSet.Contains(i)) return i;
            }

            return -1;
        }

        private static int FindValidSetupTarget(GameSession session)
        {
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.IsValidSetupTarget(i)) return i;
            }

            return -1;
        }

        private static int CountOwnedProvinces(GameSession session, int ownerId)
        {
            int count = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.Provinces[i].OwnerId == ownerId) count++;
            }

            return count;
        }

        private static bool SegmentsIntersect(MapPoint a, MapPoint b, MapPoint c, MapPoint d)
        {
            float d1 = Cross(c, d, a);
            float d2 = Cross(c, d, b);
            float d3 = Cross(a, b, c);
            float d4 = Cross(a, b, d);

            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0))
                && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        private static float Cross(MapPoint o, MapPoint a, MapPoint b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        private static float PointToSegmentDistance(MapPoint p, MapPoint a, MapPoint b)
        {
            float abX = b.X - a.X;
            float abY = b.Y - a.Y;
            float abLenSq = abX * abX + abY * abY;
            float t = abLenSq > 1e-6f
                ? Math.Clamp(((p.X - a.X) * abX + (p.Y - a.Y) * abY) / abLenSq, 0f, 1f)
                : 0f;
            float dx = p.X - (a.X + t * abX);
            float dy = p.Y - (a.Y + t * abY);
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        [Test]
        public void PlanarFaceExtractor_IdentifiesInteriorPolygonsAndOuterBoundary()
        {
            // Square without diagonal -> 1 interior 4-gon + 1 outer boundary of 4 vertices
            var squareSeeds = new[]
            {
                new ProvinceSeed(0, "", false, new[] { 1, 3 }, -1, 0),
                new ProvinceSeed(1, "", false, new[] { 0, 2 }, -1, 0),
                new ProvinceSeed(2, "", false, new[] { 1, 3 }, -1, 0),
                new ProvinceSeed(3, "", false, new[] { 2, 0 }, -1, 0)
            };
            var squarePoints = new[]
            {
                new MapPoint(0f, 0f),
                new MapPoint(10f, 0f),
                new MapPoint(10f, 10f),
                new MapPoint(0f, 10f)
            };

            var squareFaces = PlanarFaceExtractor.Extract(squareSeeds, squarePoints);
            Assert.AreEqual(1, squareFaces.InteriorImpassableFaces.Count);
            Assert.AreEqual(4, squareFaces.InteriorImpassableFaces[0].Count);
            Assert.Greater(PlanarFaceExtractor.ComputeSignedArea(squareFaces.InteriorImpassableFaces[0], squarePoints), 0);
            Assert.AreEqual(4, squareFaces.OuterBoundary.Count);
            Assert.Greater(PlanarFaceExtractor.ComputeSignedArea(squareFaces.OuterBoundary, squarePoints), 0);

            // Generated 21-province maps -> all interior impassable faces have 4+ vertices and CCW winding
            for (int seed = 1; seed <= 15; seed++)
            {
                var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(seed));
                var faces = PlanarFaceExtractor.Extract(map.Seeds, map.Positions);
                Assert.GreaterOrEqual(faces.OuterBoundary.Count, 4);
                Assert.Greater(PlanarFaceExtractor.ComputeSignedArea(faces.OuterBoundary, map.Positions), 0);

                for (int f = 0; f < faces.InteriorImpassableFaces.Count; f++)
                {
                    var face = faces.InteriorImpassableFaces[f];
                    Assert.GreaterOrEqual(face.Count, 4);
                    Assert.Greater(PlanarFaceExtractor.ComputeSignedArea(face, map.Positions), 0);
                }
            }
        }

        [Test]
        public void InteractiveSetup_SevenPlayerCustomPreset_CompletesAllPlacementsAndAppliesSpeed()
        {
            var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(77));
            var config = GameBalanceConfig.Default.WithSpeed(baseActionPoints: 5, victoryPointsThreshold: 35);
            var factions = new[]
            {
                FactionType.Guerrillas,
                FactionType.Zealots,
                FactionType.Militants,
                FactionType.Guilds,
                FactionType.Militants,
                FactionType.Zealots,
                FactionType.Guerrillas
            };
            var players = ContinentalMapBuilder.CreatePlayers(factions, config);
            var provinces = ContinentalMapBuilder.BuildProvinces(map.Seeds, players);
            var roller = new SystemRandomDiceRoller();
            var rulesets = TestSessionFactory.CreateRulesets();
            var session = new GameSession(
                new RootCombatService(roller),
                new CrisisDirector(rulesets, config),
                rulesets,
                roller,
                players,
                provinces,
                crisisEnabled: true,
                config: config,
                edgeProvinceIds: map.EdgeProvinceIds,
                initialSetupPhase: SetupPhase.MilitantCapital);

            // Setup order: landed players in list order (P2 Zealot, P3 Militant, P5 Militant, P6 Zealot),
            // then unlanded in list order (P1 Guerrilla, P4 Guilds x2 posts + 1 trader, P7 Guerrilla).
            int[] expectedPlayerOrder = { 2, 3, 5, 6, 1, 4, 4, 4, 7 };
            for (int step = 0; step < expectedPlayerOrder.Length; step++)
            {
                Assert.IsFalse(session.IsSetupComplete);
                Assert.AreEqual(expectedPlayerOrder[step], session.CurrentPlayer.PlayerId);
                int target = FindValidSetupTarget(session);
                Assert.GreaterOrEqual(target, 0, $"No valid setup target on step {step} ({session.SetupPhase}).");
                Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(target));
            }

            Assert.IsTrue(session.IsSetupComplete);
            Assert.AreEqual(1, session.TurnNumber);
            Assert.AreEqual(5, session.CurrentPlayer.ActionPoints);
            Assert.AreEqual(35, session.Config.VictoryPointsThreshold);
        }
    }
}
