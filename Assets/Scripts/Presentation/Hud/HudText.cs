using System;
using System.Collections.Generic;
using Core.Board;
using Core.Combat;
using Core.Crisis;
using Core.Setup;
using Core.Simulation;

namespace Presentation.Hud
{
    public static class HudText
    {
        public static string ActionPoints(int current, int max) => $"AP: {current}/{max}";

        public static string Gold(int gold) => $"Gold: {gold}G";

        public static string VictoryPoints(int victoryPoints, GameBalanceConfig config = null) =>
            $"VP: {victoryPoints}/{(config ?? GameBalanceConfig.Default).VictoryPointsThreshold}";

        public static string NationName(PlayerProfile player) =>
            player == null ? string.Empty : NationCatalog.Get(player.GetNationId()).DisplayName;

        public static string Player(PlayerProfile player) =>
            player == null ? "Neutral" : NationName(player);

        public static string Turn(int turnNumber) => $"Turn {turnNumber}";

        public static string Faction(FactionType faction) => faction switch
        {
            FactionType.Militants => "Militants",
            FactionType.Zealots => "Zealots",
            FactionType.Guilds => "Guilds",
            FactionType.Guerrillas => "Guerrillas",
            _ => faction.ToString()
        };

        public static string UnitTypeName(UnitType type) => type switch
        {
            UnitType.RegularMilitary => "Military",
            UnitType.Missionary => "Missionary",
            UnitType.Trader => "Trader",
            _ => type.ToString()
        };

        public static string UnitPanelTitle(UnitType type) => $"{UnitTypeName(type)} Units";

        public static string UnitPanelSummary(int total, int movable) =>
            $"{total} stationed ({movable} ready to move)";

        public static string ShiftDialogSubtitle(PlayerProfile player) =>
            $"Current nation: {NationName(player)} ({Faction(player.Faction)})";

        public static string UnitFilter(UnitType? filter) =>
            filter.HasValue ? $"Type: {UnitTypeName(filter.Value)}" : "Type: All";

        public static string Owner(PlayerProfile owner) => owner == null ? "Neutral" : Player(owner);

        public static string Units(int total, int movable) => $"Units: {total} (can move: {movable})";

        public static string GarrisonBreakdown(ProvinceState province, Func<int, PlayerProfile> getPlayer)
        {
            if (province.Units.Count == 0) return string.Empty;

            var playerIds = new List<int>();
            for (int i = 0; i < province.Units.Count; i++)
            {
                int ownerId = province.Units[i].OwnerPlayerId;
                if (!playerIds.Contains(ownerId))
                {
                    playerIds.Add(ownerId);
                }
            }

            var lines = new List<string>(playerIds.Count);
            for (int p = 0; p < playerIds.Count; p++)
            {
                int ownerId = playerIds[p];
                int military = 0, militaryMovable = 0;
                int missionary = 0, missionaryMovable = 0;
                int trader = 0, traderMovable = 0;

                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId != ownerId) continue;

                    switch (unit.Type)
                    {
                        case UnitType.RegularMilitary:
                            military++;
                            if (!unit.HasActed) militaryMovable++;
                            break;
                        case UnitType.Missionary:
                            missionary++;
                            if (!unit.HasActed) missionaryMovable++;
                            break;
                        case UnitType.Trader:
                            trader++;
                            if (!unit.HasActed) traderMovable++;
                            break;
                    }
                }

                var parts = new List<string>(3);
                if (military > 0) parts.Add($"{military} Military ({militaryMovable} movable)");
                if (missionary > 0) parts.Add($"{missionary} Missionary ({missionaryMovable} movable)");
                if (trader > 0) parts.Add($"{trader} Trader ({traderMovable} movable)");

                var owner = getPlayer(ownerId);
                string ownerLabel = owner != null ? NationName(owner) : $"P{ownerId}";
                lines.Add($"{ownerLabel}: {string.Join(", ", parts)}");
            }

