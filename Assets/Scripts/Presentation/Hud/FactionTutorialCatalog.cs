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
            new("2. Forts, Captures & Territory VP",
                "Build Forts for +1 VP and extra armor, and capture enemy provinces for +2 VP (neutral captures give 0 VP). At turn end, earn 1 VP at 3 provinces, or 1 VP per 5 controlled provinces at 5+."),
            new("3. Hostile Suppression",
                "Crush Open Rebellions (+2 VP, imposing a 3-turn cell cooldown), Purge rival Churches (+1 VP), and Remove foreign Presence. Stationed armies also raise enemy Rebel Cell cost (+1G per 2 units)."),
            new("4. Diplomacy & Crisis",
                "Declare War before attacking landed rivals, or sign Open Borders to march through allied lands. Stay at 3+ provinces to avoid a forced Crisis.")
        };

        private static readonly TutorialStep[] ZealotSteps =
        {
            new("1. Zealot Doctrine",
                "You lead a missionary faith. Spread Religious Presence and construct Churches across the continent—even inside foreign realms."),
            new("2. Missionaries, Churches & VP",
                "Recruit Missionaries (who ignore closed borders) to Consecrate provinces, then build Churches (+1 VP in own lands, +2 VP in foreign lands) for Church Tithes. Earn 1 VP at 3 scoring Presence provinces, or floor((count + 1) / 2) VP at 4+."),
            new("3. Divine Power",
                "Use Place Presence (Missionary) to establish Religious Presence in non-neutral provinces, and Divine Conversion to turn co-located enemy soldiers to your side."),
            new("4. Defending the Faith",
                "Recruit Zealot armies to guard your Churches against Inquisition, crush rebellions, and purge rival faiths when competing Zealots threaten your lead.")
        };

        private static readonly TutorialStep[] GuildSteps =
        {
            new("1. Guild Doctrine",
                "You lead a mercantile network without starting territory. Build Trading Posts, run Caravans, and convert wealth into Victory Points."),
            new("2. Trading Posts & Caravans",
                "Build Trading Posts in owned or Open-Borders realms (+2 VP after your free starting posts), recruit Traders, and send Caravans along 3+ province routes for Gold and +1 VP."),
            new("3. Gold, Escorts & Diplomacy",
                "At turn end, earn VP from Trading Posts (count + 2 VP at 3+, or floor(count / 2) below 3), Banked Gold (+1 VP per 21G, up to +10 VP), and completed 3+ province Caravans. Sign Open Borders and Hire Escorts to protect Traders."),
            new("4. Hostile Buyouts & Survival",
                "Use Hostile Buyout to acquire unfortified provinces. Keep at least 2 Trading Posts (and avoid dropping below 3 provinces once reached) to prevent Crisis collapse.")
        };

        private static readonly TutorialStep[] GuerrillaSteps =
        {
            new("1. Guerrilla Doctrine",
                "You fight from the shadows. Plant Undercover Rebellion Cells in foreign provinces and strike when landed empires overextend."),
            new("2. Stealth, Costs & Rebellions",
                "Undercover cells and units stay hidden from non-Guerrillas. Cell cost doubles with a Church and rises by +1G per 2 stationed owner military units; Martial Law blocks new cells for 3 turns. Incite Open Rebellions (+1 VP plus +1 VP per destroyed enemy asset) and earn 1 VP at 1 active rebellion, or 1 VP per 2 at 2+."),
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
