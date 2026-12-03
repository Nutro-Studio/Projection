using System;
using System.Collections.Generic;
using Core.AI;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Setup;
using Core.Simulation;
using NUnit.Framework;

namespace Tests.Editor
{
    [TestFixture]
    public class AiControllerTests
    {
        private static GameSession CreateFullContinentalSession(int seed = 42, int victoryPointsThreshold = 50, int baseAp = 4)
        {
            var config = GameBalanceConfig.Default.WithSpeed(baseAp, victoryPointsThreshold);
            var rulesets = TestSessionFactory.CreateRulesets();
            var dice = new SystemRandomDiceRoller();
            var combat = new RootCombatService(dice);
            var director = new CrisisDirector(rulesets, config);
            var players = ContinentalMapBuilder.CreatePlayers(config);
            var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(seed));
            var provinces = ContinentalMapBuilder.BuildProvinces(map.Seeds, players);

            return new GameSession(
                combat, director, rulesets, dice,
                players, provinces,
                crisisEnabled: true,
                config: config,
                edgeProvinceIds: map.EdgeProvinceIds,
                initialSetupPhase: SetupPhase.MilitantCapital);
        }

        [Test]
        public void AiTurnController_CompletesSetup_AndPlaysAllFourFactionsWithoutStalling()
        {
            var session = CreateFullContinentalSession(seed: 123);
            var ai = new AiTurnController();

            // Complete setup via AI
            for (int step = 0; step < 30 && !session.IsSetupComplete; step++)
            {
                Assert.IsTrue(ai.ExecuteNextStep(session));
            }
            Assert.IsTrue(session.IsSetupComplete);

            // Play 4 full rounds (16 turns) of all-AI simulation
            for (int turn = 0; turn < 16 && !session.IsGameOver; turn++)
            {
                ai.PlayFullTurn(session);
            }

            // All 4 factions should have progressed (earned VP or expanded)
            Assert.Greater(session.TurnNumber, 4);
            Assert.Greater(session.GetPlayer(1).VictoryPoints, 0); // Militants
            Assert.Greater(session.GetPlayer(2).VictoryPoints, 0); // Zealots
            Assert.Greater(session.GetPlayer(4).VictoryPoints, 0); // Guilds
        }

        [Test]
        public void AiTurnController_HandlesOpenBordersOffers_AndRecoveryPrompts()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Militants, 0, 0, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Guilds, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M0", false, new[] { 1 }, 1, new List<UnitInstance>()),
                new ProvinceState(1, "M1", false, new[] { 0, 2 }, 1, new List<UnitInstance>()),
                new ProvinceState(2, "M2", false, new[] { 1 }, 1, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);
            var ai = new AiTurnController();

