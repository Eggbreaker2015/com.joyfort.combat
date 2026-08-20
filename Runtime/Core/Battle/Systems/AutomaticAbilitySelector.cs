namespace Combat.Core.Battle
{
    internal readonly struct AutomaticAbilitySelection
    {
        public AutomaticAbilitySelection(
            int abilityIndex,
            EntityId target)
        {
            AbilityIndex = abilityIndex;
            Target = target;
        }

        public int AbilityIndex { get; }

        public EntityId Target { get; }
    }

    internal static class AutomaticAbilitySelector
    {
        public static bool TrySelect(
            BattleWorld world,
            EntityId source,
            AbilityComponent abilities,
            BattleTick tick,
            out AutomaticAbilitySelection selection)
        {
            return TrySelect(
                world,
                source,
                abilities,
                tick,
                maximumReadyCooldownTicks: 0,
                out selection);
        }

        public static bool TrySelectAfterCooldownTick(
            BattleWorld world,
            EntityId source,
            AbilityComponent abilities,
            BattleTick tick,
            out AutomaticAbilitySelection selection)
        {
            return TrySelect(
                world,
                source,
                abilities,
                tick,
                maximumReadyCooldownTicks: 1,
                out selection);
        }

        private static bool TrySelect(
            BattleWorld world,
            EntityId source,
            AbilityComponent abilities,
            BattleTick tick,
            int maximumReadyCooldownTicks,
            out AutomaticAbilitySelection selection)
        {
            for (var abilityIndex =
                    AbilityComponent.FirstSkillAbilityIndex;
                abilityIndex < abilities.Abilities.Count;
                abilityIndex++)
            {
                if (TrySelectTarget(
                        world,
                        source,
                        abilities.Abilities[abilityIndex],
                        tick,
                        maximumReadyCooldownTicks,
                        out EntityId target))
                {
                    selection = new AutomaticAbilitySelection(
                        abilityIndex,
                        target);
                    return true;
                }
            }

            if (abilities.Abilities.Count
                    > AbilityComponent.BasicAbilityIndex
                && TrySelectTarget(
                    world,
                    source,
                    abilities.Abilities[
                        AbilityComponent.BasicAbilityIndex],
                    tick,
                    maximumReadyCooldownTicks,
                    out EntityId basicTarget))
            {
                selection = new AutomaticAbilitySelection(
                    AbilityComponent.BasicAbilityIndex,
                    basicTarget);
                return true;
            }

            selection = default;
            return false;
        }

        private static bool TrySelectTarget(
            BattleWorld world,
            EntityId source,
            AbilityState ability,
            BattleTick tick,
            int maximumReadyCooldownTicks,
            out EntityId target)
        {
            if (ability.CooldownRemainingTicks > maximumReadyCooldownTicks
                || !ability.HasUsesRemaining)
            {
                target = default;
                return false;
            }

            return AbilityTargeting.TrySelectTarget(world, source, ability, out target)
                && AbilityActivationRules.IsSatisfied(world, tick, source, target, ability);
        }
    }
}
