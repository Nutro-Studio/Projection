namespace Core.Simulation
{
    public sealed record WarRelation(bool IsAtWar, int StartedTurn, int LastTruceTurn)
    {
        public static WarRelation None { get; } = new(false, 0, -1000);
    }

    public sealed record OpenBordersAgreement(bool IsActive, int SignedTurn, int LastRepealedTurn)
    {
        public static OpenBordersAgreement None { get; } = new(false, 0, -1000);
    }

    public sealed record EmbargoAgreement(bool IsActive, int StartedTurn, int LastRepealedTurn)
    {
        public static EmbargoAgreement None { get; } = new(false, 0, -1000);
    }
}
