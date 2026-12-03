using System;
using System.Collections.Generic;

namespace Core.Combat
{
    public class RootCombatService : ICombatService
    {
        private readonly IDiceRoller _diceRoller;

        public RootCombatService(IDiceRoller diceRoller)
        {
            _diceRoller = diceRoller ?? throw new ArgumentNullException(nameof(diceRoller));
        }

        public CombatResult ResolveBattle(CombatContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (context.Attackers.Count == 0 || context.Defenders.Count == 0)
            {
                throw new InvalidOperationException("Combat requires at least one unit on both sides.");
            }

            // 1. Roll 3d4 for both sides (Root-style d4 [0-3], Sum Range: 0-9)
            var (a1, a2, a3) = _diceRoller.Roll3D4();
            var (d1, d2, d3) = _diceRoller.Roll3D4();
            int rollSumA = a1 + a2 + a3;
            int rollSumB = d1 + d2 + d3;

            // 2. Hit Allocation: Higher sum -> Attacker, Lower sum -> Defender
            int attackerAssigned = Math.Max(rollSumA, rollSumB);
            int defenderAssigned = Math.Min(rollSumA, rollSumB);

            // 3. Root Cap Rule: Hits cannot exceed surviving unit count (non-combatants deal 0 damage)
            int attackerEffectiveHits = Math.Min(attackerAssigned, context.Attackers.Count);
            int defenderEffectiveHits = context.DefenderDealsNoDamage
                ? 0
                : Math.Min(defenderAssigned, context.Defenders.Count);

            // 4. Resolve Fortification Armor (+1 HP + 0.5 per adjacent owned fort, rounded down, capped at 3 HP total)
            bool fortArmorActive = context.DefenderHasFort && context.DefenderReceivesFortBonus;
            int fortArmorBonus = fortArmorActive ? Math.Min(2, 1 + (Math.Max(0, context.DefenderAdjacentFortCount) / 2)) : 0;
            var (survivingDefenders, defenderCasualties) = ApplyHitsToArmy(
                context.Defenders,
                attackerEffectiveHits,
                fortArmorBonus: fortArmorBonus
            );

            var (survivingAttackers, attackerCasualties) = ApplyHitsToArmy(
                context.Attackers,
                defenderEffectiveHits,
                fortArmorBonus: 0
            );

            // 5. Casualties & Retreat:
            // If all defenders are wiped out and attackers survive, the province falls.
            // Otherwise, higher net losses retreats and the defender wins ties.
            bool defenderWipedOut = survivingDefenders.Count == 0 && survivingAttackers.Count > 0;
            bool defenderRetreats = defenderWipedOut || defenderCasualties > attackerCasualties;
            bool attackerRetreats = !defenderRetreats;

            return new CombatResult(
                AttackerRawSum: rollSumA,
                DefenderRawSum: rollSumB,
                AttackerAssignedRoll: attackerAssigned,
                DefenderAssignedRoll: defenderAssigned,
                AttackerEffectiveHits: attackerEffectiveHits,
                DefenderEffectiveHits: defenderEffectiveHits,
                SurvivingAttackers: survivingAttackers,
                SurvivingDefenders: survivingDefenders,
                AttackerMustRetreat: attackerRetreats,
                DefenderMustRetreat: defenderRetreats,
                AttackerRolls: (a1, a2, a3),
                DefenderRolls: (d1, d2, d3)
            );
        }

        private static (List<UnitInstance> SurvivingUnits, int Casualties) ApplyHitsToArmy(
            IReadOnlyList<UnitInstance> units,
            int incomingHits,
            int fortArmorBonus)
        {
            int count = units.Count;
            int hitsLeft = incomingHits;
            int casualties = 0;

            var surviving = new List<UnitInstance>(count);

            for (int i = 0; i < count; i++)
            {
                var unit = units[i];
                int maxHp = fortArmorBonus > 0 ? 1 + fortArmorBonus : unit.MaxHp;
                int currentHp = fortArmorBonus > 0 ? 1 + fortArmorBonus : unit.CurrentHp;

                if (hitsLeft > 0)
                {
                    int damageApplied = Math.Min(currentHp, hitsLeft);
                    currentHp -= damageApplied;
                    hitsLeft -= damageApplied;
                }

                if (currentHp > 0)
                {
                    surviving.Add(unit with { MaxHp = maxHp, CurrentHp = currentHp });
                }
                else
                {
                    casualties++;
                }
            }

            return (surviving, casualties);
        }
    }
}