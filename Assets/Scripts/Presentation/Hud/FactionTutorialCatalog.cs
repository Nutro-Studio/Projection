using System.Collections.Generic;
using Core.Combat;

namespace Presentation.Hud
{
    public readonly struct TutorialStep
    {
        public readonly string Title;
        public readonly string Body;

        public TutorialStep(string title, string body)
        {
            Title = title;
            Body = body;
        }
    }

    public static class FactionTutorialCatalog
    {
        private static readonly TutorialStep[] MilitantSteps =
        {
            new("1. Militant Doctrine",
                "You command an imperial military power. Expand your borders, fortify strategic provinces, and overpower rivals on the battlefield."),
            new("2. Forts & Territory VP",
                "Build Forts in your provinces for +1 VP and extra combat armor. At the end of each turn, you earn VP equal to half of your controlled provinces (rounded down)."),
            new("3. Hostile Suppression",
                "Use your armies to Crush Rebellions, Purge rival Churches (+1 VP), Remove foreign Presence, and Raid enemy Traders during war."),
            new("4. Diplomacy & Crisis",
                "Declare War before attacking landed rivals, or sign Open Borders to march through allied lands. Stay at 3+ provinces to avoid a forced Crisis.")
        };

        private static readonly TutorialStep[] ZealotSteps =
        {
            new("1. Zealot Doctrine",
                "You lead a missionary faith. Spread Religious Presence and construct Churches across the continent—even inside foreign realms."),
            new("2. Missionaries & Churches",
                "Recruit Missionaries (who ignore closed borders) to establish Presence, then build Churches for +2 VP, Church Tithes, and steady VP each turn."),
            new("3. Divine Power",
                "Use Divine Conversion to turn enemy soldiers to your side, or Consecrate a province with your army and Missionary to claim it outright."),
            new("4. Defending the Faith",
                "Recruit Zealot armies to guard your Churches against Inquisition, and purge rival faiths when competing Zealots threaten your lead.")
        };

        private static readonly TutorialStep[] GuildSteps =
        {
            new("1. Guild Doctrine",
                "You lead a mercantile network without starting territory. Build Trading Posts, run Caravans, and convert wealth into Victory Points."),
            new("2. Trading Posts & Caravans",
                "Build Trading Posts in owned or Open-Borders realms, recruit Traders, and send Caravans along 3+ province routes for Gold and +2 VP."),
            new("3. Gold, Escorts & Diplomacy",
                "Earn VP at turn end from your treasury reserves. Sign Open Borders for safe trade, and Hire Escort Units from co-located armies to protect Traders."),
            new("4. Hostile Buyouts & Survival",
                "Use Hostile Buyout to acquire unfortified provinces. Maintain at least 2 Trading Posts to avoid descending into Guerrillas.")
        };

        private static readonly TutorialStep[] GuerrillaSteps =
        {
            new("1. Guerrilla Doctrine",
                "You fight from the shadows. Plant Undercover Rebellion Cells in foreign provinces and strike when landed empires overextend."),
            new("2. Stealth & Rebellions",
                "Your undercover cells and units stay hidden from non-Guerrilla owners. Incite Open Rebellions (+2 VP) to seize provinces and disrupt rivals."),
            new("3. Asymmetric Warfare",
                "You are exempt from Diplomacy—cross any border, attack any army or missionary, and raid Guild Traders without declaring war."),
            new("4. Ascension",
                "If you control at least 5 provinces and 3 Open Rebellions, you may Ascend into a landed faction for a +10% VP bonus.")
        };

        public static IReadOnlyList<TutorialStep> GetSteps(FactionType faction) => faction switch
        {
            FactionType.Militants => MilitantSteps,
            FactionType.Zealots => ZealotSteps,
            FactionType.Guilds => GuildSteps,
            FactionType.Guerrillas => GuerrillaSteps,
            _ => MilitantSteps
        };
    }
}
