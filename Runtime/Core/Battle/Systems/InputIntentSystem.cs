using System;
using System.Collections.Generic;
using Combat.Foundation.Events;

namespace Combat.Core.Battle
{
    internal static class InputIntentSystem
    {
        public static void Run(
            BattleWorld world,
            BattleInputFrame inputFrame,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            ClearTransientRequests(world);
            ApplyInputCommands(
                world,
                inputFrame,
                events,
                eventSequence,
                tick);
        }

        private static void ClearTransientRequests(BattleWorld world)
        {
            IReadOnlyList<EntityId> requestEntities =
                world.UnitActionRequestComponents.Entities;
            for (var i = requestEntities.Count - 1; i >= 0; i--)
            {
                world.UnitActionRequestComponents.Remove(
                    requestEntities[i]);
            }
        }

        private static void ApplyInputCommands(
            BattleWorld world,
            BattleInputFrame inputFrame,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            IReadOnlyList<BattleInputCommand> commands =
                inputFrame.Commands;
            for (var i = 0; i < commands.Count; i++)
            {
                BattleInputCommand command = commands[i];
                switch (command.Type)
                {
                    case BattleInputCommandType.SetUnitOrder:
                        ApplySetUnitOrder(
                            world,
                            command,
                            events,
                            eventSequence,
                            tick);
                        break;
                    case BattleInputCommandType.Garrison:
                        ApplyGarrisonCommand(
                            world,
                            command,
                            events,
                            eventSequence,
                            tick);
                        break;
                    case BattleInputCommandType.UseAbilityRequest:
                        ApplyUseAbilityRequest(world, command);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(inputFrame),
                            command.Type,
                            "Unsupported battle input command type.");
                }
            }
        }

        private static void ApplySetUnitOrder(
            BattleWorld world,
            BattleInputCommand command,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (!TryFindAliveUnit(
                    world,
                    command.UnitId,
                    out EntityId source))
            {
                return;
            }

            BattleUnitOrder order = command.Order;
            if (!TryValidateOrder(
                    world,
                    source,
                    order,
                    out UnitOrderRejectionReason rejectionReason))
            {
                WriteOrderRejected(
                    world,
                    source,
                    order,
                    rejectionReason,
                    events,
                    eventSequence,
                    tick);
                return;
            }

            bool hasEquivalentActiveOrder =
                world.UnitOrderComponents.TryGet(
                    source,
                    out UnitOrderComponent current)
                && current.Order.Equals(order)
                && current.LifecycleState
                    == UnitOrderLifecycleState.Active;
            bool wasGarrisoned =
                world.GarrisonedComponents.Has(source);
            if (hasEquivalentActiveOrder)
            {
                if (wasGarrisoned)
                {
                    world.GarrisonedComponents.Remove(source);
                    WriteGarrisonStateChanged(
                        world,
                        source,
                        isGarrisoned: false,
                        events,
                        eventSequence,
                        tick);
                }

                return;
            }

            if (command.InterruptionMode
                == BattleActionInterruptionMode.Interrupt)
            {
                UnitActionExecutionSystem.InterruptAction(
                    world,
                    source,
                    events,
                    eventSequence,
                    tick);
            }

            ApplyOrderTargetTransition(world, source, order);
            world.GarrisonedComponents.Remove(source);

            int revision = current.Revision > 0
                ? checked(current.Revision + 1)
                : 1;
            var component = new UnitOrderComponent(
                order,
                revision,
                UnitOrderLifecycleState.Active);
            world.UnitOrderComponents.Set(source, component);

            if (wasGarrisoned)
            {
                WriteGarrisonStateChanged(
                    world,
                    source,
                    isGarrisoned: false,
                    events,
                    eventSequence,
                    tick);
            }

            WriteOrderAccepted(
                world,
                source,
                component,
                events,
                eventSequence,
                tick);
        }

        private static bool TryValidateOrder(
            BattleWorld world,
            EntityId source,
            BattleUnitOrder order,
            out UnitOrderRejectionReason rejectionReason)
        {
            if (order.EngagementMode
                    == BattleUnitEngagementMode.FocusTarget
                && (!world.TryFindEntity(
                        order.FocusTargetUnitId,
                        out EntityId target)
                    || !UnitOrderFilters.IsValidFocusTarget(
                        world,
                        source,
                        target)))
            {
                rejectionReason =
                    UnitOrderRejectionReason.InvalidFocusTarget;
                return false;
            }

            rejectionReason = UnitOrderRejectionReason.None;
            return true;
        }

