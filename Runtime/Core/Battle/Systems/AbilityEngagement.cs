namespace Combat.Core.Battle
{
    internal static class AbilityEngagement
    {
        public static bool TryGetEnemyMovementRange(
            BattleWorld world,
            EntityId source,
            EntityId enemyTarget,
            AbilityComponent abilities,
            BattleTick tick,
            out BattleScalar range)
        {
            for (var i = AbilityComponent.FirstSkillAbilityIndex; i < abilities.Abilities.Count; i++)
            {
                AbilityState ability = abilities.Abilities[i];
                if (ability.CooldownRemainingTicks <= 1
                    && CanEngageEnemy(
                        world,
                        source,
                        enemyTarget,
                        ability,
                        tick))
                {
                    range = ability.Range;
                    return true;
                }
            }

            if (abilities.Abilities.Count > AbilityComponent.BasicAbilityIndex)
            {
                AbilityState basic =
                    abilities.Abilities[AbilityComponent.BasicAbilityIndex];
                if (CanEngageEnemy(
                        world,
                        source,
                        enemyTarget,
                        basic,
                        tick))
                {
                    range = basic.Range;
                    return true;
                }
            }

            range = BattleScalar.Zero;
            return false;
        }

        private static bool CanEngageEnemy(
            BattleWorld world,
            EntityId source,
            EntityId enemyTarget,
            AbilityState ability,
            BattleTick tick)
        {
            return ability.TargetSelection
                       == AbilityTargetSelection.CurrentEnemyTarget
                && ability.HasUsesRemaining
                && world.PositionComponents.TryGet(
                    source,
                    out PositionComponent sourcePosition)
                && world.PositionComponents.TryGet(
                    enemyTarget,
                    out PositionComponent targetPosition)
                && AbilityTargeting.HasRequiredInitialLineOfSight(
                    world,
                    sourcePosition.Position,
                    targetPosition.Position,
                    ability)
                && AbilityActivationRules.IsSatisfied(
                    world,
                    tick,
                    source,
                    enemyTarget,
                    ability);
        }
    }
}
