namespace Combat.Core.Battle
{
    internal static class UnitOrderFilters
    {
        public static bool AllowsAutomaticEngagement(
            BattleWorld world,
            EntityId entity)
        {
            return world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent component)
                && component.LifecycleState
                    == UnitOrderLifecycleState.Active
                && (component.Order.EngagementMode
                        == BattleUnitEngagementMode.Automatic
                    || component.Order.EngagementMode
                        == BattleUnitEngagementMode.FocusTarget);
        }

        public static bool AllowsAutomaticTargetSelection(
            BattleWorld world,
            EntityId entity)
        {
            return world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent component)
                && component.LifecycleState
                    == UnitOrderLifecycleState.Active
                && component.Order.EngagementMode
                    == BattleUnitEngagementMode.Automatic;
        }

        public static bool AllowsAutomaticApproach(
            BattleWorld world,
            EntityId entity)
        {
            return world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent component)
                && component.LifecycleState
                    == UnitOrderLifecycleState.Active
                && component.Order.LocomotionMode
                    == BattleUnitLocomotionMode.AutomaticApproach;
        }

        public static bool TryGetActiveMoveToPosition(
            BattleWorld world,
            EntityId entity,
            out BattleUnitOrder order)
        {
            if (world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent component)
                && component.LifecycleState
                    == UnitOrderLifecycleState.Active
                && component.Order.LocomotionMode
                    == BattleUnitLocomotionMode.MoveToPosition)
            {
                order = component.Order;
                return true;
            }

            order = default;
            return false;
        }

        public static bool TryGetFocusTarget(
            BattleWorld world,
            EntityId entity,
            out EntityId target)
        {
            if (world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent component)
                && component.LifecycleState
                    == UnitOrderLifecycleState.Active
                && component.Order.EngagementMode
                    == BattleUnitEngagementMode.FocusTarget
                && world.TryFindEntity(
                    component.Order.FocusTargetUnitId,
                    out target))
            {
                return true;
            }

            target = default;
            return false;
        }

        public static bool TryGetActionRequest(
            BattleWorld world,
            EntityId entity,
            out UnitActionRequestComponent request)
        {
            return world.UnitActionRequestComponents.TryGet(
                entity,
                out request);
        }

        public static bool IsValidFocusTarget(
            BattleWorld world,
            EntityId source,
            EntityId target)
        {
            return world.TryGetTeamId(
                    source,
                    out TeamId sourceTeamId)
                && BattleUnitQuery.TryGetAliveUnit(
                    world,
                    target,
                    out BattleUnitQueryResult targetUnit)
                && BattleUnitQuery.IsTeamAllowed(
                    sourceTeamId,
                    targetUnit.TeamId,
                    BattleTargetTeamFilter.Enemies);
        }
    }
}
