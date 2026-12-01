using UnityEngine;

namespace Team5.Rebuild.Simulation
{
    public static class FlamethrowerRules
    {
        public const float TickInterval = .35f;
        // Lower than before: flamethrowers should threaten grouped squads, not instantly melt them.
        public const float DamagePerSecondMultiplier = .90f;

        public static bool IsFlame(TowerDefinition definition) => definition != null && !definition.IsWall &&
            definition.IsAoe && SquadCombatRules.IsCone(definition.Area);

        public static TowerDefinition FromAuthoredCone(TowerDefinition tower)
        {
            if (tower == null || tower.IsWall || !SquadCombatRules.IsCone(tower.Area) || tower.IsAoe) return tower;
            var damage = tower.Damage / tower.AttackInterval * DamagePerSecondMultiplier * TickInterval;
            return new TowerDefinition(tower.Id, tower.Position, tower.Range, damage, TickInterval,
                tower.TargetRule, tower.FootprintSize, tower.MaxHp, tower.Area, tower.AttackWidth,
                isAoe: true, goldBounty: tower.GoldBounty);
        }

        public static TowerDefinition ScaleDamage(TowerDefinition tower, float multiplier)
        {
            if (tower == null || Mathf.Approximately(multiplier, 1f)) return tower;
            return new TowerDefinition(tower.Id, tower.Position, tower.Range, tower.Damage * multiplier, tower.AttackInterval,
                tower.TargetRule, tower.FootprintSize, tower.MaxHp, tower.Area, tower.AttackWidth,
                isAoe: tower.IsAoe, goldBounty: tower.GoldBounty);
        }
    }
}
