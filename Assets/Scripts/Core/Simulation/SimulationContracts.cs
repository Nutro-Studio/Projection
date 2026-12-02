using System.Collections.Generic;
using Core.Combat;

namespace Core.Simulation
{
    public sealed record UnitMovementReport(int PlayerId, UnitType PrimaryUnitType, IReadOnlyList<int> Path);

    public enum SetupPhase
    {
        MilitantCapital,
        ZealotCapital,
        GuerrillaCell,
        GuildTradingPost,
        GuildTrader,
        Completed
    }

    public enum ActionResult
    {
        Ok,
        GameOver,
        SetupInProgress,
        InvalidSetupTarget,
        NotYourProvince,
        NoUnits,
        NotEnoughGold,
        NotAdjacent,
        UnitsAlreadyMoved,
        NoUnitsSelected,
        InvalidUnitSelection,
        NoActionPoints,
        WrongFaction,
        NoMissionary,
        NoTrader,
        AlreadyBuilt,
        NoMilitaryUnits,
        NoTargetUnits,
        NoRebellionCell,
        NothingToPurge,
        InvalidBattleTarget,
        InvalidRulesetShift,
        ProvinceFortified,
        InvalidCaravanPath,
        TraderCapReached,
        TargetEmbargoed,
        NotEmbargoed,
        CaravanAlreadyAssigned,
        TraderEscorted,
        AdjacentTradingPost,
        NeutralProvince,
        NoReligiousPresence,
        RebellionCellLimitReached
    }
}