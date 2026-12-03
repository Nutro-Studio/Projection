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
    public class GuildRulesetTests
    {
        private const int GuildPlayer = 1;
        private const int MilitantPlayer = 2;
        private const int ZealotPlayer = 3;

        private static GameSession CreateGuildSession(
            int startingGold = 15,
            bool targetFortified = false,
            IDiceRoller dice = null,
            bool province0HasTradingPost = true)
        {
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, startingGold, 0, new List<UnitInstance>()),
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(ZealotPlayer, FactionType.Zealots, 10, 0, new List<UnitInstance>())
            };

            // Linear chain: 0 (Neutral, Guild Trader + optional Trading Post) - 1 (Militant) - 2 (Zealot) - 3 (Neutral, Trading Post)
            var provinces = new[]
            {
                new ProvinceState(0, "Freeport", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance> { new(1, GuildPlayer, FactionType.Guilds, UnitType.Trader, 1, 1) },
                    tradingPostOwnerId: province0HasTradingPost ? GuildPlayer : ProvinceState.NoTradingPost),
                new ProvinceState(1, "Ironmarch", targetFortified, new[] { 0, 2 }, MilitantPlayer,
                    new List<UnitInstance>
                        { new(2, MilitantPlayer, FactionType.Militants, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(2, "Sanctum", false, new[] { 1, 3 }, ZealotPlayer,
                    new List<UnitInstance>(), churchOwnerId: ZealotPlayer),
                new ProvinceState(3, "Outpost", false, new[] { 2 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>(), tradingPostOwnerId: GuildPlayer)
            };

            return TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: dice);
        }

        [Test]
        public void Guilds_AreNonLanded_AndCannotRecruitMilitaryUnits()
        {
            Assert.IsFalse(new GuildRuleset().IsLanded);
            var session = CreateGuildSession(startingGold: 10);
            Assert.AreEqual(ActionResult.NotYourProvince, session.BuyUnit(1));
        }

        [Test]
        public void BuildTradingPost_GrantsFreeTrader_AndEnforcesTraderCap()
        {
            var session = CreateGuildSession(startingGold: 15, province0HasTradingPost: false);
            Assert.AreEqual(ActionResult.Ok, session.BuildTradingPost(1));

            Assert.AreEqual(15, session.CurrentPlayer.Gold, "Second trading post is still free.");
            Assert.AreEqual(GuildPlayer, session.Provinces[1].TradingPostOwnerId);
            Assert.AreEqual(2, session.CountPlayerUnitsOfType(GuildPlayer, UnitType.Trader));
            Assert.AreEqual(2, session.CountOwnedTradingPosts(GuildPlayer));

            Assert.AreEqual(ActionResult.TraderCapReached, session.BuyTrader(1));
        }

        [Test]
        public void BuildTradingPost_Rejected_WhenPlayerAlreadyHasAdjacentTradingPost()
        {
            var session = CreateGuildSession(startingGold: 15);
            Assert.AreEqual(ActionResult.AdjacentTradingPost, session.BuildTradingPost(1));
            Assert.IsFalse(session.Provinces[1].HasTradingPost);
        }

        [Test]
        public void BuildTradingPost_Allowed_WhenOtherPlayerHasAdjacentTradingPost()
        {
            const int otherGuild = 4;
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 15, 0, new List<UnitInstance>()),
                new PlayerProfile(otherGuild, FactionType.Guilds, 15, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "OtherPost", false, new[] { 1 }, otherGuild,
                    new List<UnitInstance>(), tradingPostOwnerId: otherGuild),
                new ProvinceState(1, "Target", false, new[] { 0 }, otherGuild,
                    new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            Assert.AreEqual(ActionResult.Ok, session.BuildTradingPost(1));
            Assert.AreEqual(GuildPlayer, session.Provinces[1].TradingPostOwnerId);
        }

        [Test]
        public void RunCaravan_BetweenTradingPosts_PaysTransitTolls_GainsScalingGold_AndMovesTrader()
        {
            var session = CreateGuildSession(startingGold: 10);

            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 0, 1, 2, 3 }));
            session.EndTurn();
            session.EndTurn();
            session.EndTurn();
            Assert.AreEqual(ActionResult.Ok, session.AdvanceCaravan(2));

            Assert.AreEqual(18, session.CurrentPlayer.Gold); // +2 passive income from 2 owned trading posts
            Assert.AreEqual(12, session.GetPlayer(MilitantPlayer).Gold);
            Assert.AreEqual(12, session.GetPlayer(ZealotPlayer).Gold);
            Assert.AreEqual(0, session.Provinces[0].Units.Count);
            Assert.AreEqual(1, session.Provinces[3].Units.Count);
            Assert.IsTrue(session.Provinces[3].Units[0].HasActed);
        }

        [Test]
        public void RunCaravan_Rejected_WhenEndpointsLackTradingPosts()
        {
            var session = CreateGuildSession(startingGold: 10);
            Assert.AreEqual(ActionResult.InvalidCaravanPath, session.RunCaravan(new[] { 0, 1, 2 }));
        }

        [Test]
        public void RunCaravan_FinishingAtForeignGuildTradingPost_PaysThirdProfitAndGrantsVp()
        {
            const int otherGuildPlayer = 4;
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(otherGuildPlayer, FactionType.Guilds, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "Start", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance> { new(1, GuildPlayer, FactionType.Guilds, UnitType.Trader, 1, 1) },
                    tradingPostOwnerId: GuildPlayer),
                new ProvinceState(1, "Mid", false, new[] { 0, 2 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>()),
                new ProvinceState(2, "End", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>(), tradingPostOwnerId: otherGuildPlayer)
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // Base = 2*2 = 4, +1 own TP (0), +2 foreign TP (2) = 7 total; 7/3 = 2 gold share to P4; P4 gets +1 VP (route TP) +2 VP (finish at Guild TP) = 3 VP
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 0, 1, 2 }));
            Assert.AreEqual(15, session.GetPlayer(GuildPlayer).Gold);
            Assert.AreEqual(12, session.GetPlayer(otherGuildPlayer).Gold);
            Assert.AreEqual(3, session.GetPlayer(otherGuildPlayer).VictoryPoints);
        }

        [Test]
        public void HostileBuyout_PurchasesUnfortifiedProvince_PlacesTradingPost_AndRetreatsGarrison()
        {
            var session = CreateGuildSession(startingGold: 20, targetFortified: false, province0HasTradingPost: false);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));

            int expectedCost = session.GetHostileBuyoutCost(1);
            Assert.AreEqual(8, expectedCost);

            Assert.AreEqual(ActionResult.Ok, session.HostileBuyout(1));
            Assert.AreEqual(GuildPlayer, session.Provinces[1].OwnerId);
            Assert.AreEqual(GuildPlayer, session.Provinces[1].TradingPostOwnerId);
            Assert.AreEqual(2, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.Trader).Count);
            Assert.AreEqual(12, session.CurrentPlayer.Gold);
            Assert.AreEqual(18, session.GetPlayer(MilitantPlayer).Gold);
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, MilitantPlayer).Count);
        }

        [Test]
        public void HostileBuyout_Rejected_WhenPlayerAlreadyHasAdjacentTradingPost()
        {
            var session = CreateGuildSession(startingGold: 20, targetFortified: false, province0HasTradingPost: true);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));

            Assert.AreEqual(ActionResult.AdjacentTradingPost, session.HostileBuyout(1));
            Assert.AreEqual(MilitantPlayer, session.Provinces[1].OwnerId);
        }

        [Test]
        public void Guilds_ReceiveOneGoldPerTurnPerOwnedTradingPost()
        {
            var session = CreateGuildSession(startingGold: 10);
            Assert.AreEqual(2, session.CountOwnedTradingPosts(GuildPlayer));

            session.EndTurn(); // Guilds ends turn -> +2G from 2 trading posts
            Assert.AreEqual(12, session.GetPlayer(GuildPlayer).Gold);
        }

        [Test]
        public void Embargo_BlocksBuyout_AndAllowsRaidingGuildCaravans()
        {
            var session = CreateGuildSession(startingGold: 20);
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Zealots
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6)

            // Cannot raid at peace, and declaring war allows raiding Trader in Neutral province 0
            Assert.AreEqual(ActionResult.NotAtWar, session.RaidCaravan(0, GuildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 0, new[] { 2 })));
            Assert.AreEqual(ActionResult.Ok, session.RaidCaravan(0, GuildPlayer));
            Assert.AreEqual(17, session.CurrentPlayer.Gold); // 10 + 5 upkeep + 2 raid bounty
            Assert.AreEqual(0, session.GetUnitsForPlayer(0, GuildPlayer, UnitType.Trader).Count);
        }

        [Test]
        public void LevyEscort_TransfersExistingUnitFromSource_AndExpiresAfterFiveTurns()
        {
            var session = CreateGuildSession(startingGold: 10);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));

            // Cannot levy inside another player's realm without Open Borders
            Assert.AreEqual(ActionResult.BordersClosed, session.LevyEscort(1, MilitantPlayer, 4));

            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Zealots
                session.EndTurn(); // Guilds
            }
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(MilitantPlayer));
            session.EndTurn(); // Militants accepts Open Borders
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(GuildPlayer));
            session.EndTurn(); // Zealots
            session.EndTurn(); // Guilds

            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(1, MilitantPlayer, 3));
            Assert.AreEqual(19, session.CurrentPlayer.Gold); // 10 + 6*2 passive trading post income - 3 levy
            Assert.AreEqual(19, session.GetPlayer(MilitantPlayer).Gold); // 10 + 6*1 upkeep + 3 levy

            // Levy came at the expense of Militants' existing military unit
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, MilitantPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(ActionResult.NoTargetUnits, session.LevyEscort(1, MilitantPlayer, 4));

            var guildEscorts = session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary);
            Assert.AreEqual(1, guildEscorts.Count);
            Assert.AreEqual(FactionType.Militants, guildEscorts[0].OriginalFaction);
            Assert.AreEqual(5, guildEscorts[0].RemainingLevyTurns);

            // End 4 full rounds (Guilds takes turns 6..9) -> levy still active with 1 turn left
            for (int round = 0; round < 4; round++)
            {
                session.EndTurn(); // Guilds -> Militants
                session.EndTurn(); // Militants -> Zealots
                session.EndTurn(); // Zealots -> Guilds
            }

            Assert.AreEqual(1, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(1,
                session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary)[0].RemainingLevyTurns);

            // End 5th Guilds turn -> levy expires and returns to original owner
            session.EndTurn();
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary).Count);
            var returned = session.GetUnitsForPlayer(1, MilitantPlayer, UnitType.RegularMilitary);
            Assert.AreEqual(1, returned.Count);
            Assert.AreEqual(-1, returned[0].RemainingLevyTurns);
        }

        [Test]
        public void EscortedTrader_CannotBeRaidedDirectly_AndIsRaidedOnlyIfEscortWipedOutInBattle()
        {
            var dice = new ScriptedDiceRoller { AttackerRoll = (2, 2, 2), DefenderRoll = (0, 0, 0) };
            var session = CreateGuildSession(startingGold: 15, dice: dice);
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Zealots
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6): buy a unit, offer Open Borders with Zealots
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1));
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(ZealotPlayer));
            session.EndTurn(); // Zealots: accept Open Borders from Militants
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(MilitantPlayer));
            session.EndTurn(); // Guilds: offer Open Borders with Zealots
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(ZealotPlayer));
            session.EndTurn(); // Militants: move 1 unit to Zealot province 2, declare war on Guilds
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, new[] { 2 })));
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));
            session.EndTurn(); // Zealots: accept Open Borders from Guilds
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(GuildPlayer));
            session.EndTurn(); // Guilds: buy trader, move to 2, levy escort in 2
            Assert.AreEqual(ActionResult.Ok, session.BuyTrader(3));
            var trader3 = session.GetUnitsForPlayer(3, GuildPlayer, UnitType.Trader)[0].Id;
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(3, 2, new[] { trader3 })));
            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(2, MilitantPlayer, 4));
            session.EndTurn(); // Militants: move remaining unit from 1 to 2 and attack escort

            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, session.GetMovableUnitIds(1))));
            Assert.AreEqual(ActionResult.TraderEscorted, session.RaidCaravan(2, GuildPlayer));
            Assert.AreEqual(1, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.Trader).Count);

            // Militants attack and wipe out the 1-unit Guild escort -> Trader is automatically raided
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(2, GuildPlayer));
            Assert.AreEqual(0, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(0, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.Trader).Count);
            Assert.AreEqual(19, session.CurrentPlayer.Gold); // 10 + 7*1 upkeep - 3 buy + 0 upkeep + 3 levy + 2 trader raid bounty
        }

        [Test]
        public void EscortedTrader_IsNotRaidedWhenEscortWinsBattle()
        {
            var dice = new ScriptedDiceRoller { AttackerRoll = (0, 0, 0), DefenderRoll = (0, 0, 0) };
            var session = CreateGuildSession(startingGold: 20, dice: dice);
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Zealots
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6): buy 2 more units in province 1 (total 3), offer Open Borders with Zealots
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1));
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(ZealotPlayer));
            session.EndTurn(); // Zealots: accept Open Borders from Militants
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(MilitantPlayer));
            session.EndTurn(); // Guilds: offer Open Borders with Zealots
            Assert.AreEqual(ActionResult.Ok, session.SignOpenBorders(ZealotPlayer));
            session.EndTurn(); // Militants: move 1 unit to 2
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, new[] { 2 })));
            session.EndTurn(); // Zealots: accept Open Borders from Guilds
            Assert.AreEqual(ActionResult.Ok, session.AcceptOpenBorders(GuildPlayer));
            session.EndTurn(); // Guilds
            Assert.AreEqual(ActionResult.Ok, session.BuyTrader(3));
            var trader3 = session.GetUnitsForPlayer(3, GuildPlayer, UnitType.Trader)[0].Id;
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(3, 2, new[] { trader3 })));
            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(2, MilitantPlayer, 4));
            session.EndTurn(); // Militants: move 1 more unit to 2, declare war on Guilds
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, session.GetMovableUnitIds(1))));
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));

            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(2, GuildPlayer));
            Assert.AreEqual(1, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(1, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.Trader).Count);
        }

        [Test]
        public void BuyUnit_GuildsCanRecruitInOwnedProvinceAtHigherPrice()
        {
            var session = CreateGuildSession(startingGold: 20, province0HasTradingPost: false);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));
            Assert.AreEqual(ActionResult.Ok, session.HostileBuyout(1)); // costs 8G -> 12G left

            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1)); // costs GuildUnitCost (4G) -> 8G left
            Assert.AreEqual(8, session.CurrentPlayer.Gold);
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary).Count);
        }

        [Test]
        public void GuildScoring_AwardsTradingPosts_BankedGoldPerTen_AndThreePlusCaravanRoutes()
        {
            var session = CreateGuildSession(startingGold: 16);
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 0, 1, 2, 3 }));
            session.EndTurn();
            session.EndTurn();
            session.EndTurn();
            Assert.AreEqual(ActionResult.Ok, session.AdvanceCaravan(2));

            session.EndTurn();

            Assert.AreEqual(8, session.GetPlayer(GuildPlayer).VictoryPoints);
        }

        [Test]
        public void Guilds_WithLessThanTwoTradingPosts_PlaceFreePostsWithoutExtraTraders_ThenFreeTraderIfZero()
        {
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 0, 0, new List<UnitInstance>()),
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P0", false, new[] { 1 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(1, "P1", false, new[] { 0, 2 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(2, "P2", false, new[] { 1 }, MilitantPlayer, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // End Guilds -> Militants -> Guilds to trigger start-of-turn recovery evaluation
            session.EndTurn();
            session.EndTurn();

            Assert.AreEqual(GuildRecoveryMode.PlaceTradingPost, session.PendingGuildRecoveryMode);
            Assert.AreEqual(2, session.PendingGuildTransitionPostsRemaining);

            // Place 1st free post at 0 (no free trader granted)
            Assert.AreEqual(ActionResult.Ok, session.PlaceTransitionTradingPost(0));
            Assert.AreEqual(0, session.CountPlayerUnitsOfType(GuildPlayer, UnitType.Trader));
            Assert.AreEqual(GuildRecoveryMode.PlaceTradingPost, session.PendingGuildRecoveryMode);
            Assert.AreEqual(1, session.PendingGuildTransitionPostsRemaining);

            // Cannot place adjacent at 1; place 2nd free post at 2 (still no trader granted)
            Assert.AreEqual(ActionResult.AdjacentTradingPost, session.PlaceTransitionTradingPost(1));
            Assert.AreEqual(ActionResult.Ok, session.PlaceTransitionTradingPost(2));
            Assert.AreEqual(2, session.CountOwnedTradingPosts(GuildPlayer));
            Assert.AreEqual(0, session.CountPlayerUnitsOfType(GuildPlayer, UnitType.Trader));

            // Now Step 2 triggers: must place 1 free trader at one of our trading posts
            Assert.AreEqual(GuildRecoveryMode.PlaceTrader, session.PendingGuildRecoveryMode);
            Assert.AreEqual(ActionResult.NotYourProvince, session.PlaceFreeTrader(1));
            Assert.AreEqual(ActionResult.Ok, session.PlaceFreeTrader(0));

            Assert.AreEqual(1, session.CountPlayerUnitsOfType(GuildPlayer, UnitType.Trader));
            Assert.AreEqual(GuildRecoveryMode.None, session.PendingGuildRecoveryMode);
        }

        [Test]
        public void Guilds_WhenBlockedEverywhere_DescendsIntoGuerrillas_InTwoAdjacentNonCapitalProvinces()
        {
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 10, 20, new List<UnitInstance>()),
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M_Cap", false, new[] { 1 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(1, "M_1", false, new[] { 0, 2 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(2, "M_2", false, new[] { 1 }, MilitantPlayer, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // Advance 5 rounds to Turn 6 (Militants), then Militants declares war on Guilds (only other player owns all provinces)
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6)
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));

            // Start of Guilds' turn: < 2 trading posts and war with Militants blocks all provinces -> descend to Guerrillas
            session.EndTurn();
            Assert.AreEqual(FactionType.Guerrillas, session.CurrentPlayer.Faction);
            Assert.AreEqual(GuildRecoveryMode.DescendToGuerrillaCells, session.PendingGuildRecoveryMode);
            Assert.AreEqual(2, session.PendingGuildDescentRemaining);

            // Place 1st cell + 1 military unit in province 1, then adjacent province 2
            Assert.AreEqual(ActionResult.Ok, session.PlaceGuildDescentCell(1));
            Assert.AreEqual(1, session.PendingGuildDescentRemaining);
            Assert.AreEqual(ActionResult.Ok, session.PlaceGuildDescentCell(2));

            Assert.AreEqual(GuildRecoveryMode.None, session.PendingGuildRecoveryMode);
            Assert.IsNotNull(session.Provinces[1].GetRebellionCell(GuildPlayer));
            Assert.IsNotNull(session.Provinces[2].GetRebellionCell(GuildPlayer));
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(1, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.RegularMilitary).Count);
        }

        [Test]
        public void Guilds_AtWarOrEmbargoed_CannotBuildTradingPostsMoveTradersOrRunCaravansInRealm()
        {
            var session = CreateGuildSession(startingGold: 20);
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Zealots
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6)
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));
            session.EndTurn(); // Zealots
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(GuildPlayer));
            session.EndTurn(); // Guilds

            // Cannot build trading post in Militants' (at war) or Zealots' (embargoed) province
            Assert.AreEqual(ActionResult.AlreadyAtWar, session.BuildTradingPost(1));
            Assert.AreEqual(ActionResult.TargetEmbargoed, session.BuildTradingPost(2));

            // Cannot move Trader into Militants' (at war) or Zealots' (embargoed) province
            Assert.AreEqual(ActionResult.AlreadyAtWar, session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 })));

            // Cannot run Caravan through Militants' (at war) or Zealots' (embargoed) province
            Assert.AreEqual(ActionResult.AlreadyAtWar, session.RunCaravan(new[] { 0, 1, 2, 3 }));
        }

        [Test]
        public void Guilds_CannotBeForcedCapitulatedUntilReachingThreeProvinces_ThenCanBeCapitulated()
        {
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "G0", false, new[] { 1 }, GuildPlayer,
                    new List<UnitInstance> { new(1, GuildPlayer, FactionType.Guilds, UnitType.RegularMilitary, 1, 1) },
                    tradingPostOwnerId: GuildPlayer),
                new ProvinceState(1, "G1", false, new[] { 0, 2 }, GuildPlayer, new List<UnitInstance>()),
                new ProvinceState(2, "M0", false, new[] { 1, 3 }, MilitantPlayer,
                    new List<UnitInstance> { new(2, MilitantPlayer, FactionType.Militants, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(3, "M1", false, new[] { 2, 4 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(4, "M2", false, new[] { 3, 5 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(5, "M3", false, new[] { 4, 6 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(6, "Freeport", false, new[] { 5 }, ProvinceState.NeutralOwner, new List<UnitInstance>(),
                    tradingPostOwnerId: GuildPlayer)
            };
            var dice = new ScriptedDiceRoller { AttackerRoll = (3, 3, 3), DefenderRoll = (0, 0, 0) };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: true, dice: dice);

            // Guilds start with 2 provinces (< 3): ending turn does NOT force-capitulate Guilds
            session.EndTurn(); // Guilds -> Militants
            Assert.AreEqual(FactionType.Guilds, session.GetPlayer(GuildPlayer).Faction);

            // Advance to Turn 6 and have Militants declare war and capture 1 province from Guilds (2 -> 1)
            for (int r = 0; r < 4; r++)
            {
                session.EndTurn(); // Guilds
                session.EndTurn(); // Militants
            }
            session.EndTurn(); // Guilds
            session.EndTurn(); // Militants (Turn 6)
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(2, 1, new[] { 2 })));
            // Guilds had never reached 3 provinces -> still NOT force-capitulated
            Assert.AreEqual(FactionType.Guilds, session.GetPlayer(GuildPlayer).Faction);

            // Now Guilds grow to 3 provinces (1 -> 3), then Militants capture one (3 -> 2): Guilds DO capitulate!
            session.EndTurn(); // Guilds
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(0));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(0));
            session.EndTurn(); // Militants
            session.EndTurn(); // Guilds (fresh AP)
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(0, 1, session.GetMovableUnitIds(0))));
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(1, MilitantPlayer));
            session.EndTurn(); // Militants
            session.EndTurn(); // Guilds (fresh units)
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, session.GetMovableUnitIds(1))));
            Assert.AreEqual(GuildPlayer, session.Provinces[0].OwnerId);
            Assert.AreEqual(GuildPlayer, session.Provinces[1].OwnerId);
            Assert.AreEqual(GuildPlayer, session.Provinces[2].OwnerId);

            session.EndTurn(); // Militants
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(3));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(3));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(3));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(3));
            session.EndTurn(); // Guilds
            session.EndTurn(); // Militants (fresh AP)
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(3, 2, session.GetMovableUnitIds(3))));
            Assert.AreEqual(FactionType.Guerrillas, session.GetPlayer(GuildPlayer).Faction);
        }

        [Test]
        public void RunCaravan_ReassignsWhenDestinationTradingPostIsLost_AndSumsTraversedPathProfits()
        {
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P0", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance> { new(1, GuildPlayer, FactionType.Guilds, UnitType.Trader, 1, 1) },
                    tradingPostOwnerId: GuildPlayer),
                new ProvinceState(1, "P1", false, new[] { 0, 2, 4 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>()),
                new ProvinceState(2, "P2", false, new[] { 1, 3 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>()),
                new ProvinceState(3, "P3_LostDest", false, new[] { 2 }, MilitantPlayer,
                    new List<UnitInstance>(), tradingPostOwnerId: GuildPlayer),
                new ProvinceState(4, "P4_NewDest", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>(), tradingPostOwnerId: GuildPlayer)
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // Start caravan 0 -> 1 -> 2 -> 3 (moves 2 steps to province 2)
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 0, 1, 2, 3 }));
            Assert.AreEqual(1, session.GetUnitsForPlayer(2, GuildPlayer, UnitType.Trader).Count);
            Assert.IsTrue(session.HasAssignedCaravan(2, GuildPlayer));

            // Advance to Turn 6 and have Militants embargo Guilds, destroying Trading Post at 3
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6)
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(GuildPlayer));
            session.EndTurn(); // Guilds

            // Caravan at 2 lost its destination 3 -> needs reassignment, cannot advance
            Assert.IsFalse(session.HasAssignedCaravan(2, GuildPlayer));
            Assert.IsTrue(session.HasCaravanNeedingReassignment(2, GuildPlayer));
            Assert.AreEqual(ActionResult.InvalidCaravanPath, session.AdvanceCaravan(2));

            // Reassign from 2 -> 1 -> 4 (2 more edges; total traversed = 2 prior + 2 new = 4 edges)
            int goldBefore = session.CurrentPlayer.Gold;
            Assert.AreEqual(ActionResult.Ok, session.RunCaravan(new[] { 2, 1, 4 }));
            // Gain: 4 edges * 2G + 1G (post at 0) + 1G (post at 4) = 10G
            Assert.AreEqual(goldBefore + 10, session.CurrentPlayer.Gold);
            Assert.IsFalse(session.HasCaravanNeedingReassignment(4, GuildPlayer));
        }

        [Test]
        public void ForeignTradingPostInRealm_GrantsOneGoldPerTurnToRealmOwner()
        {
            var players = new[]
            {
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M0", false, new[] { 1 }, MilitantPlayer, new List<UnitInstance>(),
                    tradingPostOwnerId: GuildPlayer),
                new ProvinceState(1, "G0", false, new[] { 0 }, ProvinceState.NeutralOwner, new List<UnitInstance>(),
                    tradingPostOwnerId: GuildPlayer)
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // Militants owns 1 province (+1 upkeep) with 1 foreign trading post (+1G) -> +2G total
            session.EndTurn();
            Assert.AreEqual(12, session.GetPlayer(MilitantPlayer).Gold);
        }

        [Test]
        public void FreeReplacementTradingPost_AllowedOutsideCapitals_BlockedByWarEmbargoGuerrillaOrAdjacent()
        {
            const int guerrillaPlayer = 4;
            const int friendlyPlayer = 5;
            var players = new[]
            {
                new PlayerProfile(GuildPlayer, FactionType.Guilds, 0, 0, new List<UnitInstance>()),
                new PlayerProfile(MilitantPlayer, FactionType.Militants, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(ZealotPlayer, FactionType.Zealots, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(guerrillaPlayer, FactionType.Guerrillas, 0, 0, new List<UnitInstance>()),
                new PlayerProfile(friendlyPlayer, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M_Cap", false, new[] { 1 }, MilitantPlayer, new List<UnitInstance>(),
                    tradingPostOwnerId: GuildPlayer),
                new ProvinceState(1, "Friendly1", false, new[] { 0, 2 }, friendlyPlayer,
                    new List<UnitInstance>()),
                new ProvinceState(2, "GuerrillaProv", false, new[] { 1, 3 }, guerrillaPlayer,
                    new List<UnitInstance>()),
                new ProvinceState(3, "Z_NonCap", false, new[] { 2, 4 }, ZealotPlayer, new List<UnitInstance>()),
                new ProvinceState(4, "M_NonCap", false, new[] { 3, 5 }, MilitantPlayer, new List<UnitInstance>()),
                new ProvinceState(5, "Friendly2", false, new[] { 4, 6 }, friendlyPlayer, new List<UnitInstance>()),
                new ProvinceState(6, "NeutralProv", false, new[] { 5 }, ProvinceState.NeutralOwner, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // Advance to Turn 6: Militants declares war on Guilds (confiscating post at 0), Zealots embargoes Guilds
            for (int r = 0; r < 5; r++)
            {
                session.EndTurn(); // Militants
                session.EndTurn(); // Zealots
                session.EndTurn(); // Guerrilla
                session.EndTurn(); // Friendly
                session.EndTurn(); // Guilds
            }
            session.EndTurn(); // Militants (Turn 6)
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(GuildPlayer));
            session.EndTurn(); // Zealots
            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(GuildPlayer));
            session.EndTurn(); // Guerrilla
            session.EndTurn(); // Friendly
            session.EndTurn(); // Guilds (has 0 posts -> PlaceTradingPost)

            Assert.AreEqual(GuildRecoveryMode.PlaceTradingPost, session.PendingGuildRecoveryMode);
            Assert.AreEqual(ActionResult.AlreadyAtWar, session.PlaceTransitionTradingPost(4));
            Assert.AreEqual(ActionResult.TargetEmbargoed, session.PlaceTransitionTradingPost(3));
            Assert.AreEqual(ActionResult.InvalidDiplomacyTarget, session.PlaceTransitionTradingPost(2));
            Assert.AreEqual(ActionResult.NeutralProvince, session.PlaceTransitionTradingPost(6));
            // Friendly non-capital province 1 is valid!
            Assert.AreEqual(ActionResult.Ok, session.PlaceTransitionTradingPost(1));
            // Adjacent province 0 is blocked (both AdjacentTradingPost and AlreadyAtWar; adjacency checked first)
            Assert.AreEqual(ActionResult.AdjacentTradingPost, session.PlaceTransitionTradingPost(0));
        }
    }
}