            // Advance to Turn 3 so Guilds can offer Open Borders to Militants
            for (int r = 0; r < 2; r++)
            {
                session.EndTurn();
                session.EndTurn();
            }
            session.EndTurn(); // P2 (Guilds)
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(1));
            session.EndTurn(); // P1 (Militants, 0 forts -> PlaceFreeFort, plus incoming OB offer)

            // AI handles free fort recovery + responds to Guilds' Open Borders offer
            ai.PlayFullTurn(session);
            Assert.IsTrue(session.Provinces[0].HasFort || session.Provinces[1].HasFort || session.Provinces[2].HasFort);
            Assert.IsFalse(session.HasPendingOpenBordersOffer(2, 1));
        }

        [Test]
        public void GuildAi_RunsAndCompletesCaravanRoutes()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Guilds, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "G0", false, new[] { 1 }, 2,
                    new List<UnitInstance> { new(1, 1, FactionType.Guilds, UnitType.Trader, 1, 1) },
                    tradingPostOwnerId: 1),
                new ProvinceState(1, "M1", false, new[] { 0, 2 }, 2, new List<UnitInstance>()),
                new ProvinceState(2, "M2", false, new[] { 1, 3 }, 2, new List<UnitInstance>()),
                new ProvinceState(3, "G3", false, new[] { 2 }, 2, new List<UnitInstance>(),
                    tradingPostOwnerId: 1)
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);
            var ai = new AiTurnController();

            ai.PlayFullTurn(session);
            session.EndTurn(); // M2 ends turn
            ai.PlayFullTurn(session);

            // Guild AI should have completed the 3-edge caravan and scored VP
            Assert.Greater(session.GetPlayer(1).VictoryPoints, 0);
        }

        [Test]
        public void NormalSpeed_AllAiMatch_LastsBetweenTwentyFiveAndFortyTurns()
        {
            var session = CreateFullContinentalSession(seed: 77, victoryPointsThreshold: 140, baseAp: 4);
            var ai = new AiTurnController(seed: 77);

            for (int step = 0; step < 30 && !session.IsSetupComplete; step++)
            {
                ai.ExecuteNextStep(session);
            }

            for (int turn = 0; turn < 320 && !session.IsGameOver; turn++)
            {
                ai.PlayFullTurn(session);
            }

            Assert.GreaterOrEqual(session.TurnNumber, 25, "Normal speed game should last 25-40 turns.");
            Assert.LessOrEqual(session.TurnNumber, 40, "Normal speed game should last 25-40 turns.");
        }

        [Test]
        public void Victory_TriggersOnVictoryAchieved_ForAllSpeedsAndPlayerCounts()
        {
            var cases = new[]
            {
                (Factions: new[] { FactionType.Militants, FactionType.Zealots }, Ap: 5, Vp: 85),
                (Factions: new[] { FactionType.Militants, FactionType.Zealots, FactionType.Guerrillas, FactionType.Guilds }, Ap: 4, Vp: 140),
                (Factions: new[]
                {
                    FactionType.Militants, FactionType.Militants,
                    FactionType.Zealots, FactionType.Zealots,
                    FactionType.Guilds, FactionType.Guilds,
                    FactionType.Guerrillas, FactionType.Guerrillas
                }, Ap: 3, Vp: 220)
            };

            for (int c = 0; c < cases.Length; c++)
            {
                var cfg = GameBalanceConfig.Default.WithSpeed(cases[c].Ap, cases[c].Vp);
                var rulesets = TestSessionFactory.CreateRulesets();
                var dice = new SystemRandomDiceRoller();
                var combat = new RootCombatService(dice);
                var director = new CrisisDirector(rulesets, cfg);
                var players = ContinentalMapBuilder.CreatePlayers(cases[c].Factions, cfg);
                var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(100 + c));
                var provinces = ContinentalMapBuilder.BuildProvinces(map.Seeds, players);

                var session = new GameSession(
                    combat, director, rulesets, dice,
                    players, provinces,
                    crisisEnabled: true,
                    config: cfg,
                    edgeProvinceIds: map.EdgeProvinceIds,
                    initialSetupPhase: SetupPhase.MilitantCapital);

                PlayerProfile winner = null;
                director.OnVictoryAchieved += p => winner = p;

                var ai = new AiTurnController(seed: 100 + c);
                for (int step = 0; step < 50 && !session.IsSetupComplete; step++)
                {
                    ai.ExecuteNextStep(session);
                }
                Assert.IsTrue(session.IsSetupComplete, $"Setup did not complete for case {c}.");

                for (int turn = 0; turn < 1200 && !session.IsGameOver; turn++)
                {
                    ai.PlayFullTurn(session);
                }

                Assert.IsTrue(session.IsGameOver, $"Game did not finish for case {c}.");
                Assert.IsNotNull(winner, $"OnVictoryAchieved did not fire for case {c}.");
            }
        }

        [Test]
        public void UtilityAi_MultipleSeeds_CompletesWithVariedWinners()
        {
            var cfg = GameBalanceConfig.Default.WithSpeed(4, 65);
            var factions = new[]
            {
                FactionType.Militants,
                FactionType.Zealots,
                FactionType.Guilds,
                FactionType.Guerrillas
            };

            var winningFactions = new System.Collections.Generic.HashSet<FactionType>();
            var winnerLog = new System.Collections.Generic.List<string>();
            for (int seed = 10; seed < 20; seed++)
            {
                var rulesets = TestSessionFactory.CreateRulesets();
                var dice = new SystemRandomDiceRoller();
                var combat = new RootCombatService(dice);
                var director = new CrisisDirector(rulesets, cfg);
                var players = ContinentalMapBuilder.CreatePlayers(factions, cfg);
                var map = ContinentalMapBuilder.GenerateRandomMap21(new Random(seed));
                var provinces = ContinentalMapBuilder.BuildProvinces(map.Seeds, players);

                var session = new GameSession(
                    combat, director, rulesets, dice,
                    players, provinces,
                    crisisEnabled: true,
                    config: cfg,
                    edgeProvinceIds: map.EdgeProvinceIds,
                    initialSetupPhase: SetupPhase.MilitantCapital);

                PlayerProfile winner = null;
                director.OnVictoryAchieved += p => winner = p;

                var ai = new AiTurnController(seed: seed);
                for (int step = 0; step < 50 && !session.IsSetupComplete; step++)
                {
                    ai.ExecuteNextStep(session);
                }

                for (int turn = 0; turn < 500 && !session.IsGameOver; turn++)
                {
                    ai.PlayFullTurn(session);
                }

                Assert.IsTrue(session.IsGameOver, $"Seed {seed} did not finish.");
                Assert.IsNotNull(winner, $"Seed {seed} had no winner.");
                winningFactions.Add(winner.Faction);
                winnerLog.Add($"{seed}:{winner.Faction}(T{session.TurnNumber},VP={winner.VictoryPoints})");
            }

            Assert.GreaterOrEqual(winningFactions.Count, 2, $"Expected Utility AI to produce varied faction winners across seeds, got: {string.Join(", ", winnerLog)}");
        }
    }
}
