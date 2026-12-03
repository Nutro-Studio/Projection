using System;
using System.Collections.Generic;
using Core.Combat;

namespace Core.Board
{
    public sealed class ProvinceState
    {
        public const int NeutralOwner = -1;
        public const int NoChurch = -1;
        public const int NoTradingPost = -1;

        public int Id { get; }
        public string Name { get; }
        public bool HasFort { get; }
        public IReadOnlyList<int> Neighbours { get; }
        public int OwnerId { get; }
        public IReadOnlyList<UnitInstance> Units { get; }
        public IReadOnlyList<int> ChurchOwnerIds { get; }
        public IReadOnlyList<int> TradingPostOwnerIds { get; }
        public IReadOnlyList<ReligiousPresenceToken> PresenceTokens { get; }
        public IReadOnlyList<RebellionCell> RebellionCells { get; }

        public bool HasChurch => ChurchOwnerIds.Count > 0;
        public int ChurchOwnerId => ChurchOwnerIds.Count > 0 ? ChurchOwnerIds[0] : NoChurch;
        public bool HasTradingPost => TradingPostOwnerIds.Count > 0;
        public int TradingPostOwnerId => TradingPostOwnerIds.Count > 0 ? TradingPostOwnerIds[0] : NoTradingPost;
        public ReligiousPresenceToken PresenceToken => PresenceTokens.Count > 0 ? PresenceTokens[0] : null;
        public RebellionCell RebellionCell => RebellionCells.Count > 0 ? RebellionCells[0] : null;

        public ProvinceState(
            int id,
            string name,
            bool hasFort,
            IReadOnlyList<int> neighbours,
            int ownerId,
            IReadOnlyList<UnitInstance> units,
            int churchOwnerId = NoChurch,
            ReligiousPresenceToken presenceToken = null,
            RebellionCell rebellionCell = null,
            int tradingPostOwnerId = NoTradingPost)
            : this(
                id,
                name,
                hasFort,
                neighbours,
                ownerId,
                units,
                churchOwnerId != NoChurch ? new[] { churchOwnerId } : Array.Empty<int>(),
                presenceToken != null ? new[] { presenceToken } : Array.Empty<ReligiousPresenceToken>(),
                rebellionCell != null ? new[] { rebellionCell } : Array.Empty<RebellionCell>(),
                tradingPostOwnerId != NoTradingPost ? new[] { tradingPostOwnerId } : Array.Empty<int>())
        {
        }

        public ProvinceState(
            int id,
            string name,
            bool hasFort,
            IReadOnlyList<int> neighbours,
            int ownerId,
            IReadOnlyList<UnitInstance> units,
            IReadOnlyList<int> churchOwnerIds,
            IReadOnlyList<ReligiousPresenceToken> presenceTokens,
            IReadOnlyList<RebellionCell> rebellionCells,
            IReadOnlyList<int> tradingPostOwnerIds)
        {
            Id = id;
            Name = name;
            HasFort = hasFort;
            Neighbours = neighbours;
            OwnerId = ownerId;
            Units = units;
            ChurchOwnerIds = churchOwnerIds ?? Array.Empty<int>();
            PresenceTokens = presenceTokens ?? Array.Empty<ReligiousPresenceToken>();
            RebellionCells = rebellionCells ?? Array.Empty<RebellionCell>();
            TradingPostOwnerIds = tradingPostOwnerIds ?? Array.Empty<int>();
        }

        public bool HasChurchOwnedBy(int playerId)
        {
            for (int i = 0; i < ChurchOwnerIds.Count; i++)
            {
                if (ChurchOwnerIds[i] == playerId) return true;
            }

            return false;
        }

        public bool HasTradingPostOwnedBy(int playerId)
        {
            for (int i = 0; i < TradingPostOwnerIds.Count; i++)
            {
                if (TradingPostOwnerIds[i] == playerId) return true;
            }

            return false;
        }

        public bool HasPresenceOwnedBy(int playerId)
        {
            for (int i = 0; i < PresenceTokens.Count; i++)
            {
                if (PresenceTokens[i].OwnerId == playerId) return true;
            }

            return false;
        }

        public RebellionCell GetRebellionCell(int playerId)
        {
            for (int i = 0; i < RebellionCells.Count; i++)
            {
                if (RebellionCells[i].OwnerId == playerId) return RebellionCells[i];
            }

            return null;
        }

        public bool HasOpenRebellionOwnedBy(int playerId)
        {
            var cell = GetRebellionCell(playerId);
            return cell != null && cell.IsOpenRebellion;
        }

        public ProvinceState WithName(string name) =>
            new(Id, name, HasFort, Neighbours, OwnerId, Units, ChurchOwnerIds, PresenceTokens, RebellionCells,
                TradingPostOwnerIds);

        public ProvinceState WithOccupation(int ownerId, IReadOnlyList<UnitInstance> units) =>
            new(Id, Name, HasFort, Neighbours, ownerId, units, ChurchOwnerIds, PresenceTokens, RebellionCells,
                TradingPostOwnerIds);

        public ProvinceState WithUnits(IReadOnlyList<UnitInstance> units) =>
            new(Id, Name, HasFort, Neighbours, OwnerId, units, ChurchOwnerIds, PresenceTokens, RebellionCells,
                TradingPostOwnerIds);

        public ProvinceState WithChurch(int churchOwnerId) =>
            WithChurches(churchOwnerId != NoChurch ? new[] { churchOwnerId } : Array.Empty<int>());

        public ProvinceState WithChurches(IReadOnlyList<int> churchOwnerIds) =>
            new(Id, Name, HasFort, Neighbours, OwnerId, Units, churchOwnerIds, PresenceTokens, RebellionCells,
                TradingPostOwnerIds);

