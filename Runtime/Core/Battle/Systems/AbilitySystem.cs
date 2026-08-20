using System.Collections.Generic;
using Combat.Foundation.Events;

namespace Combat.Core.Battle
{
    internal static class AbilitySystem
    {
        public static void Run(BattleWorld world)
        {
            Run(world, null, null, default);
        }

        public static void Run(BattleWorld world, EventBuffer<BattleEvent> events, EventSequence eventSequence, BattleTick tick)
        {
            IReadOnlyList<EntityId> entities = world.UnitComponents.Entities;
            for (var i = 0; i < entities.Count; i++)
            {
                EntityId entity = entities[i];
                if (!world.IsBattlefieldActiveUnit(entity)
                    || !world.AbilityComponents.TryGet(entity, out AbilityComponent abilities)
                    || abilities.Abilities.Count == 0)
                {
                    continue;
                }

                AbilityComponent updatedAbilities = abilities.TickCooldowns(out bool changedCooldown);

                if (UnitControlRules.CanStartAction(world, entity))
                {
                    if (UnitOrderFilters.TryGetActionRequest(
                            world,
                            entity,
                            out UnitActionRequestComponent request))
                    {
                        TryQueueRequestedAbility(
                            world,
                            entity,
                            updatedAbilities,
                            request,
                            events,
                            eventSequence,
                            tick);
                    }
                    else if (UnitOrderFilters.AllowsAutomaticEngagement(
                            world,
                            entity)
                        && AutomaticAbilitySelector.TrySelect(
                            world,
                            entity,
                            updatedAbilities,
                            tick,
                            out AutomaticAbilitySelection selection))
                    {
                        QueueAbility(
                            world,
                            entity,
                            selection.Target,
                            selection.AbilityIndex,
                            events,
                            eventSequence,
                            tick);
                    }
                }

                if (changedCooldown)
                {
                    world.AbilityComponents.Set(entity, updatedAbilities);
                }
            }
        }

        private static bool TryQueueRequestedAbility(
            BattleWorld world,
            EntityId entity,
            AbilityComponent abilities,
            UnitActionRequestComponent request,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            int abilityIndex = request.AbilityIndex;
            if (abilityIndex < 0 || abilityIndex >= abilities.Abilities.Count)
            {
                return false;
            }

            AbilityState ability = abilities.Abilities[abilityIndex];
            if (ability.CooldownRemainingTicks > 0
                || !ability.HasUsesRemaining
                || !AbilityTargeting.IsValidExplicitTarget(
                    world,
                    entity,
                    request.Target,
                    ability)
                || !AbilityActivationRules.IsSatisfied(
                    world,
                    tick,
                    entity,
                    request.Target,
                    ability))
            {
                return false;
            }

            QueueAbility(
                world,
                entity,
                request.Target,
                abilityIndex,
                events,
                eventSequence,
                tick);
            return true;
        }

        private static void QueueAbility(
            BattleWorld world,
            EntityId entity,
            EntityId target,
            int abilityIndex,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (UnitControlRules.CanTurn(world, entity))
            {
                world.TryFaceUnitTowards(entity, target, events, eventSequence, tick);
            }

            world.CommandBuffer.QueueAction(BattleActionCommand.UseAbility(entity, target, abilityIndex));
        }
    }
}
