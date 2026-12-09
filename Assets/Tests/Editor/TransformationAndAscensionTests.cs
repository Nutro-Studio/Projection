using System.Collections.Generic;
using Core.Actions;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Simulation;
using NUnit.Framework;

namespace Tests.Editor
{
    [TestFixture]
    public class TransformationAndAscensionTests
    {
        [Test]
        public void Capitulate_CollapsesLandedFactionIntoGuerrillas_ZeroesGold_AndPenalizesVp()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Militants, 14, 20, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Zealots, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P0", true, new[] { 1 }, 1,
                    new List<UnitInstance> { new(1, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(1, "P1", false, new[] { 0 }, 2,
                    new List<UnitInstance> { new(2, 2, FactionType.Zealots, UnitType.RegularMilitary, 1, 1) })
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: true);

            Assert.AreEqual(ActionResult.Ok, session.Capitulate());

            var p1 = session.GetPlayer(1);
            Assert.AreEqual(FactionType.Guerrillas, p1.Faction);
            Assert.AreEqual(0, p1.Gold);
            Assert.AreEqual(16, p1.VictoryPoints);
            Assert.IsNotNull(session.Provinces[0].RebellionCell);
            Assert.AreEqual(1, session.Provinces[0].RebellionCell.OwnerId);
        }

        [Test]
        public void VoluntaryShift_MilitantToZealot_RemovesHalfUnitsAndThirtyPercentForts()
        {
            var players = new[] { new PlayerProfile(1, FactionType.Militants, 10, 25, new List<UnitInstance>()) };
            var provinces = new[]
            {
                new ProvinceState(0, "F0", true, new[] { 1 }, 1,
                    new List<UnitInstance>
                    {
                        new(1, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(2, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                    }),
                new ProvinceState(1, "F1", true, new[] { 0, 2 }, 1,
                    new List<UnitInstance>
                    {
                        new(3, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(4, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                    }),
                new ProvinceState(2, "F2", true, new[] { 1 }, 1, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            Assert.AreEqual(ActionResult.Ok, session.VoluntaryShift(FactionType.Zealots));

            var p1 = session.GetPlayer(1);
            Assert.AreEqual(FactionType.Zealots, p1.Faction);
            Assert.AreEqual(20, p1.VictoryPoints);
            Assert.AreEqual(2, session.CountPlayerUnitsOfType(1, UnitType.RegularMilitary));
            int remainingForts = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.Provinces[i].HasFort) remainingForts++;
            }

            Assert.AreEqual(2, remainingForts);
        }

        [Test]
        public void VoluntaryShift_ZealotToGuild_RemovesAllMissionariesAndHalfChurches()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Zealots, 10, 30, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "C0", false, new[] { 1 }, 1,
                    new List<UnitInstance> { new(1, 1, FactionType.Zealots, UnitType.Missionary, 1, 1) },
                    churchOwnerId: 1),
                new ProvinceState(1, "C1", false, new[] { 0, 2 }, 1,
                    new List<UnitInstance> { new(2, 1, FactionType.Zealots, UnitType.Missionary, 1, 1) },
                    churchOwnerId: 1),
                new ProvinceState(2, "Foreign", false, new[] { 1, 3 }, 2,
                    new List<UnitInstance>()),
                new ProvinceState(3, "Remote", false, new[] { 2 }, 2,
                    new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            Assert.AreEqual(ActionResult.Ok, session.VoluntaryShift(FactionType.Guilds));

            Assert.AreEqual(FactionType.Guilds, session.GetPlayer(1).Faction);
            Assert.AreEqual(24, session.GetPlayer(1).VictoryPoints);
            Assert.AreEqual(0, session.CountPlayerUnitsOfType(1, UnitType.Missionary));
            Assert.AreEqual(1, session.CountOwnedTradingPosts(1));
            Assert.AreEqual(1, session.CountPlayerUnitsOfType(1, UnitType.Trader));
            Assert.IsTrue(session.IsAwaitingGuildCapitalSelection);
            Assert.AreEqual(1, session.PendingGuildTransitionPostsRemaining);

            Assert.AreEqual(ActionResult.Ok, session.PlaceTransitionTradingPost(3));
            Assert.IsFalse(session.IsAwaitingGuildCapitalSelection);
            Assert.AreEqual(0, session.PendingGuildTransitionPostsRemaining);
            Assert.AreEqual(2, session.CountOwnedTradingPosts(1));
            Assert.AreEqual(1, session.CountPlayerUnitsOfType(1, UnitType.Trader));
            int churches = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.Provinces[i].HasChurch) churches++;
            }

            Assert.AreEqual(1, churches);
        }

        [Test]
        public void GuerrillaAscension_AtFiveRebelProvinces_GrantsTenPercentVpAndConvertsToFormalState()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Guerrillas, 10, 30, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };

