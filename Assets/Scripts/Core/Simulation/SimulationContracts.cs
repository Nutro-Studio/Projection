namespace Core.Simulation
{
    public enum SetupPhase
    {
        MilitantCapital,
        ZealotCapital,
        GuerrillaCell,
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
        TraderEscorted
    }
}