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
            var sessionOwn = TestSessionFactory.Create(
                new[] { new PlayerProfile(GuildPlayer, FactionType.Guilds, 10, 0, new List<UnitInstance>()) },
                new[]
                {
                    new ProvinceState(0, "Cap", false, System.Array.Empty<int>(), GuildPlayer, new List<UnitInstance>())
                },
                crisisEnabled: false);

            Assert.AreEqual(ActionResult.WrongFaction, sessionOwn.BuyUnit(0));
        }

        [Test]
        public void BuildTradingPost_GrantsFreeTrader_AndEnforcesTraderCap()
        {
            var session = CreateGuildSession(startingGold: 15, province0HasTradingPost: false);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));
            Assert.AreEqual(ActionResult.Ok, session.BuildTradingPost(1));

            Assert.AreEqual(15, session.CurrentPlayer.Gold, "Second trading post is still free.");
            Assert.AreEqual(GuildPlayer, session.Provinces[1].TradingPostOwnerId);
            Assert.AreEqual(2, session.CountPlayerUnitsOfType(GuildPlayer, UnitType.Trader));
            Assert.AreEqual(2, session.CountOwnedTradingPosts(GuildPlayer));

            Assert.AreEqual(ActionResult.Ok, session.BuyTrader(1));
            Assert.AreEqual(13, session.CurrentPlayer.Gold);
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
                new ProvinceState(0, "OtherPost", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>(), tradingPostOwnerId: otherGuild),
                new ProvinceState(1, "Target", false, new[] { 0 }, ProvinceState.NeutralOwner,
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

            var result = session.RunCaravan(new[] { 0, 1, 2, 3 });

            Assert.AreEqual(ActionResult.Ok, result);
            Assert.AreEqual(16, session.CurrentPlayer.Gold);
            Assert.AreEqual(11, session.GetPlayer(MilitantPlayer).Gold);
            Assert.AreEqual(11, session.GetPlayer(ZealotPlayer).Gold);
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
        public void Embargo_BlocksBuyout_AndAllowsRaidingGuildCaravans()
        {
            var session = CreateGuildSession(startingGold: 20);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));
            session.EndTurn();

            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(GuildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.RaidCaravan(1, GuildPlayer));
            Assert.AreEqual(12, session.CurrentPlayer.Gold);
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.Trader).Count);
        }

        [Test]
        public void LevyEscort_TransfersExistingUnitFromSource_AndExpiresAfterFiveTurns()
        {
            var session = CreateGuildSession(startingGold: 10);
            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));

            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(1, MilitantPlayer, 4));
            Assert.AreEqual(6, session.CurrentPlayer.Gold);
            Assert.AreEqual(14, session.GetPlayer(MilitantPlayer).Gold);

            // Levy came at the expense of Militants' existing military unit
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, MilitantPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(ActionResult.NoTargetUnits, session.LevyEscort(1, MilitantPlayer, 4));

            var guildEscorts = session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary);
            Assert.AreEqual(1, guildEscorts.Count);
            Assert.AreEqual(FactionType.Militants, guildEscorts[0].OriginalFaction);
            Assert.AreEqual(5, guildEscorts[0].RemainingLevyTurns);

            // End 4 full rounds (Guilds takes turns 1..4) -> levy still active with 1 turn left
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
            session.EndTurn(); // Militants: buy a second unit in province 1 so one remains after levy
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1));
            session.EndTurn(); // Zealots
            session.EndTurn(); // Guilds

            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));
            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(1, MilitantPlayer, 4));
            session.EndTurn(); // Militants turn (1 unit left in province 1)

            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(GuildPlayer));
            Assert.AreEqual(ActionResult.TraderEscorted, session.RaidCaravan(1, GuildPlayer));
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.Trader).Count);

            // Militants attack and wipe out the 1-unit Guild escort -> Trader is automatically raided
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(1, GuildPlayer));
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(0, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.Trader).Count);
            Assert.AreEqual(13, session.CurrentPlayer.Gold); // 10 - 3 buy + 4 levy + 2 trader raid bounty
        }

        [Test]
        public void EscortedTrader_IsNotRaidedWhenEscortWinsBattle()
        {
            var dice = new ScriptedDiceRoller { AttackerRoll = (0, 0, 0), DefenderRoll = (3, 3, 3) };
            var session = CreateGuildSession(startingGold: 20, dice: dice);
            session.EndTurn(); // Militants: buy 2 more units in province 1 (total 3)
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(1));
            session.EndTurn(); // Zealots
            session.EndTurn(); // Guilds

            session.MoveArmy(new MoveUnitsCommand(0, 1, new[] { 1 }));
            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(1, MilitantPlayer, 4));
            Assert.AreEqual(ActionResult.Ok, session.LevyEscort(1, MilitantPlayer, 4));
            session.EndTurn(); // Militants (1 unit left vs 2 Guild escorts)

            Assert.AreEqual(ActionResult.Ok, session.DeclareEmbargo(GuildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(1, GuildPlayer));
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.RegularMilitary).Count);
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, GuildPlayer, UnitType.Trader).Count);
        }

        [Test]
        public void BuyUnit_GuildsCanRecruitInOwnedProvinceAtHigherPrice()
        {
            var session = CreateGuildSession(startingGold: 20);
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

            Assert.AreEqual(6, session.GetPlayer(GuildPlayer).VictoryPoints);
        }
    }
}