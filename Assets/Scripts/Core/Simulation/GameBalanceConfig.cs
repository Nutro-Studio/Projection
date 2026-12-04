namespace Core.Simulation
{
    public sealed class GameBalanceConfig
    {
        public static GameBalanceConfig Default { get; } = new();

        public int StartingGold { get; init; } = 10;
        public int UnitCost { get; init; } = 3;
        public int GuildUnitCost { get; init; } = 4;
        public int ZealotUnitCost { get; init; } = 4;
        public int MissionaryCost { get; init; } = 3;
        public int TraderCost { get; init; } = 2;
        public int ChurchCost { get; init; } = 4;
        public int ChurchTithe { get; init; } = 1;
        public int RebellionCellCost { get; init; } = 2;
        public int ConversionLimit { get; init; } = 2;
        public int VictoryPointsPerProvince { get; init; } = 1;
        public int TradingPostCost { get; init; } = 4;
        public int StartingTradingPostCount { get; init; } = 2;
        public int CaravanBaseGainPerProvince { get; init; } = 2;
        public int CaravanTransitToll { get; init; } = 1;
        public int CaravanMinTraversedForVp { get; init; } = 3;
        public int HostileBuyoutBaseCost { get; init; } = 6;
        public int HostileBuyoutUnitPremium { get; init; } = 2;
        public int HostileBuyoutBuildingPremium { get; init; } = 2;
        public int DefaultLevyPrice { get; init; } = 3;
        public int LevyDurationTurns { get; init; } = 5;
        public int FortCost { get; init; } = 5;
        public int BuildFortVp { get; init; } = 1;
        public int CaptureOrCrushRebellionVp { get; init; } = 2;
        public int BuildChurchVp { get; init; } = 2;
        public int DefendRebellionVp { get; init; } = 2;

        public int VictoryPointsThreshold { get; init; } = 50;
        public int BaseActionPoints { get; init; } = 4;
        public int CrisisProvinceThreshold { get; init; } = 3;
        public int AscensionProvinceThreshold { get; init; } = 5;
        public int AscensionOpenRebellionThreshold { get; init; } = 3;

        public int DiplomacyDurationTurns { get; init; } = 5;
        public int MartialLawRebellionCooldownTurns { get; init; } = 3;
        public int EmbargoCompensationPercent { get; init; } = 40;
        public int SingleRealmCaravanSharePercent { get; init; } = 20;
        public int EmbargoedOwnRealmProfitPenaltyPercent { get; init; } = 50;

        public GameBalanceConfig WithSpeed(int baseActionPoints, int victoryPointsThreshold) => new()
        {
            StartingGold = StartingGold,
            UnitCost = UnitCost,
            GuildUnitCost = GuildUnitCost,
            ZealotUnitCost = ZealotUnitCost,
            MissionaryCost = MissionaryCost,
            TraderCost = TraderCost,
            ChurchCost = ChurchCost,
            ChurchTithe = ChurchTithe,
            RebellionCellCost = RebellionCellCost,
            ConversionLimit = ConversionLimit,
            VictoryPointsPerProvince = VictoryPointsPerProvince,
            TradingPostCost = TradingPostCost,
            StartingTradingPostCount = StartingTradingPostCount,
            CaravanBaseGainPerProvince = CaravanBaseGainPerProvince,
            CaravanTransitToll = CaravanTransitToll,
            CaravanMinTraversedForVp = CaravanMinTraversedForVp,
            HostileBuyoutBaseCost = HostileBuyoutBaseCost,
            HostileBuyoutUnitPremium = HostileBuyoutUnitPremium,
            HostileBuyoutBuildingPremium = HostileBuyoutBuildingPremium,
            DefaultLevyPrice = DefaultLevyPrice,
            LevyDurationTurns = LevyDurationTurns,
            FortCost = FortCost,
            BuildFortVp = BuildFortVp,
            CaptureOrCrushRebellionVp = CaptureOrCrushRebellionVp,
            BuildChurchVp = BuildChurchVp,
            DefendRebellionVp = DefendRebellionVp,
            VictoryPointsThreshold = victoryPointsThreshold,
            BaseActionPoints = baseActionPoints,
            CrisisProvinceThreshold = CrisisProvinceThreshold,
            AscensionProvinceThreshold = AscensionProvinceThreshold,
            AscensionOpenRebellionThreshold = AscensionOpenRebellionThreshold,
            DiplomacyDurationTurns = DiplomacyDurationTurns,
            MartialLawRebellionCooldownTurns = MartialLawRebellionCooldownTurns,
            EmbargoCompensationPercent = EmbargoCompensationPercent,
            SingleRealmCaravanSharePercent = SingleRealmCaravanSharePercent,
            EmbargoedOwnRealmProfitPenaltyPercent = EmbargoedOwnRealmProfitPenaltyPercent
        };
    }
}