        private static void ApplyOrderTargetTransition(
            BattleWorld world,
            EntityId source,
            BattleUnitOrder order)
        {
            if (order.EngagementMode
                == BattleUnitEngagementMode.FocusTarget)
            {
                world.TryFindEntity(
                    order.FocusTargetUnitId,
                    out EntityId target);
                world.TargetComponents.Set(
                    source,
                    new TargetComponent(target));
                world.TargetingStateComponents.Set(source, default);
                return;
            }

            if (order.EngagementMode
                    == BattleUnitEngagementMode.Disabled
                || order.LocomotionMode
                    == BattleUnitLocomotionMode.MoveToPosition)
            {
                TargetingSystem.ClearAutomaticTarget(world, source);
            }
        }

        private static void ApplyGarrisonCommand(
            BattleWorld world,
            BattleInputCommand command,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (!TryFindAliveUnit(
                    world,
                    command.UnitId,
                    out EntityId source))
            {
                return;
            }

            UnitActionExecutionSystem.InterruptAction(
                world,
                source,
                events,
                eventSequence,
                tick);
            bool wasGarrisoned =
                world.GarrisonedComponents.Has(source);
            TargetingSystem.ClearAutomaticTarget(world, source);
            world.TargetComponents.Remove(source);
            world.GarrisonedComponents.Set(source, default);

            BattleUnitOrder hold = BattleUnitOrder.Hold();
            UnitOrderComponent current =
                world.UnitOrderComponents.TryGet(
                    source,
                    out UnitOrderComponent existing)
                    ? existing
                    : default;
            if (!current.Order.Equals(hold)
                || current.LifecycleState
                    != UnitOrderLifecycleState.Active)
            {
                var component = new UnitOrderComponent(
                    hold,
                    current.Revision > 0
                        ? checked(current.Revision + 1)
                        : 1,
                    UnitOrderLifecycleState.Active);
                world.UnitOrderComponents.Set(source, component);
                WriteOrderAccepted(
                    world,
                    source,
                    component,
                    events,
                    eventSequence,
                    tick);
            }

            if (!wasGarrisoned)
            {
                WriteGarrisonStateChanged(
                    world,
                    source,
                    isGarrisoned: true,
                    events,
                    eventSequence,
                    tick);
            }
        }

        private static void ApplyUseAbilityRequest(
            BattleWorld world,
            BattleInputCommand command)
        {
            if (!TryFindAliveUnit(
                    world,
                    command.UnitId,
                    out EntityId source))
            {
                return;
            }

            TryFindAliveUnit(
                world,
                command.TargetUnitId,
                out EntityId target);
            world.UnitActionRequestComponents.Set(
                source,
                new UnitActionRequestComponent(
                    command.AbilityIndex,
                    target));
        }

        private static bool TryFindAliveUnit(
            BattleWorld world,
            UnitId unitId,
            out EntityId entity)
        {
            return world.TryFindEntity(unitId, out entity)
                && world.IsAliveUnit(entity);
        }

        private static void WriteOrderAccepted(
            BattleWorld world,
            EntityId entity,
            UnitOrderComponent component,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (events == null
                || eventSequence == null
                || !world.TryGetUnitId(
                    entity,
                    out UnitId unitId)
                || !world.TryGetTeamId(
                    entity,
                    out TeamId teamId))
            {
                return;
            }

            events.Write(BattleEvent.UnitOrderAccepted(
                eventSequence.Next(),
                tick,
                unitId,
                teamId,
                component.Revision,
                component.Order));
        }

        private static void WriteOrderRejected(
            BattleWorld world,
            EntityId entity,
            BattleUnitOrder rejectedOrder,
            UnitOrderRejectionReason reason,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (events == null
                || eventSequence == null
                || !world.TryGetUnitId(
                    entity,
                    out UnitId unitId)
                || !world.TryGetTeamId(
                    entity,
                    out TeamId teamId))
            {
                return;
            }

            int currentRevision =
                world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent current)
                    ? current.Revision
                    : 0;
            events.Write(BattleEvent.UnitOrderRejected(
                eventSequence.Next(),
                tick,
                unitId,
                teamId,
                currentRevision,
                rejectedOrder,
                reason));
        }

        private static void WriteGarrisonStateChanged(
            BattleWorld world,
            EntityId entity,
            bool isGarrisoned,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (events == null
                || eventSequence == null
                || !world.TryGetUnitId(entity, out UnitId unitId)
                || !world.TryGetTeamId(entity, out TeamId teamId))
            {
                return;
            }

            events.Write(isGarrisoned
                ? BattleEvent.UnitGarrisoned(
                    eventSequence.Next(),
                    tick,
                    unitId,
                    teamId)
                : BattleEvent.UnitDeployed(
                    eventSequence.Next(),
                    tick,
                    unitId,
                    teamId));
        }
    }
}
