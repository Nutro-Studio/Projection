using System.Collections.Generic;
using Core.Combat;
using Core.Crisis;
using Core.Board;
using Core.Simulation;
using Core.Actions;
using NUnit.Framework;
using Presentation.Hud;

namespace Tests.Editor
{
    [TestFixture]
    public class GameSessionTests
    {
        private const int Attacker = 1;
        private const int Defender = 2;
        private const int AttackerHome = 0;
        private const int NeutralLand = 1;
        private const int DefenderHome = 2;

        private ScriptedDiceRoller _dice;

        [SetUp]
        public void Setup()
        {
            _dice = new ScriptedDiceRoller();
        }

        private GameSession CreateSession(
            bool crisisEnabled = false,
            int attackerVictoryPoints = 0,
            int defenderUnits = 1,
            bool defenderFort = false,
            FactionType defenderFaction = FactionType.Zealots,
            int middleOwner = ProvinceState.NeutralOwner,
            FactionType attackerFaction = FactionType.Militants,
            int defenderGold = GameSession.StartingGold,
            int defenderChurchOwner = ProvinceState.NoChurch,
            bool defenderPresence = false)
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, attackerFaction, GameSession.StartingGold,
                    attackerVictoryPoints, new List<UnitInstance>()),
                new PlayerProfile(Defender, defenderFaction, defenderGold, 0,
                    new List<UnitInstance>())
            };

            var defenders = new List<UnitInstance>(defenderUnits);
            for (int i = 0; i < defenderUnits; i++)
            {
                defenders.Add(new UnitInstance(100 + i, Defender, defenderFaction, UnitType.RegularMilitary, 1, 1));
            }

            var provinces = new[]
            {
                new ProvinceState(AttackerHome, "A", false, new[] { NeutralLand, DefenderHome }, Attacker,
                    new List<UnitInstance> { new(1, Attacker, attackerFaction, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(NeutralLand, "N", false, new[] { AttackerHome, DefenderHome },
                    middleOwner, new List<UnitInstance>()),
                new ProvinceState(DefenderHome, "D", defenderFort, new[] { AttackerHome, NeutralLand }, Defender,
                    defenders, defenderChurchOwner, defenderPresence ? new ReligiousPresenceToken(Defender) : null)
            };

            return TestSessionFactory.Create(
                players,
                provinces,
                crisisEnabled,
                _dice,
                new GameBalanceConfig { DiplomacyDurationTurns = 0 });
        }

        private static ActionResult MoveAllMovable(GameSession session, int from, int to) =>
            session.MoveArmy(new MoveUnitsCommand(from, to, session.GetMovableUnitIds(from)));

        private static ActionResult Move(GameSession session, int from, int to, params int[] unitIds) =>
            session.MoveArmy(new MoveUnitsCommand(from, to, unitIds));

        [Test]
        public void BuyUnit_SpendsThreeGold_AndAddsUnitToProvince()
        {
            var session = CreateSession();

            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(AttackerHome));

            Assert.AreEqual(7, session.CurrentPlayer.Gold);
            Assert.AreEqual(2, session.Provinces[AttackerHome].Units.Count);
        }

        [Test]
        public void BuyUnit_IsRejected_WhenTreasuryCannotPay()
        {
            var session = CreateSession();
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);

            Assert.AreEqual(ActionResult.NotEnoughGold, session.BuyUnit(AttackerHome));
            Assert.AreEqual(1, session.CurrentPlayer.Gold);
        }

        [Test]
        public void BuyUnit_IsRejected_OnForeignProvince()
        {
            var session = CreateSession();

            Assert.AreEqual(ActionResult.NotYourProvince, session.BuyUnit(DefenderHome));
            Assert.AreEqual(GameSession.StartingGold, session.CurrentPlayer.Gold);
        }

        [Test]
        public void MoveArmy_IntoEmptyProvince_TransfersOwnershipWithoutBattle()
        {
            var session = CreateSession();
            int battles = 0;
            session.BattleResolved += _ => battles++;

            Assert.AreEqual(ActionResult.Ok, MoveAllMovable(session, AttackerHome, NeutralLand));

            Assert.AreEqual(0, battles);
            Assert.AreEqual(Attacker, session.Provinces[NeutralLand].OwnerId);
            Assert.AreEqual(1, session.Provinces[NeutralLand].Units.Count);
            Assert.AreEqual(0, session.Provinces[AttackerHome].Units.Count);
        }

        [Test]
        public void OnProvinceStateChanged_ReportsNewGarrison_WhenUnitIsBought()
        {
            var session = CreateSession();
            var changed = new List<ProvinceState>();
            session.OnProvinceStateChanged += changed.Add;

            session.BuyUnit(AttackerHome);

            Assert.AreEqual(1, changed.Count);
            Assert.AreEqual(AttackerHome, changed[0].Id);
            Assert.AreEqual(2, changed[0].Units.Count);
        }

        [Test]
        public void OnProvinceStateChanged_ReportsOriginAndTarget_WhenArmyMoves()
        {
            var session = CreateSession();
            var changed = new List<ProvinceState>();
            session.OnProvinceStateChanged += changed.Add;

            MoveAllMovable(session, AttackerHome, NeutralLand);

            Assert.AreEqual(2, changed.Count);
            Assert.AreEqual(AttackerHome, changed[0].Id);
            Assert.AreEqual(0, changed[0].Units.Count);
            Assert.AreEqual(NeutralLand, changed[1].Id);
            Assert.AreEqual(Attacker, changed[1].OwnerId);
        }

        [Test]
        public void OnProvinceStateChanged_IsNotRaised_WhenCommandIsRejected()
        {
            var session = CreateSession();
            int changes = 0;
            session.OnProvinceStateChanged += _ => changes++;

            session.BuyUnit(DefenderHome);
            Move(session, DefenderHome, NeutralLand, 100);

            Assert.AreEqual(0, changes);
        }

        [Test]
        public void MoveArmy_WithSelectedUnits_LeavesUnselectedGarrisonBehind()
        {
            var session = CreateSession();
            session.BuyUnit(AttackerHome);
            int boughtUnitId = session.Provinces[AttackerHome].Units[1].Id;

            Assert.AreEqual(ActionResult.Ok, Move(session, AttackerHome, NeutralLand, boughtUnitId));

            Assert.AreEqual(1, session.Provinces[AttackerHome].Units.Count);
            Assert.AreEqual(1, session.Provinces[AttackerHome].Units[0].Id);
            Assert.AreEqual(1, session.Provinces[NeutralLand].Units.Count);
            Assert.AreEqual(boughtUnitId, session.Provinces[NeutralLand].Units[0].Id);
            Assert.IsTrue(session.Provinces[NeutralLand].Units[0].HasActed);
            Assert.AreEqual(1, session.CountMovableUnits(AttackerHome));
        }

        [Test]
        public void MoveArmy_IsRejected_WhenSelectedUnitIsNotInOriginProvince()
        {
            var session = CreateSession();

            Assert.AreEqual(ActionResult.InvalidUnitSelection, Move(session, AttackerHome, NeutralLand, 1, 100));

            Assert.AreEqual(1, session.Provinces[AttackerHome].Units.Count);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
            Assert.AreEqual(0, session.Provinces[NeutralLand].Units.Count);
        }

        [Test]
        public void MoveArmy_IsRejected_WhenSelectedUnitIsListedTwice()
        {
            var session = CreateSession();

            Assert.AreEqual(ActionResult.InvalidUnitSelection, Move(session, AttackerHome, NeutralLand, 1, 1));
            Assert.AreEqual(1, session.Provinces[AttackerHome].Units.Count);
        }

        [Test]
        public void MoveArmy_IsRejected_WhenUnitsBelongToAnotherPlayer()
        {
            var session = CreateSession();

            Assert.AreEqual(ActionResult.NoUnits, Move(session, DefenderHome, NeutralLand, 100));
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void MoveArmy_IsRejected_WhenSelectionIsEmpty()
        {
            var session = CreateSession();

            Assert.AreEqual(ActionResult.NoUnitsSelected, Move(session, AttackerHome, NeutralLand));
            Assert.AreEqual(ActionResult.NoUnitsSelected,
                session.MoveArmy(new MoveUnitsCommand(AttackerHome, NeutralLand, null)));
        }

        [Test]
        public void MoveArmy_IsRejected_WhenAnySelectedUnitHasAlreadyMoved()
        {
            var session = CreateSession();
            Move(session, AttackerHome, NeutralLand, 1);
            session.BuyUnit(NeutralLand);
            int freshUnitId = session.Provinces[NeutralLand].Units[1].Id;

            Assert.AreEqual(ActionResult.UnitsAlreadyMoved,
                Move(session, NeutralLand, DefenderHome, 1, freshUnitId));

            Assert.AreEqual(2, session.Provinces[NeutralLand].Units.Count);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void MoveArmy_UnitsCannotMoveTwiceInOneTurn()
        {
            var session = CreateSession();
            MoveAllMovable(session, AttackerHome, NeutralLand);

            Assert.AreEqual(ActionResult.UnitsAlreadyMoved, MoveAllMovable(session, NeutralLand, AttackerHome));
        }

        [Test]
        public void DemoScenario_BuyMoveRollDamage_WipingOutGarrisonCapturesProvince()
        {
            var session = CreateSession();
            CombatReport report = null;
            session.BattleResolved += battle => report = battle;
            _dice.AttackerRoll = (3, 2, 2);
            _dice.DefenderRoll = (1, 1, 1);

            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            Assert.AreEqual((3, 2, 2), report.Result.AttackerRolls);
            Assert.AreEqual((1, 1, 1), report.Result.DefenderRolls);
            Assert.AreEqual(1, report.DefenderCasualties);
            Assert.AreEqual(1, report.AttackerCasualties);
            Assert.IsTrue(report.ProvinceCaptured, "All defenders were eliminated while an attacker survived.");
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
            Assert.AreEqual(0, session.Provinces[AttackerHome].Units.Count);
        }

        [Test]
        public void InitiateBattle_WinningBattle_CapturesProvinceAndRetreatsSurvivors()
        {
            var session = CreateSession(defenderUnits: 5, middleOwner: Defender);
            _dice.AttackerRoll = (2, 1, 1);
            _dice.DefenderRoll = (1, 1, 1);
            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);
            CombatReport report = null;
            session.BattleResolved += battle => report = battle;

            session.EndTurn();
            session.EndTurn();
            MoveAllMovable(session, AttackerHome, DefenderHome);
            session.EndTurn();
            session.EndTurn();

            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            Assert.AreEqual(4, report.DefenderCasualties);
            Assert.AreEqual(3, report.AttackerCasualties);
            Assert.IsTrue(report.ProvinceCaptured);
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
            Assert.AreEqual(1, session.Provinces[NeutralLand].Units.Count);
        }

        [Test]
        public void InitiateBattle_WinningBattle_DefendersWithNoRetreatAreLost()
        {
            var session = CreateSession(defenderUnits: 5);
            _dice.AttackerRoll = (2, 1, 1);
            _dice.DefenderRoll = (1, 1, 1);
            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);

            session.EndTurn();
            session.EndTurn();
            MoveAllMovable(session, AttackerHome, DefenderHome);
            session.EndTurn();
            session.EndTurn();

            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(0, session.Provinces[NeutralLand].Units.Count);
        }

        [Test]
        public void InitiateBattle_FortifiedMilitantDefender_AbsorbsHit_AndHoldsProvince()
        {
            var session = CreateSession(defenderFort: true, defenderFaction: FactionType.Militants);
            _dice.AttackerRoll = (2, 2, 2);
            _dice.DefenderRoll = (1, 1, 1);
            CombatReport report = null;
            session.BattleResolved += battle => report = battle;

            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            Assert.AreEqual(0, report.DefenderCasualties);
            Assert.AreEqual(1, report.AttackerCasualties);
            Assert.IsFalse(report.ProvinceCaptured);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units[0].CurrentHp);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void EndTurn_PaysRevenueAndVictoryPoints_ThenPassesTurn()
        {
            var session = CreateSession();

            session.EndTurn();

            Assert.AreEqual(Defender, session.CurrentPlayer.PlayerId);
            Assert.AreEqual(GameSession.StartingGold + 1, session.GetPlayer(Attacker).Gold);
            Assert.AreEqual(0, session.GetPlayer(Attacker).VictoryPoints);
            Assert.AreEqual(1, session.TurnNumber);

            session.EndTurn();

            Assert.AreEqual(Attacker, session.CurrentPlayer.PlayerId);
            Assert.AreEqual(2, session.TurnNumber);
        }

        [Test]
        public void MilitantScoring_AwardsPerThreeProvinces_FortBuild_Capture_AndCrushedRebellion()
        {
            var session = CreateSession(middleOwner: Attacker);
            _dice.AttackerRoll = (3, 2, 2);
            _dice.DefenderRoll = (1, 1, 1);

            session.DeclareWar(Defender);
            // 1. Build Fort (+1 VP, 1 AP)
            Assert.AreEqual(ActionResult.Ok, session.BuildFort(AttackerHome));
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);
            Assert.AreEqual(GameSession.StartingGold - GameSession.FortCost,
                session.CurrentPlayer.Gold);

            // 2. Recruit 1 unit (2 total at AttackerHome) and move both into DefenderHome (2 AP)
            session.BuyUnit(AttackerHome);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            session.EndTurn();
            session.EndTurn();

            // 3. Capture DefenderHome -> 3 controlled provinces + 2 VP for capture
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));
            Assert.AreEqual(4, session.GetPlayer(Attacker).VictoryPoints);

            // 4. EndTurn with 3 controlled provinces -> +1 VP (3 / 3 = 1)
            session.EndTurn();
            Assert.AreEqual(5, session.GetPlayer(Attacker).VictoryPoints);
        }

        [Test]
        public void MilitantScoring_CrushingOpenRebellion_AwardsTwoVp()
        {
            var session = CreateSession(defenderFaction: FactionType.Guerrillas);
            session.EndTurn();
            session.PlaceRebellionCell(DefenderHome);
            session.InciteRebellion(DefenderHome);
            session.EndTurn();

            MoveAllMovable(session, AttackerHome, DefenderHome);
            Assert.AreEqual(ActionResult.Ok, session.MartialLaw(DefenderHome));
            Assert.AreEqual(2, session.GetPlayer(Attacker).VictoryPoints);
        }

        [Test]
        public void ZealotScoring_AwardsChurchConstruction_AndUpkeepPresenceTokens()
        {
            var session = CreateZealotSession();
            session.BuyMissionary(AttackerHome);
            session.Consecrate(AttackerHome);
            Assert.AreEqual(ActionResult.Ok, session.BuildChurch(AttackerHome));
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);

            session.EndTurn();

            // 1 VP (own-realm Church) + floor(1 / 3) = 1 VP
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);
        }

        [Test]
        public void GuerrillaScoring_AwardsActiveRebellionProvinces_AndDefendingRebellionZone()
        {
            var session = CreateSession(attackerFaction: FactionType.Militants,
                defenderFaction: FactionType.Guerrillas);
            session.EndTurn();
            session.PlaceRebellionCell(DefenderHome);
            session.InciteRebellion(DefenderHome);
            session.PlaceRebellionCell(AttackerHome); // Undercover cell must not award upkeep VP
            session.EndTurn();

            // Guerrillas earned +1 VP on InciteRebellion + 1 VP at turn end = 2 VP
            Assert.AreEqual(2, session.GetPlayer(Defender).VictoryPoints);

            // Militants attack DefenderHome and lose -> Guerrillas earn +2 VP for defending rebellion zone
            _dice.AttackerRoll = (1, 1, 1);
            _dice.DefenderRoll = (3, 3, 3);
            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));
            Assert.AreEqual(4, session.GetPlayer(Defender).VictoryPoints);
        }
        
        [Test]
        public void Inquisition_PurgesReligiousPresenceToken_AndEnemyMissionaries()
        {
            var session = CreateSession(defenderUnits: 0, defenderChurchOwner: Defender, defenderPresence: true);
            session.EndTurn();
            session.BuyMissionary(DefenderHome);
            session.EndTurn();

            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);

            Assert.AreEqual(ActionResult.Ok, session.Inquisition(DefenderHome));

            Assert.IsFalse(session.Provinces[DefenderHome].HasChurch);
            Assert.IsNull(session.Provinces[DefenderHome].PresenceToken);
        }

        [Test]
        public void EndTurn_WithCrisisEnabled_ConvertsPlayerToGuerrillasWhilePreservingOriginalFaction()
        {
            var session = CreateSession(crisisEnabled: true, attackerVictoryPoints: 10);

            session.EndTurn();

            var player = session.GetPlayer(Attacker);
            Assert.AreEqual(FactionType.Guerrillas, player.Faction);
            Assert.AreEqual(0, player.Gold);
            Assert.AreEqual(8, player.VictoryPoints);
            Assert.AreEqual(Attacker, session.Provinces[AttackerHome].Units[0].OwnerPlayerId);
            Assert.AreEqual(FactionType.Militants, session.Provinces[AttackerHome].Units[0].OriginalFaction);
        }

        [Test]
        public void EndTurn_WithCrisisDisabled_KeepsFactionOnSmallMap()
        {
            var session = CreateSession(crisisEnabled: false);

            session.EndTurn();

            Assert.AreEqual(FactionType.Militants, session.GetPlayer(Attacker).Faction);
        }

        [Test]
        public void EndTurn_ReachingFiftyVictoryPoints_EndsGame()
        {
            var session = CreateSession(attackerVictoryPoints: 49, middleOwner: Attacker);
            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            _dice.AttackerRoll = (3, 2, 2);
            _dice.DefenderRoll = (1, 1, 1);
            session.InitiateBattle(DefenderHome, Defender);

            // 49 starting VP + 2 VP capture = 51 VP >= 50 threshold
            Assert.IsTrue(session.IsGameOver);
            Assert.AreEqual(ActionResult.GameOver, session.BuyUnit(AttackerHome));
            Assert.AreEqual(ActionResult.GameOver, session.EndTurn());
        }

        [Test]
        public void Interaction_SelectBeginMoveClickTarget_MovesArmyAndFollowsSelection()
        {
            var session = CreateSession();
            var interaction = new HudInteraction(session);

            interaction.ClickProvince(AttackerHome);
            interaction.BeginMove();

            Assert.IsTrue(interaction.IsTargetingMove);
            Assert.IsTrue(interaction.IsValidMoveTarget(NeutralLand));
            Assert.IsFalse(interaction.IsValidMoveTarget(AttackerHome));

            interaction.ClickProvince(NeutralLand);

            Assert.IsFalse(interaction.IsTargetingMove);
            Assert.AreEqual(NeutralLand, interaction.SelectedProvinceId);
            Assert.AreEqual(Attacker, session.Provinces[NeutralLand].OwnerId);
        }

        [Test]
        public void Interaction_UnitsToMove_DefaultsToAllMovableUnits()
        {
            var session = CreateSession();
            var interaction = new HudInteraction(session);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);

            interaction.ClickProvince(AttackerHome);

            Assert.AreEqual(3, interaction.MovableUnitCount);
            Assert.AreEqual(3, interaction.UnitsToMove);
        }

        [Test]
        public void Interaction_MovingFewerUnits_SplitsArmyAndLeavesGarrison()
        {
            var session = CreateSession();
            var interaction = new HudInteraction(session);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);

            interaction.ClickProvince(AttackerHome);
            interaction.DecreaseUnitsToMove();
            interaction.BeginMove();
            interaction.ClickProvince(NeutralLand);

            Assert.AreEqual(ActionResult.Ok, interaction.LastResult);
            Assert.AreEqual(1, session.Provinces[AttackerHome].Units.Count);
            Assert.AreEqual(2, session.Provinces[NeutralLand].Units.Count);
        }

        [Test]
        public void Interaction_UnitsToMove_StaysBetweenOneAndMovableCount()
        {
            var session = CreateSession();
            var interaction = new HudInteraction(session);
            session.BuyUnit(AttackerHome);
            interaction.ClickProvince(AttackerHome);

            interaction.IncreaseUnitsToMove();
            Assert.AreEqual(2, interaction.UnitsToMove);

            interaction.DecreaseUnitsToMove();
            interaction.DecreaseUnitsToMove();
            Assert.AreEqual(1, interaction.UnitsToMove);
        }

        [Test]
        public void Interaction_SelectingAnotherProvince_ResetsUnitsToMove()
        {
            var session = CreateSession();
            var interaction = new HudInteraction(session);
            session.BuyUnit(AttackerHome);
            interaction.ClickProvince(AttackerHome);
            interaction.DecreaseUnitsToMove();

            interaction.ClickProvince(DefenderHome);
            interaction.ClickProvince(AttackerHome);

            Assert.AreEqual(2, interaction.UnitsToMove);
        }

        [Test]
        public void Interaction_BeginMoveOnForeignProvince_ReportsFailureWithoutTargeting()
        {
            var interaction = new HudInteraction(CreateSession());

            interaction.ClickProvince(DefenderHome);
            interaction.BeginMove();

            Assert.IsFalse(interaction.IsTargetingMove);
            Assert.AreEqual(ActionResult.NoUnits, interaction.LastResult);
        }

        [Test]
        public void Interaction_ClickingEmptySpace_ClearsSelectionAndTargeting()
        {
            var interaction = new HudInteraction(CreateSession());
            interaction.ClickProvince(AttackerHome);
            interaction.BeginMove();

            interaction.ClickEmptySpace();

            Assert.AreEqual(HudInteraction.NoSelection, interaction.SelectedProvinceId);
            Assert.IsFalse(interaction.IsTargetingMove);
        }

        [Test]
        public void HudText_BattleSummary_ReportsCapAndOutcome()
        {
            var session = CreateSession();
            CombatReport report = null;
            session.BattleResolved += battle => report = battle;
            _dice.AttackerRoll = (3, 2, 2);
            _dice.DefenderRoll = (1, 1, 1);

            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            session.InitiateBattle(DefenderHome, Defender);

            StringAssert.Contains("(7): 1 hit(s)", HudText.BattleSummary(report));
            StringAssert.Contains("Defender holds D.", HudText.BattleSummary(report));
        }

        /// <summary>
        /// Buys units until one AP is left, then spends it moving the starting unit. The bought units stay at home
        /// and can still move, so only the AP pool blocks further commands.
        /// </summary>
        private static void SpendAllActionPoints(GameSession session)
        {
            for (int i = 1; i < PlayerProfile.BaseActionPoints; i++)
            {
                Assert.AreEqual(ActionResult.Ok, session.BuyUnit(AttackerHome));
            }

            Assert.AreEqual(ActionResult.Ok, Move(session, AttackerHome, NeutralLand, 1));
            Assert.AreEqual(0, session.CurrentPlayer.ActionPoints);
        }

        [Test]
        public void ActionPoints_StartAtBase_AndEachActionSpendsOne()
        {
            var session = CreateSession();
            Assert.AreEqual(PlayerProfile.BaseActionPoints, session.CurrentPlayer.ActionPoints);

            session.BuyUnit(AttackerHome);
            MoveAllMovable(session, AttackerHome, NeutralLand);

            Assert.AreEqual(PlayerProfile.BaseActionPoints - 2, session.CurrentPlayer.ActionPoints);
        }

        [Test]
        public void ActionPoints_InitiatingBattle_SpendsOne()
        {
            var session = CreateSession();
            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);

            session.InitiateBattle(DefenderHome, Defender);

            Assert.AreEqual(PlayerProfile.BaseActionPoints - 3, session.CurrentPlayer.ActionPoints);
        }

        [Test]
        public void ActionPoints_RejectedCommandsDoNotSpendPoints()
        {
            var session = CreateSession();

            session.BuyUnit(DefenderHome);
            Move(session, AttackerHome, DefenderHome);

            Assert.AreEqual(PlayerProfile.BaseActionPoints, session.CurrentPlayer.ActionPoints);
        }

        [Test]
        public void BuyUnit_IsRejected_WhenActionPointsAreDepleted()
        {
            var session = CreateSession();
            SpendAllActionPoints(session);
            int gold = session.CurrentPlayer.Gold;
            int units = session.Provinces[AttackerHome].Units.Count;

            Assert.AreEqual(ActionResult.NoActionPoints, session.BuyUnit(AttackerHome));

            Assert.AreEqual(gold, session.CurrentPlayer.Gold);
            Assert.AreEqual(units, session.Provinces[AttackerHome].Units.Count);
        }

        [Test]
        public void MoveArmy_IsRejected_WhenActionPointsAreDepleted()
        {
            var session = CreateSession();
            SpendAllActionPoints(session);

            Assert.AreEqual(ActionResult.NoActionPoints, session.ValidateMoveOrigin(AttackerHome));
            Assert.AreEqual(ActionResult.NoActionPoints, MoveAllMovable(session, AttackerHome, NeutralLand));

            Assert.AreEqual(1, session.Provinces[NeutralLand].Units.Count);
            Assert.AreEqual(PlayerProfile.BaseActionPoints - 1, session.Provinces[AttackerHome].Units.Count);
        }

        [Test]
        public void EndTurn_IsFree_AndRefillsActionPointsForNextTurn()
        {
            var session = CreateSession();
            SpendAllActionPoints(session);

            Assert.AreEqual(ActionResult.Ok, session.EndTurn());
            Assert.AreEqual(PlayerProfile.BaseActionPoints, session.CurrentPlayer.ActionPoints);
            session.EndTurn();

            Assert.AreEqual(Attacker, session.CurrentPlayer.PlayerId);
            Assert.AreEqual(PlayerProfile.BaseActionPoints, session.CurrentPlayer.ActionPoints);
        }

        private GameSession CreateZealotSession(int defenderUnits = 1, int defenderGold = 10,
            int defenderChurchOwner = ProvinceState.NoChurch) =>
            CreateSession(defenderUnits: defenderUnits, defenderFaction: FactionType.Militants,
                attackerFaction: FactionType.Zealots, defenderGold: defenderGold,
                defenderChurchOwner: defenderChurchOwner);

        [Test]
        public void Zealots_CanRecruitMilitaryUnits_InOwnTerritoryAtHigherCost()
        {
            var session = CreateZealotSession();

            Assert.AreEqual(ActionResult.NotYourProvince, session.BuyUnit(NeutralLand));
            Assert.AreEqual(ActionResult.NotYourProvince, session.BuyUnit(DefenderHome));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(AttackerHome));

            Assert.AreEqual(GameSession.StartingGold - GameSession.ZealotUnitCost, session.CurrentPlayer.Gold);
            Assert.AreEqual(2, session.Provinces[AttackerHome].Units.Count);
            Assert.AreEqual(UnitType.RegularMilitary, session.Provinces[AttackerHome].Units[1].Type);
        }

        [Test]
        public void BuyMissionary_CostsThreeGold_AndIsZealotOnly()
        {
            var session = CreateZealotSession();

            Assert.AreEqual(ActionResult.Ok, session.BuyMissionary(AttackerHome));

            Assert.AreEqual(GameSession.StartingGold - 3, session.CurrentPlayer.Gold);
            Assert.AreEqual(UnitType.Missionary, session.Provinces[AttackerHome].Units[1].Type);
            Assert.AreEqual(FactionType.Zealots, session.Provinces[AttackerHome].Units[1].OriginalFaction);
            Assert.AreEqual(ActionResult.WrongFaction, CreateSession().BuyMissionary(AttackerHome));
        }

        [Test]
        public void BuyTrader_CostsTwoGold_AndIsGuildOnly()
        {
            var session = CreateSession(attackerFaction: FactionType.Guilds);
            var withPost = new ProvinceState(AttackerHome, "A", false, new[] { NeutralLand, DefenderHome }, Attacker,
                new List<UnitInstance>(), tradingPostOwnerId: Attacker);
            session = TestSessionFactory.Create(
                new[]
                {
                    new PlayerProfile(Attacker, FactionType.Guilds, GameSession.StartingGold, 0,
                        new List<UnitInstance>()),
                    new PlayerProfile(Defender, FactionType.Zealots, GameSession.StartingGold, 0,
                        new List<UnitInstance>())
                },
                new[] { withPost, session.Provinces[NeutralLand], session.Provinces[DefenderHome] },
                crisisEnabled: false,
                dice: _dice);

            Assert.AreEqual(ActionResult.Ok, session.BuyTrader(AttackerHome));

            Assert.AreEqual(GameSession.StartingGold - 2, session.CurrentPlayer.Gold);
            Assert.AreEqual(UnitType.Trader, session.Provinces[AttackerHome].Units[0].Type);
            Assert.AreEqual(FactionType.Guilds, session.Provinces[AttackerHome].Units[0].OriginalFaction);
            Assert.AreEqual(ActionResult.WrongFaction, CreateSession().BuyTrader(AttackerHome));
        }

        [Test]
        public void BuildChurch_OwnRealmRequiresNoPresenceAndSpreadsIt_ForeignRequiresPresence()
        {
            var session = CreateZealotSession();

            // Own province: no religious presence required, and building church spreads religious presence.
            Assert.IsFalse(session.Provinces[AttackerHome].HasPresenceOwnedBy(Attacker));
            Assert.AreEqual(ActionResult.Ok, session.BuildChurch(AttackerHome));
            Assert.AreEqual(ActionResult.AlreadyBuilt, session.BuildChurch(AttackerHome));
            Assert.IsTrue(session.Provinces[AttackerHome].HasPresenceOwnedBy(Attacker));
            Assert.AreEqual(Attacker, session.Provinces[AttackerHome].ChurchOwnerId);
            Assert.AreEqual(GameSession.StartingGold - 4, session.CurrentPlayer.Gold);
            Assert.AreEqual(ActionResult.WrongFaction, CreateSession().BuildChurch(AttackerHome));

            // Neutral province: cannot build church or place religious presence token.
            var session2 = CreateZealotSession();
            session2.BuyMissionary(AttackerHome);
            var missionaryId = session2.GetUnitsForPlayer(AttackerHome, Attacker, UnitType.Missionary)[0].Id;
            session2.MoveArmy(new MoveUnitsCommand(AttackerHome, NeutralLand, new[] { missionaryId }));
            Assert.AreEqual(ActionResult.NeutralProvince, session2.Consecrate(NeutralLand));
            Assert.AreEqual(ActionResult.NeutralProvince, session2.BuildChurch(NeutralLand));

            // Foreign province: requires Religious Presence first.
            Assert.AreEqual(ActionResult.NoReligiousPresence, session2.BuildChurch(DefenderHome));
            session2.EndTurn();
            session2.EndTurn();
            session2.MoveArmy(new MoveUnitsCommand(NeutralLand, DefenderHome, new[] { missionaryId }));
            Assert.AreEqual(ActionResult.Ok, session2.Consecrate(DefenderHome));
            Assert.AreEqual(ActionResult.Ok, session2.BuildChurch(DefenderHome));
            Assert.AreEqual(Attacker, session2.Provinces[DefenderHome].ChurchOwnerId);
        }

        [Test]
        public void Consecrate_NeedsMissionary_AndPlacesOnePresenceToken()
        {
            var session = CreateZealotSession();
            Assert.AreEqual(ActionResult.NoMissionary, session.Consecrate(AttackerHome));
            session.BuyMissionary(AttackerHome);

            Assert.AreEqual(ActionResult.Ok, session.Consecrate(AttackerHome));
            Assert.AreEqual(ActionResult.AlreadyBuilt, session.Consecrate(AttackerHome));

            Assert.AreEqual(Attacker, session.Provinces[AttackerHome].PresenceToken.OwnerId);
            Assert.AreEqual(PlayerProfile.BaseActionPoints - 2, session.CurrentPlayer.ActionPoints);
        }

        [Test]
        public void MoveArmy_MissionaryOnlyGarrison_CoexistsWithoutBattle()
        {
            var session = CreateSession();
            int battles = 0;
            session.BattleResolved += _ => battles++;
            session.EndTurn();
            Move(session, DefenderHome, NeutralLand, 100);
            session.BuyMissionary(DefenderHome);
            session.EndTurn();

            session.DeclareWar(Defender);
            Assert.AreEqual(ActionResult.Ok, MoveAllMovable(session, AttackerHome, DefenderHome));

            Assert.AreEqual(0, battles);
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId,
                "Attacker military (1 strength) takes hegemony over Missionary-only garrison (0 strength).");
            Assert.AreEqual(2, session.Provinces[DefenderHome].Units.Count,
                "Missionary remains co-existing in the province.");
        }

        [Test]
        public void InitiateBattle_DefendingMissionaries_DoNotFightOrRaiseHitCap()
        {
            var session = CreateSession(middleOwner: Defender);
            CombatReport report = null;
            session.BattleResolved += battle => report = battle;
            session.EndTurn();
            session.BuyMissionary(DefenderHome);
            session.BuyMissionary(DefenderHome);
            session.EndTurn();
            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (1, 1, 1);

            session.EndTurn();
            session.EndTurn();
            MoveAllMovable(session, AttackerHome, DefenderHome);
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            Assert.AreEqual(1, report.DefenderCount);
            Assert.AreEqual(1, report.DefenderCasualties);
            Assert.AreEqual(1, report.AttackerCasualties, "Only the one soldier sets the defender's hit cap.");
            Assert.IsTrue(report.ProvinceCaptured);
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(4, session.Provinces[DefenderHome].Units.Count,
                "2 surviving attackers + 2 non-combatant missionaries co-exist.");
        }

        [Test]
        public void MoveArmy_MissionariesCanEnterHostileAndNeutralProvincesFreely()
        {
            var session = CreateZealotSession();
            session.BuyMissionary(AttackerHome);
            int missionaryId = session.Provinces[AttackerHome].Units[1].Id;

            Assert.AreEqual(ActionResult.Ok, Move(session, AttackerHome, DefenderHome, missionaryId));
            Assert.AreEqual(Defender, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(2, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void DivineConversion_ConvertsInPlaceCappedAtMissionariesPlusOne_WithNoCasualties()
        {
            var session = CreateZealotSession(defenderUnits: 4);
            session.BuyMissionary(AttackerHome);
            session.BuyMissionary(AttackerHome);
            var missionaryIds = new[]
            {
                session.Provinces[AttackerHome].Units[1].Id,
                session.Provinces[AttackerHome].Units[2].Id
            };
            session.MoveArmy(new MoveUnitsCommand(AttackerHome, DefenderHome, missionaryIds));
            session.EndTurn();
            session.EndTurn();

            // Roll differential = 9 - 0 = 9, capped at (2 missionaries + 1) = 3 converts
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            Assert.AreEqual(ActionResult.Ok, session.DivineConversion(DefenderHome, missionaryCount: 2));

            var zealotMilitary = session.GetUnitsForPlayer(DefenderHome, Attacker, UnitType.RegularMilitary);
            var zealotMissionaries = session.GetUnitsForPlayer(DefenderHome, Attacker, UnitType.Missionary);
            var defenderMilitary = session.GetUnitsForPlayer(DefenderHome, Defender, UnitType.RegularMilitary);

            Assert.AreEqual(3, zealotMilitary.Count, "2 missionaries + 1 = 3 enemy soldiers converted.");
            Assert.AreEqual(0, zealotMissionaries.Count, "Both chosen missionaries are expended.");
            Assert.AreEqual(1, defenderMilitary.Count, "1 defender remains; zero casualties inflicted.");
            Assert.AreEqual(FactionType.Militants, zealotMilitary[0].OriginalFaction);
            Assert.IsTrue(zealotMilitary[0].HasActed);
        }

        [Test]
        public void DivineConversion_SingleMissionary_CapsAtTwo_AndRejectsOversizedSelection()
        {
            var session = CreateZealotSession(defenderUnits: 4);
            session.BuyMissionary(AttackerHome);
            int missionaryId = session.Provinces[AttackerHome].Units[1].Id;
            Move(session, AttackerHome, DefenderHome, missionaryId);
            session.EndTurn();
            session.EndTurn();

            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            Assert.AreEqual(ActionResult.InvalidUnitSelection,
                session.DivineConversion(DefenderHome, missionaryCount: 2));
            Assert.AreEqual(ActionResult.Ok, session.DivineConversion(DefenderHome, missionaryCount: 1));

            Assert.AreEqual(2, session.GetUnitsForPlayer(DefenderHome, Attacker, UnitType.RegularMilitary).Count);
            Assert.AreEqual(2, session.GetUnitsForPlayer(DefenderHome, Defender, UnitType.RegularMilitary).Count);
        }

        [Test]
        public void DivineConversion_LostOrTiedContest_ExpendsMissionaryWithZeroConverts()
        {
            var session = CreateZealotSession(defenderUnits: 2);
            session.BuyMissionary(AttackerHome);
            int missionaryId = session.Provinces[AttackerHome].Units[1].Id;
            Move(session, AttackerHome, DefenderHome, missionaryId);
            session.EndTurn();
            session.EndTurn();

            _dice.AttackerRoll = (1, 1, 1);
            _dice.DefenderRoll = (1, 1, 1);

            Assert.AreEqual(ActionResult.Ok, session.DivineConversion(DefenderHome));

            Assert.AreEqual(0, session.GetUnitsForPlayer(DefenderHome, Attacker).Count);
            Assert.AreEqual(2, session.GetUnitsForPlayer(DefenderHome, Defender).Count);
            Assert.AreEqual(ActionResult.NoMissionary, session.DivineConversion(DefenderHome));
        }

        [Test]
        public void DivineConversion_DefenderRollsHigher_ConverterTakesHigherRoll()
        {
            var session = CreateZealotSession(defenderUnits: 3);
            session.BuyMissionary(AttackerHome);
            int missionaryId = session.Provinces[AttackerHome].Units[1].Id;
            Move(session, AttackerHome, DefenderHome, missionaryId);
            session.EndTurn();
            session.EndTurn();

            // Zealot rolls 1, Defender rolls 6 -> Zealot takes 6, Defender takes 1 (diff = 5, capped at 2)
            _dice.AttackerRoll = (1, 0, 0);
            _dice.DefenderRoll = (2, 2, 2);

            ConversionReport captured = null;
            session.ConversionResolved += r => captured = r;

            Assert.AreEqual(ActionResult.Ok, session.DivineConversion(DefenderHome, missionaryCount: 1));
            Assert.IsNotNull(captured);
            Assert.AreEqual(1, captured.ZealotRawSum);
            Assert.AreEqual(6, captured.DefenderRawSum);
            Assert.AreEqual(6, captured.ZealotAssignedRoll);
            Assert.AreEqual(1, captured.DefenderAssignedRoll);
            Assert.AreEqual(2, captured.ConvertedCount);
            Assert.AreEqual(2, session.GetUnitsForPlayer(DefenderHome, Attacker, UnitType.RegularMilitary).Count);
            Assert.AreEqual(1, session.GetUnitsForPlayer(DefenderHome, Defender, UnitType.RegularMilitary).Count);
        }

        [Test]
        public void ChurchTithe_NonZealotUnitsPayChurchOwnerDuringUpkeep()
        {
            var session = CreateZealotSession(defenderUnits: 3, defenderChurchOwner: Attacker);

            session.EndTurn();
            session.EndTurn();

            // 3 units -> ceil(3 / 2) = 2G tithe
            Assert.AreEqual(GameSession.StartingGold - 2 + 1, session.GetPlayer(Defender).Gold);
            Assert.AreEqual(GameSession.StartingGold + 1 + 2, session.GetPlayer(Attacker).Gold);
            Assert.AreEqual(3, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void ChurchTithe_UnitsTheTreasuryCannotCover_AreDisbanded()
        {
            var session = CreateZealotSession(defenderUnits: 3, defenderGold: 1, defenderChurchOwner: Attacker);

            session.EndTurn();
            session.EndTurn();

            // 1G pays for units 1 & 2 (ceil(2/2)=1G); unit 3 cannot be covered and is disbanded
            Assert.AreEqual(1, session.GetPlayer(Defender).Gold);
            Assert.AreEqual(2, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void Sanctuary_ChurchDoublesRebellionCellCost()
        {
            var session = CreateZealotSession(defenderChurchOwner: Attacker);

            Assert.AreEqual(4, session.GetRebellionCellCost(DefenderHome));
            Assert.AreEqual(2, session.GetRebellionCellCost(NeutralLand));
        }

        [Test]
        public void PlaceRebellionCell_CostsTwoGold_OrFourInChurchProvince()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas, defenderChurchOwner: Defender);

            Assert.AreEqual(ActionResult.NeutralProvince, session.PlaceRebellionCell(NeutralLand));
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(AttackerHome));
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(DefenderHome));
            Assert.AreEqual(ActionResult.AlreadyBuilt, session.PlaceRebellionCell(DefenderHome));

            Assert.AreEqual(GameSession.StartingGold - 2 - 4, session.CurrentPlayer.Gold);
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].RebellionCell.OwnerId);
            Assert.IsFalse(session.Provinces[DefenderHome].RebellionCell.IsOpenRebellion);
            Assert.AreEqual(ActionResult.WrongFaction, CreateSession().PlaceRebellionCell(DefenderHome));
        }

        [Test]
        public void InciteRebellion_OpensOwnUndercoverCell()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas);
            Assert.AreEqual(ActionResult.NoRebellionCell, session.InciteRebellion(DefenderHome));
            session.PlaceRebellionCell(DefenderHome);

            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(DefenderHome));
            Assert.AreEqual(ActionResult.AlreadyBuilt, session.InciteRebellion(DefenderHome));

            Assert.IsTrue(session.Provinces[DefenderHome].RebellionCell.IsOpenRebellion);
        }

        [Test]
        public void MartialLaw_PurgesOpenRebellionInOccupiedProvince()
        {
            var session = CreateSession(defenderFaction: FactionType.Guerrillas);
            Assert.AreEqual(ActionResult.NothingToPurge, session.MartialLaw(AttackerHome));
            session.EndTurn();
            session.PlaceRebellionCell(DefenderHome);
            session.InciteRebellion(DefenderHome);
            session.EndTurn();

            MoveAllMovable(session, AttackerHome, DefenderHome);
            Assert.AreEqual(ActionResult.Ok, session.MartialLaw(DefenderHome));

            Assert.IsNull(session.Provinces[DefenderHome].RebellionCell);
            Assert.AreEqual(PlayerProfile.BaseActionPoints - 2, session.CurrentPlayer.ActionPoints);
        }

        [Test]
        public void MartialLaw_IsRejected_WithoutOccupyingMilitaryOrForOtherFactions()
        {
            var session = CreateSession();
            MoveAllMovable(session, AttackerHome, NeutralLand);

            Assert.AreEqual(ActionResult.NoMilitaryUnits, session.MartialLaw(AttackerHome));
            Assert.AreEqual(ActionResult.WrongFaction,
                CreateSession(attackerFaction: FactionType.Guerrillas).MartialLaw(AttackerHome));
        }

        [Test]
        public void Inquisition_RemovesEnemyChurch_AndTargetsSpecificPlayerWhenMultiplePresent()
        {
            const int zealot2 = 3;
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Zealots, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(zealot2, FactionType.Zealots, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "Target", true, new[] { 1 }, Attacker,
                    new List<UnitInstance> { new(1, Attacker, FactionType.Militants, UnitType.RegularMilitary, 1, 1) },
                    churchOwnerIds: new[] { Defender, zealot2 },
                    presenceTokens: new[] { new ReligiousPresenceToken(Defender), new ReligiousPresenceToken(zealot2) },
                    rebellionCells: System.Array.Empty<RebellionCell>(),
                    tradingPostOwnerIds: System.Array.Empty<int>()),
                new ProvinceState(1, "Other", false, new[] { 0 }, Defender, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: _dice);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            // Must specify which player to target when multiple churches are present.
            Assert.AreEqual(ActionResult.InvalidBattleTarget, session.Inquisition(0));
            Assert.AreEqual(ActionResult.Ok, session.Inquisition(0, Defender));
            Assert.IsFalse(session.Provinces[0].HasChurchOwnedBy(Defender));
            Assert.IsFalse(session.Provinces[0].HasPresenceOwnedBy(Defender));
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);
            Assert.IsTrue(session.Provinces[0].HasChurchOwnedBy(zealot2));
            Assert.IsTrue(session.Provinces[0].HasPresenceOwnedBy(zealot2));

            // CleanseProvince cannot target zealot2 while zealot2's church is still standing.
            Assert.AreEqual(ActionResult.NothingToPurge, session.CleanseProvince(0));
        }

        [Test]
        public void CleanseProvince_RemovesPresenceOnlyWhenNoChurch_AndAwardsNoVp()
        {
            var session = CreateSession(defenderUnits: 0, defenderChurchOwner: ProvinceState.NoChurch, defenderPresence: true);
            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);

            Assert.AreEqual(ActionResult.Ok, session.CleanseProvince(DefenderHome));
            Assert.IsNull(session.Provinces[DefenderHome].PresenceToken);
            Assert.AreEqual(0, session.GetPlayer(Attacker).VictoryPoints);
            Assert.AreEqual(ActionResult.NothingToPurge, session.CleanseProvince(DefenderHome));
        }

        [Test]
        public void MartialLaw_CannotTargetUndercoverCell()
        {
            var session = CreateSession(defenderFaction: FactionType.Guerrillas);
            session.EndTurn();
            session.PlaceRebellionCell(AttackerHome);
            session.EndTurn();

            Assert.AreEqual(ActionResult.NothingToPurge, session.MartialLaw(AttackerHome));
            Assert.IsNotNull(session.Provinces[AttackerHome].RebellionCell);
        }

        [Test]
        public void CapturedChurch_TaxesOccupier_AndFortifiedChurchCannotBeDismantled()
        {
            var session = CreateSession(defenderUnits: 0, defenderFort: true, defenderChurchOwner: Defender,
                defenderPresence: true);
            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            session.EndTurn();
            session.EndTurn();

            Assert.AreEqual(GameSession.StartingGold - 6 + 2 - 2, session.CurrentPlayer.Gold,
                "6G spent recruiting, two provinces of revenue (+2G), three units of tithe ceil(3/2)=2G (-2G).");
            // Presence cannot be cleansed while church remains.
            Assert.AreEqual(ActionResult.NothingToPurge, session.CleanseProvince(DefenderHome));
            Assert.IsTrue(session.Provinces[DefenderHome].HasChurch);
            Assert.IsNotNull(session.Provinces[DefenderHome].PresenceToken);

            // Inquisition removes both the church and the religious presence, and scores +1 VP.
            Assert.AreEqual(ActionResult.Ok, session.Inquisition(DefenderHome));
            Assert.IsFalse(session.Provinces[DefenderHome].HasChurch);
            Assert.IsNull(session.Provinces[DefenderHome].PresenceToken);
            // 0 VP (2 provinces / 3 at turn end) + 1 VP (Inquisition) = 1 VP
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);
        }

        [Test]
        public void GuerrillaActions_AreRejected_WhenActionPointsAreDepleted()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas);
            session.PlaceRebellionCell(AttackerHome);
            session.InciteRebellion(AttackerHome);
            session.PlaceRebellionCell(DefenderHome);
            session.InciteRebellion(DefenderHome);

            Assert.AreEqual(ActionResult.NoActionPoints, session.BuyUnit(DefenderHome));
        }

        [Test]
        public void ChurchTithe_GuerrillasAreExempt()
        {
            var session = CreateSession(defenderUnits: 2, defenderFaction: FactionType.Guerrillas,
                attackerFaction: FactionType.Zealots, defenderChurchOwner: Attacker);

            session.EndTurn();

            Assert.AreEqual(GameSession.StartingGold, session.CurrentPlayer.Gold);
            Assert.AreEqual(2, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void MoveArmy_IntoOccupiedProvince_CoexistsWithoutAutomaticBattle()
        {
            var session = CreateSession();
            int battles = 0;
            session.BattleResolved += _ => battles++;

            session.DeclareWar(Defender);
            Assert.AreEqual(ActionResult.Ok, MoveAllMovable(session, AttackerHome, DefenderHome));

            Assert.AreEqual(0, battles);
            Assert.AreEqual(2, session.Provinces[DefenderHome].Units.Count);
            Assert.AreEqual(ProvinceState.NeutralOwner, session.Provinces[DefenderHome].OwnerId,
                "Equal strength (1 vs 1) results in a tie and neutral/contested hegemony.");
        }

        [Test]
        public void ProvinceHegemony_StrictMajorityOfStrengthPoints_DeterminesOwnership()
        {
            var session =
                CreateSession(defenderUnits: 1, defenderFort: true); // Defender strength = 1 unit + 1 fort = 2
            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            session.BuyUnit(AttackerHome); // Attacker now has 3 units
            session.EndTurn();
            session.EndTurn();

            // Move 2 units into DefenderHome (2 vs 2 strength -> tie -> NeutralOwner)
            var twoUnits = new[] { 1, session.Provinces[AttackerHome].Units[1].Id };
            Assert.AreEqual(ActionResult.Ok,
                session.MoveArmy(new MoveUnitsCommand(AttackerHome, DefenderHome, twoUnits)));
            Assert.AreEqual(ProvinceState.NeutralOwner, session.Provinces[DefenderHome].OwnerId);

            // Move 3rd unit into DefenderHome (3 vs 1 strength since fort is no longer Defender-owned -> Attacker takes hegemony)
            int thirdUnitId = session.Provinces[AttackerHome].Units[0].Id;
            Assert.AreEqual(ActionResult.Ok, Move(session, AttackerHome, DefenderHome, thirdUnitId));
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(4, session.Provinces[DefenderHome].Units.Count,
                "Defender unit still co-exists in the province.");
        }

        [Test]
        public void InitiateBattle_ResolvesCombatBetweenCoexistingForces_AndSpendsActionPoint()
        {
            var session = CreateSession();
            CombatReport report = null;
            session.BattleResolved += battle => report = battle;
            _dice.AttackerRoll = (3, 2, 2);
            _dice.DefenderRoll = (1, 1, 1);

            session.DeclareWar(Defender);
            session.BuyUnit(AttackerHome);
            MoveAllMovable(session, AttackerHome, DefenderHome);

            Assert.IsNull(report, "Moving into DefenderHome must not trigger battle automatically.");
            Assert.AreEqual(PlayerProfile.BaseActionPoints - 3, session.CurrentPlayer.ActionPoints);

            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            Assert.IsNotNull(report);
            Assert.AreEqual(PlayerProfile.BaseActionPoints - 4, session.CurrentPlayer.ActionPoints);
            Assert.AreEqual(1, report.DefenderCasualties);
            Assert.AreEqual(1, report.AttackerCasualties);
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(1, session.Provinces[DefenderHome].Units.Count);
        }

        [Test]
        public void InitiateBattle_IsRejected_WhenTargetOrAttackerMilitaryMissing()
        {
            var session = CreateSession();
            session.DeclareWar(Defender);

            // Attacker has no units in DefenderHome yet
            Assert.AreEqual(ActionResult.NoMilitaryUnits, session.InitiateBattle(DefenderHome, Defender));

            // Move to NeutralLand where Defender has no units
            MoveAllMovable(session, AttackerHome, NeutralLand);
            Assert.AreEqual(ActionResult.NoTargetUnits, session.InitiateBattle(NeutralLand, Defender));
            Assert.AreEqual(ActionResult.InvalidBattleTarget, session.InitiateBattle(NeutralLand, Attacker));
        }

        [Test]
        public void Guerrillas_GainControlOnlyAfterIncitingRebellion()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas, defenderUnits: 1);
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(AttackerHome));
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(AttackerHome));
            MoveAllMovable(session, AttackerHome, DefenderHome);

            // Guerrillas outnumber Defender 2 to 1 in DefenderHome, but have not incited rebellion yet.
            Assert.AreEqual(Defender, session.Provinces[DefenderHome].OwnerId);

            // Even after moving into NeutralLand, Guerrillas cannot gain control without open rebellion.
            session.EndTurn();
            session.EndTurn();
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(AttackerHome));
            MoveAllMovable(session, AttackerHome, NeutralLand);
            Assert.AreEqual(ProvinceState.NeutralOwner, session.Provinces[NeutralLand].OwnerId);

            // Place cell and incite rebellion in DefenderHome -> Guerrillas gain control.
            session.EndTurn();
            session.EndTurn();
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(DefenderHome));
            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(DefenderHome));
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
        }

        [Test]
        public void Guerrillas_CannotPlaceCellOrInciteInNeutralProvince_ButCanMoveFightAndRaidThere()
        {
            const int guildPlayer = 3;
            const int neutralTiePlayer = 4;
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Guerrillas, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(guildPlayer, FactionType.Guilds, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(neutralTiePlayer, FactionType.Zealots, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "North", false, new[] { 1 }, Defender,
                    new List<UnitInstance> { new(1, Defender, FactionType.Militants, UnitType.RegularMilitary, 1, 1) },
                    rebellionCell: new RebellionCell(Attacker, false)),
                new ProvinceState(1, "Mid", false, new[] { 0, 2 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>
                    {
                        new(2, Attacker, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(3, Defender, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(5, neutralTiePlayer, FactionType.Zealots, UnitType.RegularMilitary, 1, 1),
                        new(4, guildPlayer, FactionType.Guilds, UnitType.Trader, 1, 1)
                    }),
                new ProvinceState(2, "South", false, new[] { 1 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>(),
                    rebellionCell: new RebellionCell(Attacker, false))
            };

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: _dice);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            Assert.AreEqual(ActionResult.NeutralProvince, session.PlaceRebellionCell(1));
            Assert.AreEqual(ActionResult.NeutralProvince, session.InciteRebellion(2));

            // Can still raid and fight in neutral province 1 without embargo or war.
            Assert.AreEqual(ActionResult.InvalidDiplomacyTarget, session.DeclareEmbargo(guildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.RaidCaravan(1, guildPlayer));
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(1, Defender));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 2, new[] { 2 })));
        }

        [Test]
        public void Guerrillas_CanAttackWithoutRebellionCell_ButCannotBeAttackedOrSeenBeforeInciting()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas, defenderUnits: 1);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);
            MoveAllMovable(session, AttackerHome, DefenderHome);

            // Guerrillas can see and attack Defender even with no rebellion cell.
            CollectionAssert.Contains(session.GetCoexistingEnemyIds(DefenderHome), Defender);
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(DefenderHome, Defender));

            // End turn -> Defender's turn. Move Defender into NeutralLand and Guerrillas into NeutralLand to test coexisting visibility.
            session.EndTurn();
            session.BuyUnit(DefenderHome);
            MoveAllMovable(session, DefenderHome, NeutralLand);
            session.EndTurn();
            MoveAllMovable(session, DefenderHome, NeutralLand);
            session.EndTurn();

            // Defender cannot see or attack Guerrillas in NeutralLand (no rebellion cell).
            CollectionAssert.DoesNotContain(session.GetCoexistingEnemyIds(NeutralLand), Attacker);
            var guerrillaUnit = session.GetUnitsForPlayer(NeutralLand, Attacker, UnitType.RegularMilitary)[0];
            Assert.IsFalse(session.IsUnitVisibleTo(NeutralLand, guerrillaUnit, Defender));
            Assert.AreEqual(ActionResult.NoTargetUnits, session.InitiateBattle(NeutralLand, Attacker));

            // Now place an undercover cell in DefenderHome -> still hidden and unattackable.
            session.EndTurn();
            session.PlaceRebellionCell(DefenderHome);
            session.BuyUnit(DefenderHome);
            session.EndTurn();

            session.BuyUnit(DefenderHome);
            CollectionAssert.DoesNotContain(session.GetCoexistingEnemyIds(DefenderHome), Attacker);
            var undercoverUnit = session.GetUnitsForPlayer(DefenderHome, Attacker, UnitType.RegularMilitary)[0];
            Assert.IsFalse(session.IsUnitVisibleTo(DefenderHome, undercoverUnit, Defender));
            Assert.AreEqual(ActionResult.NoTargetUnits, session.InitiateBattle(DefenderHome, Attacker));
        }

        [Test]
        public void InciteRebellion_RemovesOtherPlayersUnitsBuildingsAndTokens_AndScoresOneVpPerBuildingOrToken()
        {
            const int zealotPlayer = 3;
            const int guildPlayer = 4;
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Guerrillas, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(zealotPlayer, FactionType.Zealots, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(guildPlayer, FactionType.Guilds, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "Target", true, new[] { 1 }, Defender,
                    new List<UnitInstance>
                    {
                        new(1, Attacker, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(2, Defender, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                        new(3, zealotPlayer, FactionType.Zealots, UnitType.Missionary, 1, 1),
                        new(4, guildPlayer, FactionType.Guilds, UnitType.Trader, 1, 1)
                    },
                    churchOwnerId: zealotPlayer,
                    presenceToken: new ReligiousPresenceToken(zealotPlayer),
                    rebellionCell: new RebellionCell(Attacker, false),
                    tradingPostOwnerId: guildPlayer),
                new ProvinceState(1, "Other", false, new[] { 0 }, ProvinceState.NeutralOwner,
                    new List<UnitInstance>())
            };

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: _dice);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(0));

            var target = session.Provinces[0];
            Assert.IsTrue(target.RebellionCell.IsOpenRebellion);
            Assert.AreEqual(1, target.Units.Count);
            Assert.AreEqual(Attacker, target.Units[0].OwnerPlayerId);
            Assert.IsFalse(target.HasFort);
            Assert.IsFalse(target.HasChurch);
            Assert.IsFalse(target.HasTradingPost);
            Assert.IsNull(target.PresenceToken);
            Assert.AreEqual(Attacker, target.OwnerId);
            Assert.AreEqual(5, session.GetPlayer(Attacker).VictoryPoints,
                "1 VP base for InciteRebellion + 1 VP each for Fort, Church, Trading Post, and Religious Presence Token.");
        }

        [Test]
        public void GuerrillaCells_GrantOneGoldPerCellAtEndOfTurn_UntilRemoved()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas, defenderFaction: FactionType.Militants,
                middleOwner: Defender);
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(AttackerHome));
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(DefenderHome));
            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(DefenderHome));
            int goldBeforeEndTurn = session.CurrentPlayer.Gold;

            session.EndTurn();
            Assert.AreEqual(goldBeforeEndTurn + 2, session.GetPlayer(Attacker).Gold);

            // Defender recruits in NeutralLand (middleOwner: Defender), moves into DefenderHome, and crushes open rebellion.
            Assert.AreEqual(ActionResult.Ok, session.BuyUnit(NeutralLand));
            Assert.AreEqual(ActionResult.Ok, MoveAllMovable(session, NeutralLand, DefenderHome));
            Assert.AreEqual(ActionResult.Ok, session.MartialLaw(DefenderHome));
            session.EndTurn();

            // Next turn, only the remaining cell in AttackerHome grants +1G.
            int goldBeforeSecondEndTurn = session.CurrentPlayer.Gold;
            session.EndTurn();
            Assert.AreEqual(goldBeforeSecondEndTurn + 1, session.GetPlayer(Attacker).Gold);
        }

        [Test]
        public void Hegemony_NonMilitaryUnitsCannotCapture_AndMovingMilitaryOutPreservesControlUnlessEnemyMilitaryPresent()
        {
            var zealotSession = CreateZealotSession();
            zealotSession.BuyMissionary(AttackerHome);
            var missionaryId = zealotSession.GetUnitsForPlayer(AttackerHome, Attacker, UnitType.Missionary)[0].Id;
            zealotSession.MoveArmy(new MoveUnitsCommand(AttackerHome, NeutralLand, new[] { missionaryId }));
            Assert.AreEqual(ProvinceState.NeutralOwner, zealotSession.Provinces[NeutralLand].OwnerId);

            // Moving military out of AttackerHome preserves Attacker control when no enemy military is present.
            MoveAllMovable(zealotSession, AttackerHome, NeutralLand);
            Assert.AreEqual(Attacker, zealotSession.Provinces[AttackerHome].OwnerId);
            Assert.AreEqual(Attacker, zealotSession.Provinces[NeutralLand].OwnerId);

            // Enemy moves military into now-empty AttackerHome -> enemy takes control.
            zealotSession.EndTurn();
            zealotSession.DeclareWar(Attacker);
            zealotSession.MoveArmy(new MoveUnitsCommand(DefenderHome, AttackerHome,
                zealotSession.GetMovableUnitIds(DefenderHome)));
            Assert.AreEqual(Defender, zealotSession.Provinces[AttackerHome].OwnerId);
        }

        [Test]
        public void GuerrillaPlayers_CanSeeEachOther()
        {
            const int guerrilla2 = 3;
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Guerrillas, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(guerrilla2, FactionType.Guerrillas, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "N", false, new[] { 1 }, Defender,
                    new List<UnitInstance>
                    {
                        new(1, Attacker, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(4, Attacker, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(2, guerrilla2, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(3, Defender, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                    },
                    rebellionCell: new RebellionCell(guerrilla2, false)),
                new ProvinceState(1, "Other", false, new[] { 0 }, Defender, new List<UnitInstance>())
            };

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: _dice);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            // Guerrilla 1 can see and attack Guerrilla 2 even with no open rebellion.
            var g2Unit = session.GetUnitsForPlayer(0, guerrilla2, UnitType.RegularMilitary)[0];
            Assert.IsTrue(session.IsUnitVisibleTo(0, g2Unit, Attacker));
            CollectionAssert.Contains(session.GetCoexistingEnemyIds(0), guerrilla2);
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(0, guerrilla2));

            // Militant (player 2) still cannot see Guerrilla 1 or Guerrilla 2.
            session.EndTurn();
            session.EndTurn();
            var g1Unit = session.GetUnitsForPlayer(0, Attacker, UnitType.RegularMilitary)[0];
            Assert.IsFalse(session.IsUnitVisibleTo(0, g1Unit, Defender));
            CollectionAssert.DoesNotContain(session.GetCoexistingEnemyIds(0), Attacker);
        }

        [Test]
        public void Hegemony_BuildingsDoNotCountWithoutMilitary_AndFortBelongsToController()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Militants, 10, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Zealots, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "P0", true, new[] { 1 }, Attacker,
                    new List<UnitInstance>(),
                    churchOwnerId: Defender),
                new ProvinceState(1, "P1", false, new[] { 0 }, Defender,
                    new List<UnitInstance> { new(1, Defender, FactionType.Zealots, UnitType.RegularMilitary, 1, 1) })
            };

            // Neither player has military in P0 -> buildings alone give 0 strength and do not flip ownership.
            Assert.AreEqual(0, BoardHegemonyEvaluator.CalculateStrength(provinces[0], Attacker));
            Assert.AreEqual(0, BoardHegemonyEvaluator.CalculateStrength(provinces[0], Defender));
            var evaluated = BoardHegemonyEvaluator.Evaluate(provinces[0], players);
            Assert.AreEqual(Attacker, evaluated.OwnerId);

            // Once Defender moves 1 military unit into P0, Defender's Church adds +1 (total 2) and captures P0,
            // and the Fort now belongs to Defender (the new controller).
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: _dice);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);
            for (int r = 0; r < 5; r++)
            {
                Assert.AreEqual(ActionResult.Ok, session.EndTurn());
                Assert.AreEqual(ActionResult.Ok, session.EndTurn());
            }
            Assert.AreEqual(ActionResult.Ok, session.EndTurn());
            Assert.AreEqual(ActionResult.Ok, session.DeclareWar(Attacker));
            Assert.AreEqual(ActionResult.Ok, session.MoveArmy(new MoveUnitsCommand(1, 0, new[] { 1 })));
            Assert.AreEqual(Defender, session.Provinces[0].OwnerId);
            // Now Defender has church (1), fort (1), and military (1) -> 3 total strength.
            Assert.AreEqual(3, session.GetProvinceStrength(0, Defender));
        }

        [Test]
        public void PlaceRebellionCell_LimitedToFiveProvinces_AndMustBeAdjacentToExistingCell()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Guerrillas, 50, 0, new List<UnitInstance>(), 10),
                new PlayerProfile(Defender, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };
            var provinces = new ProvinceState[7];
            for (int i = 0; i < 7; i++)
            {
                var neighbours = new List<int>();
                if (i > 0) neighbours.Add(i - 1);
                if (i < 6) neighbours.Add(i + 1);
                provinces[i] = new ProvinceState(i, $"P{i}", false, neighbours, Defender, new List<UnitInstance>());
            }

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false,
                config: GameBalanceConfig.Default.WithSpeed(10, 50), dice: _dice);

            // First cell can be placed anywhere non-neutral.
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(0));
            // Non-adjacent province 2 is rejected.
            Assert.AreEqual(ActionResult.NotAdjacent, session.PlaceRebellionCell(2));
            // Adjacent chain 1, 2, 3, 4 succeeds (total 5 cells).
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(1));
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(2));
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(3));
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(4));
            // 6th cell is rejected even though province 5 is adjacent to 4.
            Assert.AreEqual(ActionResult.RebellionCellLimitReached, session.PlaceRebellionCell(5));
        }

        [Test]
        public void MultiplePlayersBuildingsAndCellsInSameProvince_AndInciteRebellionScoresPerEnemyGuerrillaUnit()
        {
            const int guerrilla2 = 3;
            const int zealot2 = 4;
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Guerrillas, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Zealots, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(guerrilla2, FactionType.Guerrillas, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(zealot2, FactionType.Zealots, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "Shared", false, new[] { 1 }, Defender,
                    new List<UnitInstance>
                    {
                        new(1, Attacker, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(2, guerrilla2, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                        new(3, guerrilla2, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1)
                    },
                    churchOwnerIds: new[] { Defender, zealot2 },
                    presenceTokens: new[] { new ReligiousPresenceToken(Defender), new ReligiousPresenceToken(zealot2) },
                    rebellionCells: new[] { new RebellionCell(Attacker, false), new RebellionCell(guerrilla2, false) },
                    tradingPostOwnerIds: System.Array.Empty<int>()),
                new ProvinceState(1, "Other", false, new[] { 0 }, Defender, new List<UnitInstance>())
            };

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false, dice: _dice);
            _dice.AttackerRoll = (3, 3, 3);
            _dice.DefenderRoll = (0, 0, 0);

            Assert.AreEqual(2, session.Provinces[0].ChurchOwnerIds.Count);
            Assert.AreEqual(2, session.Provinces[0].PresenceTokens.Count);
            Assert.AreEqual(2, session.Provinces[0].RebellionCells.Count);

            // Attacker incites rebellion -> 1 base + 2 churches (+2), 2 presence tokens (+2),
            // guerrilla2's cell, and 2 enemy guerrilla units (+2) = 7 VP.
            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(0));
            Assert.AreEqual(7, session.GetPlayer(Attacker).VictoryPoints);
            Assert.AreEqual(1, session.Provinces[0].RebellionCells.Count);
            Assert.AreEqual(Attacker, session.Provinces[0].RebellionCells[0].OwnerId);
            Assert.AreEqual(1, session.Provinces[0].Units.Count);
        }

        [Test]
        public void AttackMissionaries_DealsNoDamageInReturn_EvenWithHigherDefenderRoll()
        {
            var session = CreateSession(attackerFaction: FactionType.Militants, defenderFaction: FactionType.Zealots,
                defenderUnits: 0, middleOwner: Defender);
            session.EndTurn();
            session.BuyMissionary(DefenderHome);
            session.BuyMissionary(DefenderHome);
            session.EndTurn();

            session.DeclareWar(Defender);
            MoveAllMovable(session, AttackerHome, DefenderHome);
            _dice.AttackerRoll = (0, 0, 1);
            _dice.DefenderRoll = (3, 3, 3);

            Assert.AreEqual(ActionResult.Ok, session.AttackMissionaries(DefenderHome, Defender));
            Assert.AreEqual(1, session.GetUnitsForPlayer(DefenderHome, Attacker, UnitType.RegularMilitary).Count,
                "Missionaries deal no damage in return regardless of dice roll.");
            Assert.AreEqual(1, session.CountPlayerUnitsOfType(Defender, UnitType.Missionary));
        }

        [Test]
        public void InciteRebellion_FlipsControlToGuerrillas_EvenWithoutUnitsInProvince()
        {
            var session = CreateSession(attackerFaction: FactionType.Guerrillas);
            Assert.AreEqual(ActionResult.Ok, session.PlaceRebellionCell(DefenderHome));
            Assert.AreEqual(0, session.GetUnitsForPlayer(DefenderHome, Attacker).Count);

            Assert.AreEqual(ActionResult.Ok, session.InciteRebellion(DefenderHome));
            Assert.AreEqual(Attacker, session.Provinces[DefenderHome].OwnerId);
            Assert.AreEqual(0, session.GetUnitsForPlayer(DefenderHome, Attacker).Count);
        }

        [Test]
        public void AdjacentForts_AddHalfBonusRoundedDown_ToStrengthAndCombatArmor()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Militants, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            // Center province 0 has fort + 1 unit, and 4 neighbours (1..4) all owned by Attacker with forts
            var provinces = new[]
            {
                new ProvinceState(0, "Center", true, new[] { 1, 2, 3, 4 }, Attacker,
                    new List<UnitInstance> { new(1, Attacker, FactionType.Militants, UnitType.RegularMilitary, 1, 1) }),
                new ProvinceState(1, "N1", true, new[] { 0 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(2, "N2", true, new[] { 0 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(3, "N3", true, new[] { 0 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(4, "N4", true, new[] { 0 }, Attacker, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);
            // 1 unit + 1 base fort + floor(4 * 0.5) = 4 strength
            Assert.AreEqual(4, session.GetProvinceStrength(0, Attacker));

            // Combat test: 2 adjacent forts -> +1 extra armor (total 3 HP per defender)
            var combat = new RootCombatService(new ScriptedDiceRoller { AttackerRoll = (1, 1, 0), DefenderRoll = (0, 0, 0) });
            var res2Adj = combat.ResolveBattle(new CombatContext(
                new List<UnitInstance>
                {
                    new(1, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                    new(2, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                },
                new List<UnitInstance>
                {
                    new(3, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                },
                DefenderHasFort: true,
                DefenderReceivesFortBonus: true,
                DefenderAdjacentFortCount: 2));
            // 2 hits against 3 HP defender -> 0 casualties (1 surviving defender)
            Assert.AreEqual(1, res2Adj.SurvivingDefenders.Count);
        }

        [Test]
        public void Militants_AndZealots_RecoverFreeFortAndFreeChurch_WhenLastOneDestroyed()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Militants, 0, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Zealots, 0, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M0", false, new[] { 1 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(1, "Z0", false, new[] { 0 }, Defender, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // End Militants -> Zealots (0 churches -> PlaceFreeChurch)
            session.EndTurn();
            Assert.IsTrue(session.IsAwaitingFreeChurchSelection);
            Assert.AreEqual(ActionResult.Ok, session.PlaceFreeChurch(1));
            Assert.IsFalse(session.IsAwaitingFreeChurchSelection);
            Assert.IsTrue(session.Provinces[1].HasChurchOwnedBy(Defender));
            Assert.IsTrue(session.Provinces[1].HasPresenceOwnedBy(Defender));

            // End Zealots -> Militants (0 forts -> PlaceFreeFort)
            session.EndTurn();
            Assert.IsTrue(session.IsAwaitingFreeFortSelection);
            Assert.AreEqual(ActionResult.NotYourProvince, session.PlaceFreeFort(1));
            Assert.AreEqual(ActionResult.Ok, session.PlaceFreeFort(0));
            Assert.IsFalse(session.IsAwaitingFreeFortSelection);
            Assert.IsTrue(session.Provinces[0].HasFort);
        }

        [Test]
        public void Militants_TurnEndVp_FloorProvincesOverTwo_AndFortArmorCappedAtThreeHp()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Militants, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M0", true, new[] { 1 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(1, "M1", false, new[] { 0, 2 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(2, "M2", false, new[] { 1 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(3, "D0", true, new int[0], Defender, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);
            session.EndTurn(); // 3 provinces -> floor(3 / 2) = 1 VP
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);

            // 4 adjacent forts -> strength still gets +1 + 2, but combat Fort Armor is capped at 3 HP (2 armor + 1 base)
            var combat = new RootCombatService(new ScriptedDiceRoller { AttackerRoll = (1, 1, 1), DefenderRoll = (0, 0, 0) });
            var res = combat.ResolveBattle(new CombatContext(
                new List<UnitInstance>
                {
                    new(1, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                    new(2, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1),
                    new(3, 1, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                },
                new List<UnitInstance>
                {
                    new(4, 2, FactionType.Militants, UnitType.RegularMilitary, 1, 1)
                },
                DefenderHasFort: true,
                DefenderReceivesFortBonus: true,
                DefenderAdjacentFortCount: 4));
            // 3 hits against capped 3 HP defender -> 1 casualty (0 surviving defenders)
            Assert.AreEqual(0, res.SurvivingDefenders.Count);
        }

        [Test]
        public void Zealots_PresenceVp_RequiresChurchOrAdjacencyToChurchOrOwnProvince()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Zealots, 20, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 20, 0, new List<UnitInstance>())
            };
            // 0 (Zealot own, Church) - 1 (Militant, Presence: adj to 0, scores!) - 2 (Zealot own, Presence: scores!)
            // - 3 (Militant) - 4 (Militant, isolated Presence: does NOT score!)
            var provinces = new[]
            {
                new ProvinceState(0, "Z0", false, new[] { 1 }, Attacker, new List<UnitInstance>(),
                    churchOwnerId: Attacker, presenceToken: new ReligiousPresenceToken(Attacker)),
                new ProvinceState(1, "M0", false, new[] { 0, 2 }, Defender, new List<UnitInstance>(),
                    presenceToken: new ReligiousPresenceToken(Attacker)),
                new ProvinceState(2, "Z1", false, new[] { 1, 3 }, Attacker, new List<UnitInstance>(),
                    presenceToken: new ReligiousPresenceToken(Attacker)),
                new ProvinceState(3, "M1", false, new[] { 2, 4 }, Defender, new List<UnitInstance>()),
                new ProvinceState(4, "M2", false, new[] { 3 }, Defender, new List<UnitInstance>(),
                    presenceToken: new ReligiousPresenceToken(Attacker))
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);
            session.EndTurn();
            // 3 connected scoring provinces (0, 1, 2) -> floor(3 / 3) = 1 VP; isolated province 4 does not score
            Assert.AreEqual(1, session.GetPlayer(Attacker).VictoryPoints);
        }

        [Test]
        public void Guerrillas_WithNoCellsOrNoUnits_PlaceFreeCellThenFreeUnit()
        {
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Guerrillas, 0, 0, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Militants, 10, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "Neutral", false, new[] { 1 }, ProvinceState.NeutralOwner, new List<UnitInstance>()),
                new ProvinceState(1, "M0", false, new[] { 0 }, Defender, new List<UnitInstance>())
            };
            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // End Guerrillas -> Militants -> Guerrillas: 0 cells and 0 military units
            session.EndTurn();
            session.EndTurn();

            Assert.IsTrue(session.IsAwaitingFreeRebellionCellSelection);
            Assert.AreEqual(ActionResult.NeutralProvince, session.PlaceFreeRebellionCell(0));
            Assert.AreEqual(ActionResult.Ok, session.PlaceFreeRebellionCell(1));
            Assert.IsFalse(session.IsAwaitingFreeRebellionCellSelection);
            Assert.IsNotNull(session.Provinces[1].GetRebellionCell(Attacker));

            // Next step: 0 military units -> must place 1 free military unit in a cell province
            Assert.IsTrue(session.IsAwaitingFreeGuerrillaUnitSelection);
            Assert.AreEqual(ActionResult.NoRebellionCell, session.PlaceFreeGuerrillaUnit(0));
            Assert.AreEqual(ActionResult.Ok, session.PlaceFreeGuerrillaUnit(1));
            Assert.IsFalse(session.IsAwaitingFreeGuerrillaUnitSelection);
            Assert.AreEqual(1, session.GetUnitsForPlayer(1, Attacker, UnitType.RegularMilitary).Count);
        }

        [Test]
        public void VictoryAchievedEvent_FiresImmediatelyWhenMidTurnActionReachesThreshold()
        {
            var config = GameBalanceConfig.Default.WithSpeed(4, 5);
            var players = new[]
            {
                new PlayerProfile(Attacker, FactionType.Militants, 20, 4, new List<UnitInstance>()),
                new PlayerProfile(Defender, FactionType.Zealots, 20, 0, new List<UnitInstance>())
            };
            var provinces = new[]
            {
                new ProvinceState(0, "M0", false, new[] { 1 }, Attacker, new List<UnitInstance>()),
                new ProvinceState(1, "Z0", false, new[] { 0 }, Defender, new List<UnitInstance>())
            };

            var rulesets = TestSessionFactory.CreateRulesets();
            var dice = new ScriptedDiceRoller();
            var combat = new RootCombatService(dice);
            var director = new CrisisDirector(rulesets, config);
            var session = new GameSession(combat, director, rulesets, dice, players, provinces, false, config);

            PlayerProfile winner = null;
            director.OnVictoryAchieved += p => winner = p;

            // BuildFort grants +1 VP -> reaches 5/5 VP mid-turn and fires OnVictoryAchieved
            Assert.AreEqual(ActionResult.Ok, session.BuildFort(0));
            Assert.IsTrue(session.IsGameOver);
            Assert.IsNotNull(winner);
            Assert.AreEqual(Attacker, winner.PlayerId);
        }

        [Test]
        public void AnyMilitaryUnit_AndSecondZealot_CanPerformHostileActionsAgainstZealots()
        {
            const int zeolotTarget = 10;
            const int secondZealot = 11;
            const int guildPlayer = 12;
            const int guerrillaPlayer = 13;

            var players = new[]
            {
                new PlayerProfile(guildPlayer, FactionType.Guilds, 20, 0, new List<UnitInstance>(), ActionPoints: 6),
                new PlayerProfile(guerrillaPlayer, FactionType.Guerrillas, 20, 0, new List<UnitInstance>(), ActionPoints: 6),
                new PlayerProfile(secondZealot, FactionType.Zealots, 20, 0, new List<UnitInstance>(), ActionPoints: 6),
                new PlayerProfile(zeolotTarget, FactionType.Zealots, 20, 0, new List<UnitInstance>(), ActionPoints: 6)
            };

            var units = new List<UnitInstance>
            {
                new(1, guildPlayer, FactionType.Guilds, UnitType.RegularMilitary, 1, 1),
                new(2, guerrillaPlayer, FactionType.Guerrillas, UnitType.RegularMilitary, 1, 1),
                new(3, secondZealot, FactionType.Zealots, UnitType.RegularMilitary, 1, 1),
                new(4, zeolotTarget, FactionType.Zealots, UnitType.Missionary, 1, 1),
                new(5, zeolotTarget, FactionType.Zealots, UnitType.RegularMilitary, 1, 1)
            };

            var provinces = new[]
            {
                new ProvinceState(
                    0, "Disputed", false, new[] { 1 }, zeolotTarget, units,
                    churchOwnerIds: new[] { zeolotTarget },
                    presenceTokens: new[] { new ReligiousPresenceToken(zeolotTarget) },
                    rebellionCells: null,
                    tradingPostOwnerIds: null),
                new ProvinceState(
                    1, "Other", false, new[] { 0 }, guildPlayer,
                    new List<UnitInstance>
                    {
                        new(6, guildPlayer, FactionType.Guilds, UnitType.RegularMilitary, 1, 1),
                        new(7, secondZealot, FactionType.Zealots, UnitType.RegularMilitary, 1, 1)
                    },
                    churchOwnerIds: null,
                    presenceTokens: new[] { new ReligiousPresenceToken(zeolotTarget) },
                    rebellionCells: null,
                    tradingPostOwnerIds: null)
            };

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            // 1. Guild military can Inquisition & Cleanse Zealot target
            Assert.AreEqual(ActionResult.Ok, session.Inquisition(0, zeolotTarget));
            Assert.IsFalse(session.Provinces[0].HasChurchOwnedBy(zeolotTarget));
            Assert.AreEqual(ActionResult.Ok, session.CleanseProvince(1, zeolotTarget));
            Assert.IsFalse(session.Provinces[1].HasPresenceOwnedBy(zeolotTarget));

            // End Guild turn -> Guerrilla turn
            session.EndTurn();
            // 2. Guerrilla military can AttackMissionaries & InitiateBattle against Zealot
            Assert.AreEqual(ActionResult.Ok, session.AttackMissionaries(0, zeolotTarget));
            Assert.AreEqual(ActionResult.Ok, session.InitiateBattle(0, zeolotTarget));

            // Restore Zealot church, presence & missionary for 2nd Zealot test
            session.EndTurn(); // -> secondZealot
            session.EndTurn(); // -> zeolotTarget
            Assert.AreEqual(ActionResult.Ok, session.BuildChurch(0));
            Assert.AreEqual(ActionResult.Ok, session.BuyMissionary(0));
            session.EndTurn(); // -> guild
            session.EndTurn(); // -> guerrilla
            session.EndTurn(); // -> secondZealot

            // 3. Second Zealot can Inquisition and AttackMissionaries against rival Zealot
            Assert.AreEqual(ActionResult.Ok, session.Inquisition(0, zeolotTarget));
            Assert.IsFalse(session.Provinces[0].HasChurchOwnedBy(zeolotTarget));
            Assert.AreEqual(ActionResult.Ok, session.AttackMissionaries(0, zeolotTarget));
        }

        [Test]
        public void AllLandedFactions_CanSuppressOpenRebellion_WithMartialLaw()
        {
            const int zealotId = 10;
            const int guildId = 11;
            const int guerrillaId = 12;

            var players = new[]
            {
                new PlayerProfile(zealotId, FactionType.Zealots, 20, 0, new List<UnitInstance>(), ActionPoints: 4),
                new PlayerProfile(guildId, FactionType.Guilds, 20, 0, new List<UnitInstance>(), ActionPoints: 4),
                new PlayerProfile(guerrillaId, FactionType.Guerrillas, 20, 0, new List<UnitInstance>(), ActionPoints: 4)
            };

            var provinces = new[]
            {
                new ProvinceState(
                    0, "ZealotLand", false, new[] { 1 }, zealotId,
                    new List<UnitInstance> { new(1, zealotId, FactionType.Zealots, UnitType.RegularMilitary, 1, 1) },
                    churchOwnerIds: new[] { zealotId },
                    presenceTokens: new[] { new ReligiousPresenceToken(zealotId) },
                    rebellionCells: new[] { new RebellionCell(guerrillaId, isOpenRebellion: true) },
                    tradingPostOwnerIds: null),
                new ProvinceState(
                    1, "GuildLand1", false, new[] { 0, 2 }, guildId,
                    new List<UnitInstance>
                    {
                        new(2, guildId, FactionType.Guilds, UnitType.RegularMilitary, 1, 1),
                        new(3, guildId, FactionType.Guilds, UnitType.Trader, 1, 1)
                    },
                    churchOwnerIds: null,
                    presenceTokens: null,
                    rebellionCells: new[] { new RebellionCell(guerrillaId, isOpenRebellion: true) },
                    tradingPostOwnerIds: new[] { guildId }),
                new ProvinceState(
                    2, "GuildLand2", false, new[] { 1 }, guildId,
                    new List<UnitInstance>(),
                    churchOwnerIds: null,
                    presenceTokens: null,
                    rebellionCells: null,
                    tradingPostOwnerIds: new[] { guildId })
            };

            var session = TestSessionFactory.Create(players, provinces, crisisEnabled: false);

            Assert.AreEqual(ActionResult.Ok, session.MartialLaw(0));
            Assert.AreEqual(0, session.Provinces[0].RebellionCells.Count);

            session.EndTurn(); // -> Guild
            Assert.AreEqual(ActionResult.Ok, session.MartialLaw(1));
            Assert.AreEqual(0, session.Provinces[1].RebellionCells.Count);
        }

        [Test]
        public void NationCatalog_HasThreeNationsPerFaction_DistinctColors_And31Names()
        {
            Assert.AreEqual(12, Core.Setup.NationCatalog.All.Count);

            foreach (FactionType faction in System.Enum.GetValues(typeof(FactionType)))
            {
                Assert.AreEqual(3, Core.Setup.NationCatalog.ForFaction(faction).Count,
                    $"Expected 3 nations for {faction}");
            }

            var colorPairs = new HashSet<(float, float, float, float, float, float)>();
            for (int i = 0; i < Core.Setup.NationCatalog.All.Count; i++)
            {
                var n = Core.Setup.NationCatalog.All[i];
                Assert.AreEqual(31, n.SettlementNames.Count, $"Expected 31 names for {n.DisplayName}");
                Assert.AreEqual(n.SettlementNames[0], n.CapitalName);

                var uniqueNames = new HashSet<string>(n.SettlementNames);
                Assert.AreEqual(31, uniqueNames.Count, $"Duplicate settlement names in {n.DisplayName}");

                Assert.IsTrue(
                    colorPairs.Add((n.PrimaryR, n.PrimaryG, n.PrimaryB, n.SecondaryR, n.SecondaryG, n.SecondaryB)),
                    $"Duplicate color pair for {n.DisplayName}");
            }
        }

        [Test]
        public void NationSettlementNames_CapitalFixed_OthersFromList_AndRetainedOnOwnerChange()
        {
            var nations = new[] { Core.Setup.NationId.Prussia, Core.Setup.NationId.Byzantium };
            var players = Core.Setup.ContinentalMapBuilder.CreatePlayers(nations);
            var map = Core.Setup.ContinentalMapBuilder.GenerateRandomMap21(new System.Random(42));
            var provinces = Core.Setup.ContinentalMapBuilder.BuildProvinces(map.Seeds, players);

            var rulesets = TestSessionFactory.CreateRulesets();
            var dice = new ScriptedDiceRoller { AttackerRoll = (1, 1, 1), DefenderRoll = (0, 0, 0) };
            var combat = new RootCombatService(dice);
            var director = new CrisisDirector(rulesets);
            var session = new GameSession(
                combat, director, rulesets, dice, players, provinces,
                crisisEnabled: false,
                edgeProvinceIds: map.EdgeProvinceIds,
                initialSetupPhase: SetupPhase.MilitantCapital);

            // Pick Prussia capital and Byzantium capital
            int prussiaCap = map.EdgeProvinceIds[0];
            Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(prussiaCap));
            int byzantiumCap = -1;
            for (int i = 0; i < map.EdgeProvinceIds.Count; i++)
            {
                if (session.IsValidSetupTarget(map.EdgeProvinceIds[i]))
                {
                    byzantiumCap = map.EdgeProvinceIds[i];
                    break;
                }
            }
            Assert.GreaterOrEqual(byzantiumCap, 0);
            Assert.AreEqual(ActionResult.Ok, session.SelectSetupProvince(byzantiumCap));
            Assert.IsTrue(session.IsSetupComplete);

            Assert.AreEqual("Berlin", session.Provinces[prussiaCap].Name);
            Assert.AreEqual("Constantinople", session.Provinces[byzantiumCap].Name);

            // Check another Prussia-owned province got a name from Prussia's list
            var prussiaList = new HashSet<string>(Core.Setup.NationCatalog.Get(Core.Setup.NationId.Prussia).SettlementNames);
            int capturedId = -1;
            string originalName = null;
            for (int i = 0; i < session.Provinces.Count; i++)
            {
                var p = session.Provinces[i];
                if (p.OwnerId == 1 && i != prussiaCap)
                {
                    Assert.IsTrue(prussiaList.Contains(p.Name), $"Unexpected name {p.Name}");
                    capturedId = i;
                    originalName = p.Name;
                    break;
                }
            }
            Assert.GreaterOrEqual(capturedId, 0);

            // Advance to Byzantium and verify name is retained on owner change
            session.EndTurn();
            var renamed = session.Provinces[capturedId].WithOccupation(2, session.Provinces[capturedId].Units);
            Assert.AreEqual(originalName, renamed.Name);
        }
    }
}