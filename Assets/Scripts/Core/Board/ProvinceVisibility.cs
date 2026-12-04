using System.Collections.Generic;
using Core.Combat;
using Core.Crisis;

namespace Core.Board
{
    public static class ProvinceVisibility
    {
        public static bool HasOpenRebellion(ProvinceState province, int playerId) =>
            province.HasOpenRebellionOwnedBy(playerId);

        public static bool IsGuerrillaHiddenInProvince(
            ProvinceState province,
            int ownerPlayerId,
            FactionType ownerFaction,
            int viewerPlayerId,
            FactionType? viewerFaction = null)
        {
            if (ownerFaction != FactionType.Guerrillas) return false;
            if (ownerPlayerId == viewerPlayerId) return false;
            if (viewerFaction == FactionType.Guerrillas) return false;
            return !HasOpenRebellion(province, ownerPlayerId);
        }

        public static bool IsUnitVisibleTo(
            ProvinceState province,
            UnitInstance unit,
            FactionType ownerFaction,
            int viewerPlayerId,
            FactionType? viewerFaction = null) =>
            !IsGuerrillaHiddenInProvince(province, unit.OwnerPlayerId, ownerFaction, viewerPlayerId, viewerFaction);

        public static bool HasAdjacentTradingPost(
            IReadOnlyList<ProvinceState> provinces,
            int provinceId,
            int playerId)
        {
            if (provinceId < 0 || provinceId >= provinces.Count) return false;

            var neighbours = provinces[provinceId].Neighbours;
            for (int i = 0; i < neighbours.Count; i++)
            {
                int neighbourId = neighbours[i];
                if (neighbourId >= 0 && neighbourId < provinces.Count
                    && provinces[neighbourId].HasTradingPostOwnedBy(playerId))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