        public ProvinceState WithAddedChurch(int ownerId)
        {
            if (ownerId == NoChurch || HasChurchOwnedBy(ownerId)) return this;
            var list = new List<int>(ChurchOwnerIds.Count + 1);
            for (int i = 0; i < ChurchOwnerIds.Count; i++) list.Add(ChurchOwnerIds[i]);
            list.Add(ownerId);
            return WithChurches(list);
        }

        public ProvinceState WithoutChurch(int ownerId)
        {
            if (!HasChurchOwnedBy(ownerId)) return this;
            var list = new List<int>(ChurchOwnerIds.Count);
            for (int i = 0; i < ChurchOwnerIds.Count; i++)
            {
                if (ChurchOwnerIds[i] != ownerId) list.Add(ChurchOwnerIds[i]);
            }

            return WithChurches(list);
        }

        public ProvinceState WithTradingPost(int tradingPostOwnerId) =>
            WithTradingPosts(tradingPostOwnerId != NoTradingPost ? new[] { tradingPostOwnerId } : Array.Empty<int>());

        public ProvinceState WithTradingPosts(IReadOnlyList<int> tradingPostOwnerIds) =>
            new(Id, Name, HasFort, Neighbours, OwnerId, Units, ChurchOwnerIds, PresenceTokens, RebellionCells,
                tradingPostOwnerIds);

        public ProvinceState WithAddedTradingPost(int ownerId)
        {
            if (ownerId == NoTradingPost || HasTradingPostOwnedBy(ownerId)) return this;
            var list = new List<int>(TradingPostOwnerIds.Count + 1);
            for (int i = 0; i < TradingPostOwnerIds.Count; i++) list.Add(TradingPostOwnerIds[i]);
            list.Add(ownerId);
            return WithTradingPosts(list);
        }

        public ProvinceState WithoutTradingPost(int ownerId)
        {
            if (!HasTradingPostOwnedBy(ownerId)) return this;
            var list = new List<int>(TradingPostOwnerIds.Count);
            for (int i = 0; i < TradingPostOwnerIds.Count; i++)
            {
                if (TradingPostOwnerIds[i] != ownerId) list.Add(TradingPostOwnerIds[i]);
            }

            return WithTradingPosts(list);
        }

        public ProvinceState WithPresence(ReligiousPresenceToken presenceToken) =>
            WithPresenceTokens(presenceToken != null ? new[] { presenceToken } : Array.Empty<ReligiousPresenceToken>());

        public ProvinceState WithPresenceTokens(IReadOnlyList<ReligiousPresenceToken> presenceTokens) =>
            new(Id, Name, HasFort, Neighbours, OwnerId, Units, ChurchOwnerIds, presenceTokens, RebellionCells,
                TradingPostOwnerIds);

        public ProvinceState WithAddedPresence(int ownerId)
        {
            if (HasPresenceOwnedBy(ownerId)) return this;
            var list = new List<ReligiousPresenceToken>(PresenceTokens.Count + 1);
            for (int i = 0; i < PresenceTokens.Count; i++) list.Add(PresenceTokens[i]);
            list.Add(new ReligiousPresenceToken(ownerId));
            return WithPresenceTokens(list);
        }

        public ProvinceState WithoutPresence(int ownerId)
        {
            if (!HasPresenceOwnedBy(ownerId)) return this;
            var list = new List<ReligiousPresenceToken>(PresenceTokens.Count);
            for (int i = 0; i < PresenceTokens.Count; i++)
            {
                if (PresenceTokens[i].OwnerId != ownerId) list.Add(PresenceTokens[i]);
            }

            return WithPresenceTokens(list);
        }

        public ProvinceState WithRebellionCell(RebellionCell rebellionCell) =>
            WithRebellionCells(rebellionCell != null ? new[] { rebellionCell } : Array.Empty<RebellionCell>());

        public ProvinceState WithRebellionCells(IReadOnlyList<RebellionCell> rebellionCells) =>
            new(Id, Name, HasFort, Neighbours, OwnerId, Units, ChurchOwnerIds, PresenceTokens, rebellionCells,
                TradingPostOwnerIds);

        public ProvinceState WithUpsertedRebellionCell(RebellionCell cell)
        {
            if (cell == null) return this;
            var list = new List<RebellionCell>(RebellionCells.Count + 1);
            bool replaced = false;
            for (int i = 0; i < RebellionCells.Count; i++)
            {
                if (RebellionCells[i].OwnerId == cell.OwnerId)
                {
                    list.Add(cell);
                    replaced = true;
                }
                else
                {
                    list.Add(RebellionCells[i]);
                }
            }

            if (!replaced) list.Add(cell);
            return WithRebellionCells(list);
        }

        public ProvinceState WithoutRebellionCell(int ownerId)
        {
            if (GetRebellionCell(ownerId) == null) return this;
            var list = new List<RebellionCell>(RebellionCells.Count);
            for (int i = 0; i < RebellionCells.Count; i++)
            {
                if (RebellionCells[i].OwnerId != ownerId) list.Add(RebellionCells[i]);
            }

            return WithRebellionCells(list);
        }

        public ProvinceState WithFort(bool hasFort) =>
            new(Id, Name, hasFort, Neighbours, OwnerId, Units, ChurchOwnerIds, PresenceTokens, RebellionCells,
                TradingPostOwnerIds);

        public bool IsAdjacentTo(int provinceId)
        {
            for (int i = 0; i < Neighbours.Count; i++)
            {
                if (Neighbours[i] == provinceId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