            var provinces = new ProvinceState[5];
            for (int i = 0; i < 5; i++)
            {
                provinces[i] = new ProvinceState(
                    i,
                    $"Rebel_{i}",
                    false,
                    i == 0 ? new[] { 1 } : new[] { i - 1 },
                    ProvinceState.NeutralOwner,
                    new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(1, isOpenRebellion: true)
                );
            }

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: true);

            Assert.IsTrue(session.CanAscend());
            Assert.AreEqual(ActionResult.Ok, session.Ascend(FactionType.Militants));

            var p1 = session.GetPlayer(1);
            Assert.AreEqual(FactionType.Militants, p1.Faction);
            Assert.AreEqual(33, p1.VictoryPoints);
            for (int i = 0; i < 5; i++)
            {
                Assert.IsNull(session.Provinces[i].RebellionCell);
                Assert.AreEqual(1, session.Provinces[i].OwnerId);
                Assert.AreEqual(1, session.GetUnitsForPlayer(i, 1, UnitType.RegularMilitary).Count);
            }
        }

        [Test]
        public void ForcedCapitulation_CommencesImmediately_AndTransfersRemainingProvincesToForcingPlayer()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Zealots, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 14, 20, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "Z0", false, new[] { 1, 2, 3 }, 1,
                    new List<UnitInstance>
                    {
                        new(1, 1, FactionType.Zealots, UnitType.RegularMilitary, 1, 1),
                        new(2, 1, FactionType.Zealots, UnitType.RegularMilitary, 1, 1),
                        new(3, 1, FactionType.Zealots, UnitType.RegularMilitary, 1, 1)
                    }),
                new ProvinceState(1, "Z1", false, new[] { 0 }, 1, new List<UnitInstance>()),
                new ProvinceState(2, "Z2", false, new[] { 0, 3 }, 1, new List<UnitInstance>()),
                new ProvinceState(3, "M0", false, new[] { 0, 2 }, 2,
                    new List<UnitInstance>
                    {
                        new(4, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(5, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                    }),
                new ProvinceState(4, "M1", false, new[] { 3 }, 2, new List<UnitInstance>()),
                new ProvinceState(5, "M2", false, new[] { 4 }, 2, new List<UnitInstance>())
            };
            var dice = new ScriptedDiceRoller { AttackerRoll = (3, 3, 3), DefenderRoll = (0, 0, 0) };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: true, dice: dice);

            // Advance 5 rounds to Turn 6 so war can be declared.
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn();
                session.EndTurn();
            }

            // P1 (Zealots) declares war, moves into M0 (province 3) and captures it from P2 (Militants), reducing P2 to 2 provinces (< 3).
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(2));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(0, 3, new[] { 1 })));
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(3, 2));

            // Immediately on P1's turn, P2 has capitulated into Guerrillas and remaining provinces (4, 5) belong to P1.
            var p2 = session.GetPlayer(2);
            Assert.AreEqual(FactionType.Guerrillas, p2.Faction);
            Assert.AreEqual(0, p2.Gold);
            Assert.AreEqual(20, p2.VictoryPoints);
            Assert.AreEqual(1, session.Provinces[4].OwnerId);
            Assert.AreEqual(1, session.Provinces[5].OwnerId);
            Assert.AreEqual(2, session.Provinces[4].RebellionCell.OwnerId);
            Assert.AreEqual(2, session.Provinces[5].RebellionCell.OwnerId);
        }

        [Test]
        public void GuerrillaAscension_RequiresAtLeastThreeOpenRebellions_InAdditionToFiveCells()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Guerrillas, 10, 30, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };

            var provinces = new ProvinceState[5];
            for (int i = 0; i < 5; i++)
            {
                provinces[i] = new ProvinceState(
                    i,
                    $"Rebel_{i}",
                    false,
                    i == 0 ? new[] { 1 } : new[] { i - 1 },
                    2,
                    new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(1, isOpenRebellion: i < 2));
            }

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: true);
            Assert.IsFalse(session.CanAscend());
            Assert.AreEqual(ActionResult.InvalidRulesetShift, session.Ascend(FactionType.Militants));

            // Incite a 3rd rebellion -> now 5 cells and 3 open rebellions -> can ascend.
            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(2));
            Assert.IsTrue(session.CanAscend());
            Assert.AreEqual(ActionResult.Ok, session.Ascend(FactionType.Militants));
        }

        [Test]
        public void Zealots_Capitulation_KeepsChurchesAndPresence_AndHalvesTitheUntilAscension()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Zealots, 10, 20, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            // P2 has 4 military units in province 1 (which has P1's church & presence)
            var provinces = new[]
            {
                new ProvinceState(0, "Z0", false, new[] { 1 }, 1, new List<UnitInstance>(),
                    churchOwnerId: 1, presenceToken: new ReligiousPresenceToken(1)),
                new ProvinceState(1, "M0", false, new[] { 0, 2 }, 2,
                    new List<UnitInstance>
                    {
                        new(1, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(2, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(3, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(4, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                    },
                    churchOwnerId: 1, presenceToken: new ReligiousPresenceToken(1)),
                new ProvinceState(2, "M1", false, new[] { 1, 3 }, 2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(1, true)),
                new ProvinceState(3, "M2", false, new[] { 2, 4 }, 2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(1, true)),
                new ProvinceState(4, "M3", false, new[] { 3, 5 }, 2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(1, true)),
                new ProvinceState(5, "M4", false, new[] { 4 }, 2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(1, false))
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // P1 (Zealots) capitulates into Guerrillas -> church & presence in P2's province 1 remain
            Assert.AreEqual(ActionResult.Ok, session.Capitulate());
            Assert.AreEqual(FactionType.Guerrillas, session.GetPlayer(1).Faction);
            Assert.IsTrue(session.Provinces[1].HasChurchOwnedBy(1));
            Assert.IsTrue(session.Provinces[1].HasPresenceOwnedBy(1));

            // End P1's turn -> P2's turn -> End P2's turn: P2 pays HALVED tithe (2 units -> 1G instead of 2G)
            session.EndTurn(); // P1 -> P2
            int p1GoldBefore = session.GetPlayer(1).Gold;
            session.EndTurn(); // P2 ends turn -> tithes collected
            Assert.AreEqual(p1GoldBefore + 1, session.GetPlayer(1).Gold);

            // P1 ascends back to Zealots -> tithe returns to FULL (2 units -> 2G)
            Assert.AreEqual(ActionResult.Ok, session.Ascend(FactionType.Zealots));
            session.EndTurn(); // P1 -> P2
            int p1GoldBeforeFull = session.GetPlayer(1).Gold;
            session.EndTurn(); // P2 ends turn -> full tithes collected
            Assert.AreEqual(p1GoldBeforeFull + 2, session.GetPlayer(1).Gold);
        }

        // Half rate = floor(ceil(units / 2) * ChurchTithe / 2), rounded on the total, not per unit.
        [TestCase(1, 0)]
        [TestCase(2, 0)]
        [TestCase(3, 1)]
        [TestCase(4, 1)]
        [TestCase(5, 1)]
        [TestCase(7, 2)]
        public void CapitulatedZealotChurch_HalfTithe_RoundsRunningTotalDown(int payerUnits, int expectedTithe)
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Zealots, 10, 20, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var payerArmy = new List<UnitInstance>();
            for (int i = 0; i < payerUnits; i++)
            {
                payerArmy.Add(new UnitInstance(i + 1, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1));
            }

            var provinces = new[]
            {
                new ProvinceState(0, "Z0", false, new[] { 1 }, 1, new List<UnitInstance>(), churchOwnerId: 1),
                new ProvinceState(1, "M0", false, new[] { 0 }, 2, payerArmy, churchOwnerId: 1)
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            Assert.AreEqual(ActionResult.Ok, session.Capitulate());
            session.EndTurn(); // P1 -> P2
            int churchOwnerGold = session.GetPlayer(1).Gold;
            session.EndTurn(); // P2 pays the tithe at the end of their turn

            Assert.AreEqual(churchOwnerGold + expectedTithe, session.GetPlayer(1).Gold);
            Assert.AreEqual(payerUnits, session.Provinces[1].Units.Count);
        }

        [Test]
        public void Capitulation_WithMoreThanFiveProvinces_CapsRebellionCellsAtFive_AndKeepsFormerCapital()
        {
            var players = new[]
            {
                new PlayerProfile(1, FactionType.Militants, 10, 20, new List<UnitInstance>()),
                new PlayerProfile(2, FactionType.Zealots, 10, 0, new List<UnitInstance>())
            };
            var provinces = new ProvinceState[11];
            // P1 owns 8 provinces (0..7); province 0 is former capital (Fort + unit)
            provinces[0] = new ProvinceState(0, "Cap", true, new[] { 1 }, 1,
                new List<UnitInstance> { new(1, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1) });
            for (int i = 1; i < 8; i++)
            {
                provinces[i] = new ProvinceState(i, $"P{i}", false, new[] { i - 1 }, 1, new List<UnitInstance>());
            }
            provinces[8] = new ProvinceState(8, "Z0", false, new[] { 7, 9 }, 2, new List<UnitInstance>());
            provinces[9] = new ProvinceState(9, "Z1", false, new[] { 8, 10 }, 2, new List<UnitInstance>());
            provinces[10] = new ProvinceState(10, "Z2", false, new[] { 9 }, 2, new List<UnitInstance>());

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: true);
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn();
                session.EndTurn();
            }

            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(2));
            Assert.AreEqual(ActionResult.Ok, session.Capitulate(2));

            int cellCount = 0;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                if (session.Provinces[i].GetRebellionCell(1) != null) cellCount++;
            }

            Assert.AreEqual(5, cellCount);
            Assert.IsNotNull(session.Provinces[0].GetRebellionCell(1));
        }
    }
}