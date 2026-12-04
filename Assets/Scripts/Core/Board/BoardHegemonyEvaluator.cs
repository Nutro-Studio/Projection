using System;
using System.Collections.Generic;
using Core.Combat;
using Core.Crisis;

namespace Core.Board
{
    public static class BoardHegemonyEvaluator
    {
        /// <summary>
        /// Calculates total Root-style strength points for a player in a province:
        /// each RegularMilitary unit = 1, and if the player has at least 1 military unit there,
        /// Fort (if owned by player) = 1 and Church (if owned by player) = 1.
        /// </summary>
        public static int CalculateStrength(ProvinceState province, int playerId) =>
            CalculateStrength(province, playerId, null);

        public static int CalculateStrength(
            ProvinceState province,
            int playerId,
            IReadOnlyList<ProvinceState> allProvinces)
        {
            int military = 0;
            var units = province.Units;

            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                if (unit.OwnerPlayerId == playerId && unit.Type == UnitType.RegularMilitary)
                {
                    military++;
                }
            }

            if (military == 0)
            {
                return 0;
            }

            int strength = military;

            if (province.HasFort && province.OwnerId == playerId)
            {
                int adjacentOwnedForts = 0;
                if (allProvinces != null)
                {
                    for (int i = 0; i < province.Neighbours.Count; i++)
                    {
                        int nId = province.Neighbours[i];
                        if (nId >= 0 && nId < allProvinces.Count)
                        {
                            var neighbour = allProvinces[nId];
                            if (neighbour.OwnerId == playerId && neighbour.HasFort)
                            {
                                adjacentOwnedForts++;
                            }
                        }
                    }
                }

                strength += 1 + (adjacentOwnedForts / 2);
            }

            if (province.HasChurchOwnedBy(playerId))
            {
                strength++;
            }

            return strength;
        }

        /// <summary>
        /// Dynamically evaluates Province Hegemony via strict majority of total strength points.
        /// Ties yield NeutralOwner; zero strength preserves existing ownership.
        /// </summary>
        public static ProvinceState Evaluate(
            ProvinceState province,
            IReadOnlyList<PlayerProfile> players,
            Func<int, int, bool> canCaptureFromOwner = null,
            IReadOnlyList<ProvinceState> allProvinces = null)
        {
            int bestPlayerId = ProvinceState.NeutralOwner;
            int bestStrength = 0;
            bool isTie = false;

            for (int p = 0; p < players.Count; p++)
            {
                var player = players[p];
                int playerId = player.PlayerId;
                if (player.Faction == FactionType.Guerrillas
                    && !ProvinceVisibility.HasOpenRebellion(province, playerId))
                {
                    continue;
                }

                if (canCaptureFromOwner != null
                    && province.OwnerId != ProvinceState.NeutralOwner
                    && playerId != province.OwnerId
                    && !canCaptureFromOwner(playerId, province.OwnerId))
                {
                    continue;
                }

                int strength = CalculateStrength(province, playerId, allProvinces);

                if (strength > bestStrength)
                {
                    bestStrength = strength;
                    bestPlayerId = playerId;
                    isTie = false;
                }
                else if (strength > 0 && strength == bestStrength)
                {
                    isTie = true;
                }
            }

            if (bestStrength == 0)
            {
                return province;
            }

            int newOwnerId = isTie ? ProvinceState.NeutralOwner : bestPlayerId;
            return newOwnerId == province.OwnerId
                ? province
                : province.WithOccupation(newOwnerId, province.Units);
        }
    }
}