            return string.Join("\n", lines);
        }

        public static string ProvinceMarkers(ProvinceState province, Func<int, PlayerProfile> getPlayer)
        {
            var markers = new List<string>(3);

            if (province.HasChurch)
            {
                var owner = getPlayer(province.ChurchOwnerId);
                string who = owner != null ? NationName(owner) : $"P{province.ChurchOwnerId}";
                markers.Add($"Church ({who})");
            }

            if (province.PresenceToken != null)
            {
                var owner = getPlayer(province.PresenceToken.OwnerId);
                string who = owner != null ? NationName(owner) : $"P{province.PresenceToken.OwnerId}";
                markers.Add($"Religious Presence ({who})");
            }

            if (province.RebellionCell != null)
            {
                var owner = getPlayer(province.RebellionCell.OwnerId);
                string who = owner != null ? NationName(owner) : $"P{province.RebellionCell.OwnerId}";
                string state = province.RebellionCell.IsOpenRebellion ? "OPEN REBELLION" : "Undercover Cell";
                markers.Add($"{state} ({who})");
            }

            if (province.HasTradingPost)
            {
                var owner = getPlayer(province.TradingPostOwnerId);
                string who = owner != null ? NationName(owner) : $"P{province.TradingPostOwnerId}";
                markers.Add($"Trading Post ({who})");
            }

            return markers.Count == 0 ? string.Empty : $"Markers: {string.Join(" | ", markers)}";
        }

        public static string Fort(bool hasFort) => hasFort ? "Fort: yes" : "Fort: no";

        public static string MoveButton(int unitsToMove) =>
            unitsToMove > 0 ? $"Move {unitsToMove} unit(s)" : "Move army";

        public static string UnitsToMove(int unitsToMove, int movable) => $"{unitsToMove}/{movable}";

        public static string BuyButton(GameBalanceConfig config = null) =>
            $"Buy Military ({(config ?? GameBalanceConfig.Default).UnitCost}G)";

        public static string BuyGuildUnitButton(GameBalanceConfig config = null) =>
            $"Buy Military ({(config ?? GameBalanceConfig.Default).GuildUnitCost}G)";

        public static string BuyZealotUnitButton(GameBalanceConfig config = null) =>
            $"Buy Military ({(config ?? GameBalanceConfig.Default).ZealotUnitCost}G)";

        public static string BuyMissionaryButton(GameBalanceConfig config = null) =>
            $"Buy Missionary ({(config ?? GameBalanceConfig.Default).MissionaryCost}G)";

        public static string BuyTraderButton(GameBalanceConfig config = null) =>
            $"Buy Trader ({(config ?? GameBalanceConfig.Default).TraderCost}G)";

        public static string BuildFortButton(GameBalanceConfig config = null) =>
            $"Build Fort ({(config ?? GameBalanceConfig.Default).FortCost}G)";

        public static string BuildChurchButton(GameBalanceConfig config = null) =>
            $"Build Church ({(config ?? GameBalanceConfig.Default).ChurchCost}G)";

        public static string BuildTradingPostButton(int cost) =>
            cost == 0 ? "Build Post (Free)" : $"Build Post ({cost}G)";

        public static string ConfirmCaravanButton(int nodes) => $"Send Caravan ({nodes} nodes)";
        public static string AdvanceCaravanButton() => "Move Caravan (+2)";

        public static string LevyEscortButton(PlayerProfile source, GameBalanceConfig config = null)
        {
            var cfg = config ?? GameBalanceConfig.Default;
            return $"Hire {NationName(source)} Unit ({cfg.DefaultLevyPrice}G, {cfg.LevyDurationTurns}t)";
        }

        public static string ConsecrateButton() => "Place Presence";

        public static string DivineConversionButton() => "Convert Enemies";

        public static string PlaceCellButton(int cost, int cooldownRemaining = 0) =>
            cooldownRemaining > 0
                ? $"Place Rebel Cell ({cooldownRemaining}T CD)"
                : $"Place Rebel Cell ({cost}G)";

        public static string InciteRebellionButton() => "Incite Rebellion";

        public static string MartialLawButton() => "Crush Rebellion";

        public static string InquisitionButton() => "Remove Church (+1 VP)";
        public static string InquisitionTargetButton(PlayerProfile target) => $"Remove {NationName(target)} Church (+1 VP)";

        public static string CleanseButton() => "Remove Presence";
        public static string CleanseTargetButton(PlayerProfile target) => $"Remove {NationName(target)} Presence";
        public static string CaravanNetworkButton() => "Start Caravan";
        public static string HostileBuyoutButton(int cost) => $"Buy Province ({cost}G)";
        public static string EmbargoButton(PlayerProfile guild) => $"Trade Ban {NationName(guild)}";
        public static string RaidCaravanButton(PlayerProfile guild) => $"Raid {NationName(guild)} Trader";

        public static string AttackButton(PlayerProfile enemy) =>
            $"Attack {NationName(enemy)}";

        public static string AttackMissionariesButton(PlayerProfile enemy) =>
            $"Attack {NationName(enemy)} Missionaries";

        public static string ShiftButton(FactionType target, bool isAscension) =>
            isAscension ? $"Ascend -> {Faction(target)}" : $"Shift -> {Faction(target)}";

        public static string CapitulateButton() => "Capitulate -> Guerrillas";

        public static string ProvinceTitle(ProvinceState province) =>
            string.IsNullOrWhiteSpace(province.Name) ? $"Province #{province.Id}" : province.Name;

        public static string Command(ActionResult result) => result switch
        {
            ActionResult.Ok => string.Empty,
            ActionResult.GameOver => "The game is over.",
            ActionResult.SetupInProgress => "Finish placing starting positions first.",
            ActionResult.InvalidSetupTarget => "Select a highlighted valid province for this setup step.",
            ActionResult.NotYourProvince => "This province is not yours.",
            ActionResult.NoUnits => "There are no units here.",
            ActionResult.NotEnoughGold => "Not enough gold.",
            ActionResult.NotAdjacent => "You can only target an adjacent province.",
            ActionResult.UnitsAlreadyMoved => "These units have already moved this turn.",
            ActionResult.NoUnitsSelected => "Select at least one unit to move.",
            ActionResult.InvalidUnitSelection => "The selected units are not all in this province.",
            ActionResult.NoActionPoints => "No action points left. End the turn.",
            ActionResult.WrongFaction => "Your faction cannot do that.",
            ActionResult.NoMissionary => "This needs a Missionary in the province.",
            ActionResult.AlreadyBuilt => "This province already has it.",
            ActionResult.NoMilitaryUnits => "This needs a military unit in the province.",
            ActionResult.NoTargetUnits => "There are no enemy units to target.",
            ActionResult.NoRebellionCell => "You have no undercover cell here.",
            ActionResult.NothingToPurge => "There is nothing here to purge.",
            ActionResult.InvalidBattleTarget => "Choose a valid enemy force in this province.",
            ActionResult.InvalidRulesetShift => "Ruleset shift requirements are not met.",
            ActionResult.NoTrader => "This needs a ready Trader in the province.",
            ActionResult.ProvinceFortified => "Fortified provinces cannot be bought out.",
            ActionResult.InvalidCaravanPath => "Select a contiguous path of at least 2 provinces.",
            ActionResult.TraderCapReached => "Build more Trading Posts to support additional Traders.",
            ActionResult.TargetEmbargoed => "Target faction has declared an Embargo against you.",
            ActionResult.NotEmbargoed => "Declare an Embargo before raiding Guild caravans.",
            ActionResult.CaravanAlreadyAssigned => "This trader is already assigned to an active caravan route.",
            ActionResult.TraderEscorted => "Defeat the Guild escort in battle before raiding the Trader.",
            ActionResult.AdjacentTradingPost => "Cannot place a Trading Post adjacent to one you already own.",
            ActionResult.NeutralProvince => "Cannot build or place tokens in a neutral province. Capture it first.",
            ActionResult.NoReligiousPresence => "This province needs your Religious Presence token.",
            ActionResult.RebellionCellLimitReached => "Maximum of 5 rebellion cells reached.",
            ActionResult.BordersClosed => "Military units cannot enter another realm without Open Borders or War.",
            ActionResult.InvalidDiplomacyTarget => "Guerrilla factions are exempt from diplomacy.",
            ActionResult.OpenBordersActive => "Cannot perform hostile actions while Open Borders are active.",
            ActionResult.NotAtWar => "Declare war first to attack this faction.",
            ActionResult.AlreadyAtWar => "Already at war with this faction.",
            ActionResult.AlreadyOpenBorders => "Open Borders already active with this faction.",
            ActionResult.NoOpenBorders => "No Open Borders agreement is active with this faction.",
            ActionResult.DiplomacyCooldownActive => "Must wait 5 turns before changing or repeating this diplomatic action.",
            ActionResult.EmbargoTooEarly => "Cannot declare an Embargo during the first 5 turns of the game.",
            ActionResult.MartialLawCooldownActive => "Martial law was recently enacted here. Wait 3 turns before placing a new rebellion cell.",
            _ => result.ToString()
        };

        public static string SetupHint(SetupPhase phase, PlayerProfile player = null)
        {
            string who = player != null ? NationName(player) : string.Empty;
            return phase switch
            {
                SetupPhase.MilitantCapital =>
                    $"Setup ({who}) — Click a highlighted edge province for your capital.",
                SetupPhase.ZealotCapital =>
                    $"Setup ({who}) — Click a highlighted neutral edge province for your capital.",
                SetupPhase.GuerrillaCell =>
                    $"Setup ({who}) — Click a highlighted province for your undercover cell.",
                SetupPhase.GuildTradingPost =>
                    $"Setup ({who}) — Click a highlighted capital to place a starting Trading Post.",
                SetupPhase.GuildTrader =>
                    $"Setup ({who}) — Click one of your highlighted Trading Posts to place your Trader.",
                _ => string.Empty
            };
        }

        public static string Hint(
            bool hasSelection,
            bool isTargetingMove,
            bool isSelectingGuildCapital = false,
            int remainingGuildPosts = 0,
            GuildRecoveryMode guildRecoveryMode = GuildRecoveryMode.None,
            int remainingDescentCells = 0)
        {
            if (guildRecoveryMode == GuildRecoveryMode.PlaceTradingPost || isSelectingGuildCapital)
                return $"Select a highlighted province to place a free Trading Post ({remainingGuildPosts} remaining).";
            if (guildRecoveryMode == GuildRecoveryMode.PlaceTrader)
                return "Select one of your Trading Posts to place a free Trader.";
            if (guildRecoveryMode == GuildRecoveryMode.DescendToGuerrillaCells)
                return remainingDescentCells >= 2
                    ? "No Trading Posts can be placed! Choose a non-capital province for your first Guerrilla cell."
                    : "Choose an adjacent non-capital province for your second Guerrilla cell.";
            if (guildRecoveryMode == GuildRecoveryMode.PlaceFreeChurch)
                return "Your last Church was destroyed! Select a highlighted province to place a free Church.";
            if (guildRecoveryMode == GuildRecoveryMode.PlaceFreeFort)
                return "Your last Fort was destroyed! Select one of your provinces to place a free Fort.";
            if (guildRecoveryMode == GuildRecoveryMode.PlaceFreeRebellionCell)
                return "You have no Rebellion Cells left! Select a province to place a free Rebellion Cell.";
            if (guildRecoveryMode == GuildRecoveryMode.PlaceFreeGuerrillaUnit)
                return "You have no military units left! Select one of your Rebellion Cells to place a free unit.";
            if (isTargetingMove) return "Click a highlighted province to move. Esc cancels.";

            return hasSelection
                ? "Choose an action or move units. Space ends the turn."
                : "Click a province. Space ends the turn.";
        }

        public static string DiceTotal(int sum) => $"= {sum}";

        public static string BattleTitle(CombatReport report) => $"Battle for {report.ProvinceName}";

        public static string BattleSummary(CombatReport report)
        {
            var result = report.Result;
            string outcome = report.ProvinceCaptured
                ? $"Attacker captures {report.ProvinceName}."
                : $"Defender holds {report.ProvinceName}.";

            return
                $"Attacker takes the higher roll ({result.AttackerAssignedRoll}): {result.AttackerEffectiveHits} hit(s) after the cap, " +
                $"{report.DefenderCasualties} defender(s) lost.\n" +
                $"Defender takes the lower roll ({result.DefenderAssignedRoll}): {result.DefenderEffectiveHits} hit(s) after the cap, " +
                $"{report.AttackerCasualties} attacker(s) lost.\n" +
                outcome;
        }

        public static string RulesetShift(CrisisShiftResult shift)
        {
            string who = NationName(shift.UpdatedProfile);
            string from = Faction(shift.PreviousFaction);
            string to = Faction(shift.NewFaction);
            if (shift.IsCrisis) return $"CRISIS! {who} collapses ({from} -> {to}). Treasury lost, -20% VP.";
            if (shift.IsAscension) return $"ASCENSION! {who} rises ({from} -> {to}). +10% VP.";

            return $"Ruleset shift: {who} shifts ({from} -> {to}). -20% VP.";
        }

        public static string Victory(PlayerProfile winner) =>
            $"{NationName(winner)} wins with {winner.VictoryPoints} VP!";

        public static int VisibleUnitCount(ProvinceState province, int viewerPlayerId)
        {
            bool hideUndercover = province.RebellionCell != null
                                  && !province.RebellionCell.IsOpenRebellion
                                  && province.RebellionCell.OwnerId != viewerPlayerId;
            if (!hideUndercover) return province.Units.Count;

            int cellOwnerId = province.RebellionCell.OwnerId;
            int count = 0;
            for (int i = 0; i < province.Units.Count; i++)
            {
                if (province.Units[i].OwnerPlayerId != cellOwnerId) count++;
            }

            return count;
        }

        public static string GarrisonBreakdown(
            ProvinceState province,
            Func<int, PlayerProfile> getPlayer,
            int viewerPlayerId = ProvinceState.NeutralOwner)
        {
            if (province.Units.Count == 0) return string.Empty;

            var viewerFaction = getPlayer?.Invoke(viewerPlayerId)?.Faction;
            var playerIds = new List<int>();
            for (int i = 0; i < province.Units.Count; i++)
            {
                var unit = province.Units[i];
                var owner = getPlayer?.Invoke(unit.OwnerPlayerId);
                FactionType ownerFaction = owner?.Faction ?? unit.OriginalFaction;
                if (!ProvinceVisibility.IsUnitVisibleTo(province, unit, ownerFaction, viewerPlayerId, viewerFaction))
                {
                    continue;
                }

                int ownerId = unit.OwnerPlayerId;
                if (!playerIds.Contains(ownerId))
                {
                    playerIds.Add(ownerId);
                }
            }

            var lines = new List<string>(playerIds.Count);
            for (int p = 0; p < playerIds.Count; p++)
            {
                int ownerId = playerIds[p];
                int military = 0, militaryMovable = 0;
                int missionary = 0, missionaryMovable = 0;
                int trader = 0, traderMovable = 0;

                for (int u = 0; u < province.Units.Count; u++)
                {
                    var unit = province.Units[u];
                    if (unit.OwnerPlayerId != ownerId) continue;

                    switch (unit.Type)
                    {
                        case UnitType.RegularMilitary:
                            military++;
                            if (!unit.HasActed) militaryMovable++;
                            break;
                        case UnitType.Missionary:
                            missionary++;
                            if (!unit.HasActed) missionaryMovable++;
                            break;
                        case UnitType.Trader:
                            trader++;
                            if (!unit.HasActed) traderMovable++;
                            break;
                    }
                }

                var parts = new List<string>(3);
                if (military > 0) parts.Add($"{military} Military ({militaryMovable} movable)");
                if (missionary > 0) parts.Add($"{missionary} Missionary ({missionaryMovable} movable)");
                if (trader > 0) parts.Add($"{trader} Trader ({traderMovable} movable)");

                var owner = getPlayer(ownerId);
                string ownerLabel = owner != null ? NationName(owner) : $"P{ownerId}";
                lines.Add($"{ownerLabel}: {string.Join(", ", parts)}");
            }

            return string.Join("\n", lines);
        }

        public static string ProvinceMarkers(
            ProvinceState province,
            Func<int, PlayerProfile> getPlayer,
            int viewerPlayerId = ProvinceState.NeutralOwner)
        {
            var markers = new List<string>(4);

            for (int i = 0; i < province.ChurchOwnerIds.Count; i++)
            {
                int ownerId = province.ChurchOwnerIds[i];
                var owner = getPlayer(ownerId);
                string who = owner != null ? NationName(owner) : $"P{ownerId}";
                markers.Add($"Church ({who})");
            }

            for (int i = 0; i < province.PresenceTokens.Count; i++)
            {
                int ownerId = province.PresenceTokens[i].OwnerId;
                var owner = getPlayer(ownerId);
                string who = owner != null ? NationName(owner) : $"P{ownerId}";
                markers.Add($"Religious Presence ({who})");
            }

            var viewerFaction = getPlayer?.Invoke(viewerPlayerId)?.Faction;
            for (int i = 0; i < province.RebellionCells.Count; i++)
            {
                var cell = province.RebellionCells[i];
                if (!cell.IsOpenRebellion && cell.OwnerId != viewerPlayerId && viewerFaction != FactionType.Guerrillas)
                {
                    continue;
                }

                var owner = getPlayer(cell.OwnerId);
                string who = owner != null ? NationName(owner) : $"P{cell.OwnerId}";
                string state = cell.IsOpenRebellion ? "OPEN REBELLION" : "Undercover Cell";
                markers.Add($"{state} ({who})");
            }

            for (int i = 0; i < province.TradingPostOwnerIds.Count; i++)
            {
                int ownerId = province.TradingPostOwnerIds[i];
                var owner = getPlayer(ownerId);
                string who = owner != null ? NationName(owner) : $"P{ownerId}";
                markers.Add($"Trading Post ({who})");
            }

            return markers.Count == 0 ? string.Empty : $"Markers: {string.Join(" | ", markers)}";
        }

        public static string DivineConversionButton(int count, int available) =>
            available > 1 ? $"Convert Enemies ({count}/{available})" : "Convert Enemies";

        public static string ConversionTitle(ConversionReport report)
        {
            string label = string.IsNullOrWhiteSpace(report.ProvinceName)
                ? $"Province #{report.ProvinceId}"
                : report.ProvinceName;
            return $"Divine Conversion in {label}";
        }

        public static string ConversionSummary(ConversionReport report)
        {
            int diff = Math.Max(0, report.ZealotAssignedRoll - report.DefenderAssignedRoll);
            int cap = report.MissionariesExpended + 1;
            return
                $"Zealots take the higher roll ({report.ZealotAssignedRoll}) vs Defenders ({report.DefenderAssignedRoll}) (difference: {diff}, cap: {cap}).\n" +
                $"{report.MissionariesExpended} Missionary(s) expended; {report.ConvertedCount} enemy military unit(s) converted.";
        }
    }
}