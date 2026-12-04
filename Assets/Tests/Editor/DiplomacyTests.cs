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
    public class DiplomacyTests
    {
        private const int P1 = 1;
        private const int P2 = 2;
        private const int P3 = 3;

        private static void AdvanceFullRounds(GameSession session, int playerCount, int rounds)
        {
            for (int r = 0; r < rounds; r++)
            {
                for (int p = 0; p < playerCount; p++)
                {
                    session.EndTurn();
                }
            }
        }

        private static GameSession CreateThreePlayerSession(
            FactionType p1Faction = FactionType.Militants,
            FactionType p2Faction = FactionType.Zealots,
            FactionType p3Faction = FactionType.Guilds,
            int p1Gold = 20,
            int p2Gold = 20,
            int p3Gold = 20)
        {
            var players = new[]
            {
                new PlayerProfile(P1, p1Faction, p1Gold, 0, new List<UnitInstance>()),
                new PlayerProfile(P2, p2Faction, p2Gold, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, p3Faction, p3Gold, 0, new List<UnitInstance>())
            };

            var provinces = new[]
            {
                new ProvinceState(0, "P1_A", false, new[] { 1, 2 }, P1,
                    new List<UnitInstance> { new(1, P1, p1Faction, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(1, "Neutral", false, new[] { 0, 2, 3 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>()),
                new ProvinceState(2, "P2_A", false, new[] { 0, 1, 3 }, P2,
                    new List<UnitInstance> { new(2, P2, p2Faction, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(3, "P2_B", false, new[] { 1, 2, 4 }, P2,
                    new List<UnitInstance>()),
                new ProvinceState(4, "P3_A", false, new[] { 3 }, P3,
                    new List<UnitInstance> { new(3, P3, p3Faction, UnitType.Trader, 1, 1) })
            };

            var dice = new ScriptedDiceRoller { AttackerRoll = (3, 3, 3), DefenderRoll = (1, 1, 1) };
            return TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: dice);
        }

        [Test]
        public void DefaultClosedBorders_BlocksMilitaryEntryIntoForeignRealm_AllowsOwnAndNeutral()
        {
            var session = CreateThreePlayerSession();

            // Cannot move military into P2's province by default
            Assert.AreEqual(ActionResult.BordersClosed,
                session.MoveArmy(new MoveUnitsCommand(0, 2, new[] { 1 })));

            // Can move military into Neutral province
            Assert.AreEqual(ActionResult.Ok,
                session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 })));
        }

        [Test]
        public void OpenBorders_AllowsEntryWithoutCaptureOrHostileActions_AndEnforcesFiveTurnRepealAndCooldown()
        {
            var session = CreateThreePlayerSession();
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.SignOpenBorders(P2));
            AdvanceFullRounds(session, 3, 2); // Turn 3 (Open Borders unlocks at Turn 3)
            Assert.AreEqual(3, session.TurnNumber);

            // Offering Open Borders does not activate it until P2 accepts
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            Assert.IsFalse(session.HasOpenBorders(P1, P2));
            Assert.IsTrue(session.HasPendingOpenBordersOffer(P1, P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(P1));
            Assert.IsTrue(session.HasOpenBorders(P1, P2));
            session.EndTurn(); // P3
            session.EndTurn(); // P1 (Turn 4)

            // P1 can move stronger army into P2's province 2 without capturing it
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(0));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(0, 2, new[] { 1 })));
            Assert.AreEqual(P2, session.Provinces[2].OwnerId);

            // Hostile actions are blocked while Open Borders is active
            Assert.AreEqual(ActionResult.OpenBordersActive, session.InitiateBattle(2, P2));
            Assert.AreEqual(ActionResult.OpenBordersActive, session.DeclareWar(P2));

            // Cannot repeal before 5 turns
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.RepealOpenBorders(P2));

            // Advance 5 rounds (Turn 4 -> Turn 9, 5 turns since signed on Turn 3)
            AdvanceFullRounds(session, 3, 5);
            Assert.AreEqual(9, session.TurnNumber);

            // Now can repeal unilaterally; P1's military unit in P2's province 2 is expelled back to P1's province 0
            Assert.AreEqual(ActionResult.Ok, session.RepealOpenBorders(P2));
            Assert.IsFalse(session.HasOpenBorders(P1, P2));
            Assert.AreEqual(0, session.GetUnitsForPlayer(2, P1, UnitType.RegularMilitary).Count);
            Assert.AreEqual(2, session.GetUnitsForPlayer(0, P1, UnitType.RegularMilitary).Count);

            // Cannot re-offer within 5 turns of repealing
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.SignOpenBorders(P2));

            // After 5 more rounds (Turn 14), can re-offer and P2 can accept
            AdvanceFullRounds(session, 3, 5);
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(P1));
            Assert.IsTrue(session.HasOpenBorders(P1, P2));
        }

        [Test]
        public void MissionariesAndTraders_EnterWithoutOpenBorders_AndTradersRequireWarToRaid()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Militants, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Zealots, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, FactionType.Guilds, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P1_A", false, new[] { 1 }, P1,
                    new List<UnitInstance> { new(1, P1, FactionType.Militants, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(1, "P2_A", false, new[] { 0, 2 }, P2,
                    new List<UnitInstance> { new(2, P2, FactionType.Zealots, UnitType.Missionary, 1, 1) }),
                new ProvinceState(2, "P3_A", false, new[] { 1 }, P3,
                    new List<UnitInstance> { new(3, P3, FactionType.Guilds, UnitType.Trader, 1, 1) })
            };
            var session = TestSessionFactory.Create(players, provinces,
                dice: new ScriptedDiceRoller { AttackerRoll = (3, 3, 3), DefenderRoll = (1, 1, 1) });

            // P2 Missionary enters P1's province 0; P3 Trader enters P2's province 1
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 0, new[] { 2 })));
            session.EndTurn(); // P3
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(2, 1, new[] { 3 })));
            session.EndTurn(); // P1 (Turn 2)

            // P1 can kill Missionary without War/Open Borders
            Assert.AreEqual(ActionResult.Ok, session.AttackMissionaries(0, P2));

            // Advance to Turn 6: offer Open Borders with P2, P2 accepts, P1 declares war on P3, moves into P2's province 1 and raids P3's Trader
            AdvanceFullRounds(session, 3, 4); // Turn 6, P1
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(P1));
            session.EndTurn(); // P3
            session.EndTurn(); // P1 (Turn 7)
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(P3));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 })));
            Assert.AreEqual(ActionResult.Ok, session.RaidCaravan(1, P3));
        }

        [Test]
        public void WarAndTruce_RequireFiveTurnsBeforeTruce_AndFiveTurnsCooldownBeforeNextWar()
        {
            var session = CreateThreePlayerSession();

            // Cannot battle at Peace, and cannot declare war in first 5 turns
            Assert.AreEqual(ActionResult.NotAtWar, session.InitiateBattle(2, P2));
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.DeclareWar(P2));

            AdvanceFullRounds(session, 3, 5); // Turn 6
            Assert.AreEqual(6, session.TurnNumber);

            // Declare war on P2 -> can enter, battle, and capture
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(P2));
            Assert.IsTrue(session.AreAtWar(P1, P2));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(0));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(0, 2, session.GetMovableUnitIds(0))));
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(2, P2));
            Assert.AreEqual(P1, session.Provinces[2].OwnerId);

            // End turn so P1 has fresh AP on Turn 7, then verify cannot make truce before 5 turns
            AdvanceFullRounds(session, 3, 1);
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.MakeTruce(P2));

            // After 5 turns from war start (Turn 11), can make truce
            AdvanceFullRounds(session, 3, 4);
            Assert.AreEqual(ActionResult.Ok, session.MakeTruce(P2));
            Assert.IsFalse(session.AreAtWar(P1, P2));

            // Cannot declare war again within 5 turns of truce
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.DeclareWar(P2));

            // After 5 turns (Turn 16), can declare war again
            AdvanceFullRounds(session, 3, 5);
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(P2));
        }

        [Test]
        public void Embargo_BlockedInFirstFiveTurns_EnforcesCooldowns_AndConfiscatesGuildAssetsForFortyPercent()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Zealots, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, FactionType.Guilds, 0, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P1_A", false, new[] { 1 }, P1,
                    new List<UnitInstance>
                    {
                        new(1, P3, FactionType.Guilds, UnitType.Trader, 1, 1)
                    }).WithAddedTradingPost(P3),
                new ProvinceState(1, "P1_B", false, new[] { 0, 2 }, P1, new List<UnitInstance>()),
                new ProvinceState(2, "P2_A", false, new[] { 1, 3 }, P2, new List<UnitInstance>())
                    .WithAddedTradingPost(P3),
                new ProvinceState(3, "P2_B", false, new[] { 2, 4 }, P2, new List<UnitInstance>()),
                new ProvinceState(4, "P2_C", false, new[] { 3 }, P2, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces);

            // Cannot embargo in turns 1..5
            Assert.AreEqual(ActionResult.EmbargoTooEarly, session.DeclareEmbargo(P3));
            AdvanceFullRounds(session, 3, 5); // Now Turn 6
            Assert.AreEqual(6, session.TurnNumber);

            int goldBefore = session.CurrentPlayer.Gold;
            // Embargo P3 (Guilds): removes 1 trading post (cost 4) + 1 trader (cost 2) = total 6 -> 40% = 2G
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(P3));
            Assert.IsTrue(session.IsEmbargoedBy(P1, P3));
            Assert.AreEqual(goldBefore + 2, session.CurrentPlayer.Gold);
            Assert.IsFalse(session.Provinces[0].HasTradingPostOwnedBy(P3));
            Assert.AreEqual(0, session.GetUnitsForPlayer(0, P3, UnitType.Trader).Count);

            // Cannot repeal within 5 turns
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.RepealEmbargo(P3));
            AdvanceFullRounds(session, 3, 5); // Turn 11
            Assert.AreEqual(ActionResult.Ok, session.RepealEmbargo(P3));
            Assert.IsFalse(session.IsEmbargoedBy(P1, P3));

            // 5-turn cooldown before re-embargoing
            Assert.AreEqual(ActionResult.DiplomacyCooldownActive, session.DeclareEmbargo(P3));
            AdvanceFullRounds(session, 3, 5); // Turn 16
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(P3));
        }

        [Test]
        public void EmbargoBetweenRealms_BlocksGuildCaravanBetweenThem_AndSingleRealmSharesTwentyPercent()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Zealots, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, FactionType.Guilds, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P1_A", false, new[] { 1 }, P1,
                    new List<UnitInstance> { new(1, P3, FactionType.Guilds, UnitType.Trader, 1, 1) })
                    .WithAddedTradingPost(P3),
                new ProvinceState(1, "P1_B", false, new[] { 0, 2 }, P1,
                    new List<UnitInstance>())
                    .WithAddedTradingPost(P3),
                new ProvinceState(2, "P2_A", false, new[] { 1 }, P2,
                    new List<UnitInstance>())
                    .WithAddedTradingPost(P3)
            };
            var session = TestSessionFactory.Create(players, provinces);
            AdvanceFullRounds(session, 3, 5); // Turn 6

            // P1 embargoes P2
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(P2));
            session.EndTurn(); // P2
            session.EndTurn(); // P3 (Guilds)

            // Guilds cannot run caravan between P1 and P2
            Assert.AreEqual(ActionResult.TargetEmbargoed, session.RunCaravan(new[] { 0, 1, 2 }));

            // Guilds CAN run caravan inside P1's single realm (0 -> 1); 20% of profit goes to P1
            int p1GoldBefore = session.GetPlayer(P1).Gold;
            int p3GoldBefore = session.CurrentPlayer.Gold;
            // Path 0->1: 1 traversed * (2 + 0 extra posts) + 2 own posts (+2) = 4 profit; transit toll 1G to P1.
            // 20% of 4 = 0 (integer) -> let's test with higher profit or verify 20% math on a 3-province path!
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 0, 1 }));
            Assert.Greater(session.GetPlayer(P1).Gold, p1GoldBefore);
            Assert.Greater(session.CurrentPlayer.Gold, p3GoldBefore);
        }

        [Test]
        public void SingleRealmCaravan_SharesTwentyPercentWithRealmOwner_AndOwnRealmPenaltyWhenEmbargoed()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, FactionType.Guilds, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P1_0", false, new[] { 1 }, P1,
                    new List<UnitInstance> { new(1, P3, FactionType.Guilds, UnitType.Trader, 1, 1) })
                    .WithAddedTradingPost(P3),
                new ProvinceState(1, "P1_1", false, new[] { 0, 2 }, P1, new List<UnitInstance>()),
                new ProvinceState(2, "P1_2", false, new[] { 1 }, P1, new List<UnitInstance>())
                    .WithAddedTradingPost(P3),
                new ProvinceState(3, "P3_0", false, new[] { 4 }, P3,
                    new List<UnitInstance> { new(2, P3, FactionType.Guilds, UnitType.Trader, 1, 1) })
                    .WithAddedTradingPost(P3),
                new ProvinceState(4, "P3_1", false, new[] { 3, 5 }, P3, new List<UnitInstance>()),
                new ProvinceState(5, "P3_2", false, new[] { 4 }, P3, new List<UnitInstance>())
                    .WithAddedTradingPost(P3)
            };
            var session = TestSessionFactory.Create(players, provinces);
            session.EndTurn(); // P3 (Guilds)

            // Route 0->1->2 inside P1's realm:
            // 2 traversed * (2 + 1 extra post) = 6 + 2 own posts = 8 profit.
            // P1 gets 2 transit tolls (+2) + 20% of 8 (1) = +3G; P3 pays 2 tolls and gets 8 - 1 = 7G (net +5G).
            int p1Before = session.GetPlayer(P1).Gold;
            int p3Before = session.CurrentPlayer.Gold;
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 0, 1, 2 }));
            Assert.AreEqual(p1Before + 3, session.GetPlayer(P1).Gold);
            Assert.AreEqual(p3Before + 5, session.CurrentPlayer.Gold);

            // Advance to Turn 6 and have P1 embargo P3
            session.EndTurn(); // P1 (Turn 2)
            AdvanceFullRounds(session, 2, 4); // Turn 6, P1
            Assert.AreEqual(6, session.TurnNumber);
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(P3));
            session.EndTurn(); // P3

            // Now P3 runs caravan 3->4->5 inside P3's OWN realm while embargoed:
            // Base profit: 2 traversed * 2 (only 2 posts remain after P1 confiscation) = 4 + 2 own posts = 6.
            // 50% embargo penalty -> 3G!
            int p3OwnBefore = session.CurrentPlayer.Gold;
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 3, 4, 5 }));
            Assert.AreEqual(p3OwnBefore + 3, session.CurrentPlayer.Gold);
        }

        [Test]
        public void Guerrillas_AreUnaffectedByDiplomacy_UntilAscendingToLandedFaction()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Guerrillas, 20, 30, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "A", false, new[] { 1 }, P2,
                    new List<UnitInstance> { new(1, P1, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1) },
                    rebellionCell: new RebellionCell(P1, true)),
                new ProvinceState(1, "B", false, new[] { 0, 2 }, P2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(P1, true)),
                new ProvinceState(2, "C", false, new[] { 1, 3 }, P2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(P1, true)),
                new ProvinceState(3, "D", false, new[] { 2, 4 }, P2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(P1, false)),
                new ProvinceState(4, "E", false, new[] { 3, 5 }, P2, new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(P1, false)),
                new ProvinceState(5, "F", false, new[] { 4 }, P2, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces);

            // Guerrillas cannot use diplomacy and cannot be targeted by diplomacy
            Assert.AreEqual(ActionResult.InvalidDiplomacyTarget, session.DeclareWar(P2));
            Assert.AreEqual(ActionResult.InvalidDiplomacyTarget, session.SignOpenBorders(P2));
            session.EndTurn();
            Assert.AreEqual(ActionResult.InvalidDiplomacyTarget, session.DeclareWar(P1));
            session.EndTurn();

            // Guerrillas can freely move into P2's province 1 while still Guerrillas
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 })));

            // Ascend to Militants -> automatically declares war on P2 (last controller of emerged provinces)
            Assert.AreEqual(ActionResult.Ok, session.Ascend(FactionType.Militants));
            Assert.AreEqual(FactionType.Militants, session.CurrentPlayer.Faction);
            Assert.IsTrue(session.AreAtWar(P1, P2));
        }

        [Test]
        public void OpenBordersAndEmbargo_AreMutuallyExclusive()
        {
            var session = CreateThreePlayerSession();
            AdvanceFullRounds(session, 3, 5); // Turn 6

            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            session.EndTurn(); // P2 accepts Open Borders
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(P1));
            session.EndTurn(); // P3
            session.EndTurn(); // P1
            Assert.AreEqual(ActionResult.OpenBordersActive, session.DeclareEmbargo(P2));

            AdvanceFullRounds(session, 3, 5); // Turn 12
            Assert.AreEqual(ActionResult.Ok, session.RepealOpenBorders(P2));
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(P2));

            // Neither P1 nor P2 can sign Open Borders while Embargo is active
            Assert.AreEqual(ActionResult.TargetEmbargoed, session.SignOpenBorders(P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.TargetEmbargoed, session.SignOpenBorders(P1));
            session.EndTurn(); // P3
            session.EndTurn(); // P1

            AdvanceFullRounds(session, 3, 5); // Turn 17
            Assert.AreEqual(ActionResult.Ok, session.RepealEmbargo(P2));
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(P1));
            Assert.IsTrue(session.HasOpenBorders(P1, P2));
        }

        [Test]
        public void GuerrillaAscension_AutomaticallyDeclaresWarOnLastControllersOfEmergedProvinces()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Guerrillas, 20, 30, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Militants, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, FactionType.Zealots, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P2_Open", false, new[] { 1 }, P2,
                    new List<UnitInstance>(), rebellionCell: new RebellionCell(P1, false)),
                new ProvinceState(1, "P2_B", false, new[] { 0, 2 }, P2,
                    new List<UnitInstance>(), rebellionCell: new RebellionCell(P1, true)),
                new ProvinceState(2, "P2_C", false, new[] { 1, 3 }, P2,
                    new List<UnitInstance>(), rebellionCell: new RebellionCell(P1, true)),
                new ProvinceState(3, "P3_A", false, new[] { 2, 4 }, P3,
                    new List<UnitInstance>(), rebellionCell: new RebellionCell(P1, true)),
                new ProvinceState(4, "P3_B", false, new[] { 3 }, P3,
                    new List<UnitInstance>(), rebellionCell: new RebellionCell(P1, false))
            };
            var session = TestSessionFactory.Create(players, provinces);

            // Incite open rebellion in province 0 so OwnerId flips to P1 before ascension
            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(0));
            Assert.AreEqual(P1, session.Provinces[0].OwnerId);

            Assert.AreEqual(ActionResult.Ok, session.Ascend(FactionType.Militants));
            Assert.IsTrue(session.AreAtWar(P1, P2));
            Assert.IsTrue(session.AreAtWar(P1, P3));
        }

        [Test]
        public void DeclareWar_OnGuilds_ConfiscatesTradingPostsAndTradersInRealmForFortyPercent()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Zealots, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(P3, FactionType.Guilds, 0, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P1_A", false, new[] { 1 }, P1,
                    new List<UnitInstance>
                    {
                        new(1, P3, FactionType.Guilds, UnitType.Trader, 1, 1)
                    }).WithAddedTradingPost(P3),
                new ProvinceState(1, "P1_B", false, new[] { 0, 2 }, P1, new List<UnitInstance>()),
                new ProvinceState(2, "P2_A", false, new[] { 1, 3 }, P2, new List<UnitInstance>())
                    .WithAddedTradingPost(P3),
                new ProvinceState(3, "P2_B", false, new[] { 2, 4 }, P2, new List<UnitInstance>()),
                new ProvinceState(4, "P2_C", false, new[] { 3 }, P2, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces);
            AdvanceFullRounds(session, 3, 5); // Turn 6

            int goldBefore = session.CurrentPlayer.Gold;
            // Declare war on P3 (Guilds): removes 1 trading post (cost 4) + 1 trader (cost 2) = total 6 -> 40% = 2G
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(P3));
            Assert.IsTrue(session.AreAtWar(P1, P3));
            Assert.AreEqual(goldBefore + 2, session.CurrentPlayer.Gold);
            Assert.IsFalse(session.Provinces[0].HasTradingPostOwnedBy(P3));
            Assert.AreEqual(0, session.GetUnitsForPlayer(0, P3, UnitType.Trader).Count);
            // Foreign trading post in P2's realm is untouched
            Assert.IsTrue(session.Provinces[2].HasTradingPostOwnedBy(P3));
        }

        [Test]
        public void OpenBorders_CanBeRejected_AndRepealExpelsMilitaryToNearestRealmProvinceViaBfs()
        {
            var players = new[]
            {
                new PlayerProfile(P1, FactionType.Militants, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(P2, FactionType.Zealots, 20, 0, new List<UnitInstance>())
            };
            // Chain: 0 (P1_Far) - 1 (P1_Near) - 2 (P2_Border) - 3 (P2_Deep)
            var provinces = new[]
            {
                new ProvinceState(0, "P1_Far", false, new[] { 1 }, P1, new List<UnitInstance>()),
                new ProvinceState(1, "P1_Near", false, new[] { 0, 2 }, P1,
                    new List<UnitInstance> { new(1, P1, FactionType.Militants, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(2, "P2_Border", false, new[] { 1, 3 }, P2, new List<UnitInstance>()),
                new ProvinceState(3, "P2_Deep", false, new[] { 2 }, P2, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces);
            AdvanceFullRounds(session, 2, 2); // Turn 3

            // P1 offers Open Borders; P2 rejects
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.RejectOpenBorders(P1));
            Assert.IsFalse(session.HasOpenBorders(P1, P2));
            Assert.IsFalse(session.HasPendingOpenBordersOffer(P1, P2));
            session.EndTurn(); // P1 (Turn 4)

            // P1 offers again; P2 accepts
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(P2));
            session.EndTurn(); // P2
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(P1));
            Assert.IsTrue(session.HasOpenBorders(P1, P2));
            session.EndTurn(); // P1 (Turn 5)

            // P1 moves unit from 1 -> 2 -> 3
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, new[] { 1 })));
            session.EndTurn(); // P2
            session.EndTurn(); // P1 (Turn 6)
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(2, 3, new[] { 1 })));
            AdvanceFullRounds(session, 2, 4); // Turn 10

            // Repeal expels unit from 3 -> nearest P1 province (1, not 0!) via BFS
            Assert.AreEqual(ActionResult.Ok, session.RepealOpenBorders(P2));
            Assert.AreEqual(0, session.GetUnitsForPlayer(3, P1, UnitType.RegularMilitary).Count);
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, P1, UnitType.RegularMilitary).Count);
            Assert.AreEqual(0, session.GetUnitsForPlayer(0, P1, UnitType.RegularMilitary).Count);
        }

        [Test]
        public void CapitulateToTargetPlayer_RequiresWar_AndTransfersProvincesToTarget()
        {
            var session = CreateThreePlayerSession();

            // Cannot capitulate to a player we are not at war with
            Assert.AreEqual(ActionResult.NotAtWar, session.Capitulate(P2));
            Assert.IsFalse(session.CanCapitulateTo(P2));

            AdvanceFullRounds(session, 3, 5); // Turn 6
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(P2));
            Assert.IsTrue(session.CanCapitulateTo(P2));

            Assert.AreEqual(ActionResult.Ok, session.Capitulate(P2));
            Assert.AreEqual(FactionType.Guerrillas, session.GetPlayer(P1).Faction);
            Assert.AreEqual(P2, session.Provinces[0].OwnerId);
            Assert.AreEqual(P1, session.Provinces[0].GetRebellionCell(P1).OwnerId);
        }
    }
}
