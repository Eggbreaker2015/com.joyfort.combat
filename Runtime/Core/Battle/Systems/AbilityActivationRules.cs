namespace Combat.Core.Battle
{
    internal static class AbilityActivationRules
    {
        public static bool IsSatisfied(
            BattleWorld world,
            BattleTick tick,
            EntityId source,
            EntityId target,
            AbilityState ability)
        {
            return BattleConditionProgramEvaluator.Evaluate(
                ability.ActivationCondition,
                new BattleConditionEvaluationContext(
                    world,
                    tick,
                    owner: source,
                    source: source,
                    target: target,
                    effectContext: default));
        }
    }
}
