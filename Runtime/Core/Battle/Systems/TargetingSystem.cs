using System;
using System.Collections.Generic;
using Combat.Foundation.Events;

namespace Combat.Core.Battle
{
    internal static class TargetingSystem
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
                    || !world.TeamComponents.TryGet(entity, out TeamComponent team))
                {
                    continue;
                }

                if (!UnitOrderFilters.AllowsAutomaticTargetSelection(world, entity))
                {
                    ClearPendingAttacker(world, entity);
                    continue;
                }

                if (TryResolveForcedTarget(
                    world,
                    entity,
                    team.TeamId,
                    out EntityId forcedTarget))
                {
                    SetTarget(world, entity, forcedTarget);
                    world.TargetingStateComponents.Set(entity, default);
                    TryFaceUnitTowardsTarget(
                        world,
                        entity,
                        forcedTarget,
                        events,
                        eventSequence,
                        tick);
                    continue;
                }

                if (UnitOrderFilters.TryGetFocusTarget(world, entity, out EntityId focusTarget))
                {
                    if (UnitOrderFilters.IsValidFocusTarget(world, entity, focusTarget))
                    {
                        SetTarget(world, entity, focusTarget);
                        world.TargetingStateComponents.Set(entity, default);
                        TryFaceUnitTowardsTarget(world, entity, focusTarget, events, eventSequence, tick);
                    }
                    else
                    {
                        ClearAutomaticTarget(world, entity);
                        CompleteInvalidFocusOrder(
                            world,
                            entity,
                            events,
                            eventSequence,
                            tick);
                    }

                    continue;
                }

                TargetingBehaviorComponent behavior =
                    world.TargetingBehaviorComponents.TryGet(
                        entity,
                        out TargetingBehaviorComponent configuredBehavior)
                        ? configuredBehavior
                        : default;
                TargetingStateComponent state = GetActiveState(world, entity, tick);
                if (TryGetValidEnemyTarget(world, entity, team.TeamId, out EntityId currentTarget))
                {
                    if (!ShouldReleaseForNoProgress(
                        world,
                        entity,
                        currentTarget,
                        behavior,
                        state,
                        tick,
                        out state))
                    {
                        world.TargetingStateComponents.Set(entity, WithoutPendingAttacker(state));
                        TryFaceUnitTowardsTarget(
                            world,
                            entity,
                            currentTarget,
                            events,
                            eventSequence,
                            tick);
                        continue;
                    }

                    SetTarget(world, entity, default);
                }

                if (TryConsumePendingAttacker(
                    world,
                    team.TeamId,
                    state,
                    out EntityId attacker))
                {
                    state = BeginTrackingTarget(
                        world,
                        entity,
                        state,
                        attacker,
                        tick,
                        clearRejection: true);
                    world.TargetingStateComponents.Set(entity, state);
                    SetTarget(world, entity, attacker);
                    TryFaceUnitTowardsTarget(
                        world,
                        entity,
                        attacker,
                        events,
                        eventSequence,
                        tick);
                    continue;
                }

                EntityId nearest = FindNearestEnemy(
                    world,
                    entity,
                    team.TeamId,
                    behavior,
                    state);
                SetTarget(world, entity, nearest);
                world.TargetingStateComponents.Set(
                    entity,
                    nearest.IsValid
                        ? BeginTrackingTarget(
                            world,
                            entity,
                            WithoutPendingAttacker(state),
                            nearest,
                            tick,
                            clearRejection: false)
                        : ClearTrackingAndPending(state));
                TryFaceUnitTowardsTarget(world, entity, nearest, events, eventSequence, tick);
            }
        }

        public static void RecordDamageSource(
            BattleWorld world,
            EntityId attacker,
            EntityId defender)
        {
            if (world == null
                || !world.IsBattlefieldActiveUnit(attacker)
                || !world.IsBattlefieldActiveUnit(defender)
                || !world.TryGetTeamId(attacker, out TeamId attackerTeam)
                || !world.TryGetTeamId(defender, out TeamId defenderTeam)
                || attackerTeam.Equals(defenderTeam)
                || !UnitOrderFilters.AllowsAutomaticTargetSelection(world, defender)
                || TryGetValidEnemyTarget(
                    world,
                    defender,
                    defenderTeam,
                    out _))
            {
                return;
            }

            TargetingStateComponent state =
                world.TargetingStateComponents.TryGet(
                    defender,
                    out TargetingStateComponent existing)
                    ? existing
                    : default;
            if (state.PendingAttacker.IsValid
                && IsValidEnemy(world, defenderTeam, state.PendingAttacker))
            {
                return;
            }

            world.TargetingStateComponents.Set(
                defender,
                new TargetingStateComponent(
                    state.TrackedTarget,
                    state.ProgressBaseline,
                    state.NoProgressTicks,
                    state.RejectedTarget,
                    state.RejectedUntilTick,
                    attacker));
        }

        public static void ClearAutomaticTarget(BattleWorld world, EntityId entity)
        {
            if (world == null)
            {
                return;
            }

            SetTarget(world, entity, default);
            if (world.TargetingStateComponents.Has(entity))
            {
                world.TargetingStateComponents.Set(entity, default);
            }
        }

        private static void CompleteInvalidFocusOrder(
            BattleWorld world,
            EntityId entity,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (!world.UnitOrderComponents.TryGet(
                    entity,
                    out UnitOrderComponent current)
                || current.LifecycleState
                    != UnitOrderLifecycleState.Active
                || current.Order.EngagementMode
                    != BattleUnitEngagementMode.FocusTarget)
            {
                return;
            }

            UnitOrderComponent completed = current.Complete();
            world.UnitOrderComponents.Set(entity, completed);
            if (events == null
                || eventSequence == null
                || !world.TryGetUnitId(entity, out UnitId unitId)
                || !world.TryGetTeamId(entity, out TeamId teamId))
            {
                return;
            }

            events.Write(BattleEvent.UnitOrderCompleted(
                eventSequence.Next(),
                tick,
                unitId,
                teamId,
                completed.Revision,
                completed.Order));
        }

        private static void TryFaceUnitTowardsTarget(
            BattleWorld world,
            EntityId entity,
            EntityId target,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick)
        {
            if (UnitControlRules.CanTurn(world, entity))
            {
                world.TryFaceUnitTowards(entity, target, events, eventSequence, tick);
            }
        }

        private static bool TryGetValidEnemyTarget(BattleWorld world, EntityId entity, TeamId teamId, out EntityId targetEntity)
        {
            if (!world.TargetComponents.TryGet(entity, out TargetComponent target)
                || !BattleUnitQuery.TryGetAliveUnit(world, target.Target, out BattleUnitQueryResult targetUnit)
                || !BattleUnitQuery.IsTeamAllowed(teamId, targetUnit.TeamId, BattleTargetTeamFilter.Enemies)
                || !CanRetainEnemyTarget(
                    world,
                    entity,
                    targetUnit.Position))
            {
                targetEntity = default;
                return false;
            }

            targetEntity = target.Target;
            return true;
        }

        private static bool CanRetainEnemyTarget(
            BattleWorld world,
            EntityId entity,
            BattleVector2 targetPosition)
        {
            if (CanAcquireEnemyWithoutLineOfSight(world, entity))
            {
                return true;
            }

            return world.PositionComponents.TryGet(
                    entity,
                    out PositionComponent sourcePosition)
                && BattleStaticSpatialQuery.HasLineOfSight(
                    world.SpatialMap,
                    sourcePosition.Position,
                    targetPosition);
        }

        private static EntityId FindNearestEnemy(
            BattleWorld world,
            EntityId entity,
            TeamId teamId,
            TargetingBehaviorComponent behavior,
            TargetingStateComponent state)
        {
            if (!world.PositionComponents.TryGet(entity, out PositionComponent position))
            {
                return default;
            }

            IReadOnlyList<EntityId> candidates = world.UnitComponents.Entities;
            var found = false;
            EntityId nearestEntity = default;
            UnitId nearestUnitId = default;
            BattleScalar nearestDistanceSquared = default;
            BattleScalar maximumDistanceSquared =
                behavior.AcquisitionRange * behavior.AcquisitionRange;
            bool requiresLineOfSight =
                !CanAcquireEnemyWithoutLineOfSight(world, entity);
            for (var i = 0; i < candidates.Count; i++)
            {
                EntityId candidate = candidates[i];
                if (candidate.Equals(entity)
                    || candidate.Equals(state.RejectedTarget)
                    || !BattleUnitQuery.TryGetAliveUnit(
                        world,
                        candidate,
                        out BattleUnitQueryResult unit)
                    || !BattleUnitQuery.IsTeamAllowed(
                        teamId,
                        unit.TeamId,
                        BattleTargetTeamFilter.Enemies)
                    || requiresLineOfSight
                    && !BattleStaticSpatialQuery.HasLineOfSight(
                            world.SpatialMap,
                            position.Position,
                            unit.Position))
                {
                    continue;
                }

                BattleScalar distanceSquared =
                    BattleVector2.SqrDistanceScalar(
                        position.Position,
                        unit.Position);
                if (behavior.LimitsAcquisitionRange
                    && distanceSquared > maximumDistanceSquared)
                {
                    continue;
                }

                if (!found
                    || distanceSquared < nearestDistanceSquared
                    || distanceSquared == nearestDistanceSquared
                    && unit.UnitId.Value < nearestUnitId.Value)
                {
                    found = true;
                    nearestEntity = unit.Entity;
                    nearestUnitId = unit.UnitId;
                    nearestDistanceSquared = distanceSquared;
                }
            }

            return found ? nearestEntity : default;
        }

        private static bool CanAcquireEnemyWithoutLineOfSight(
            BattleWorld world,
            EntityId entity)
        {
            if (!world.AbilityComponents.TryGet(
                    entity,
                    out AbilityComponent component))
            {
                return false;
            }

            IReadOnlyList<AbilityState> abilities = component.Abilities;
            for (var i = 0; i < abilities.Count; i++)
            {
                AbilityState ability = abilities[i];
                if (ability.TargetSelection
                        == AbilityTargetSelection.CurrentEnemyTarget
                    && ability.LineOfSightMode
                        == AbilityLineOfSightMode.Ignored
                    && ability.HasUsesRemaining)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ShouldReleaseForNoProgress(
            BattleWorld world,
            EntityId entity,
            EntityId target,
            TargetingBehaviorComponent behavior,
            TargetingStateComponent state,
            BattleTick tick,
            out TargetingStateComponent nextState)
        {
            if (behavior.NoProgressTimeoutTicks <= 0
                || !TryGetEngagementDistances(
                    world,
                    entity,
                    target,
                    tick,
                    out BattleScalar targetDistance,
                    out BattleScalar remainingDistance))
            {
                nextState = BeginTrackingTarget(
                    world,
                    entity,
                    state,
                    target,
                    tick,
                    clearRejection: false);
                return false;
            }

            if (remainingDistance == BattleScalar.Zero
                || !UnitControlRules.CanMove(world, entity))
            {
                nextState = new TargetingStateComponent(
                    target,
                    targetDistance,
                    noProgressTicks: 0,
                    state.RejectedTarget,
                    state.RejectedUntilTick,
                    pendingAttacker: default);
                return false;
            }

            if (!state.TrackedTarget.Equals(target))
            {
                nextState = new TargetingStateComponent(
                    target,
                    targetDistance,
                    noProgressTicks: 0,
                    state.RejectedTarget,
                    state.RejectedUntilTick,
                    pendingAttacker: default);
                return false;
            }

            BattleScalar improvement =
                state.ProgressBaseline - targetDistance;
            if (improvement >= behavior.MinimumProgressDistance)
            {
                nextState = new TargetingStateComponent(
                    target,
                    targetDistance,
                    noProgressTicks: 0,
                    state.RejectedTarget,
                    state.RejectedUntilTick,
                    pendingAttacker: default);
                return false;
            }

            int noProgressTicks = state.NoProgressTicks == int.MaxValue
                ? int.MaxValue
                : state.NoProgressTicks + 1;
            if (noProgressTicks < behavior.NoProgressTimeoutTicks)
            {
                nextState = new TargetingStateComponent(
                    target,
                    state.ProgressBaseline,
                    noProgressTicks,
                    state.RejectedTarget,
                    state.RejectedUntilTick,
                    pendingAttacker: default);
                return false;
            }

            int rejectedUntilTick =
                tick.Value > int.MaxValue - behavior.RejectedTargetCooldownTicks
                    ? int.MaxValue
                    : tick.Value + behavior.RejectedTargetCooldownTicks;
            nextState = new TargetingStateComponent(
                trackedTarget: default,
                progressBaseline: BattleScalar.Zero,
                noProgressTicks: 0,
                rejectedTarget: target,
                rejectedUntilTick,
                pendingAttacker: default);
            return true;
        }

        private static TargetingStateComponent GetActiveState(
            BattleWorld world,
            EntityId entity,
            BattleTick tick)
        {
            TargetingStateComponent state =
                world.TargetingStateComponents.TryGet(
                    entity,
                    out TargetingStateComponent existing)
                    ? existing
                    : default;
            return state.RejectedTarget.IsValid
                && tick.Value >= state.RejectedUntilTick
                    ? new TargetingStateComponent(
                        state.TrackedTarget,
                        state.ProgressBaseline,
                        state.NoProgressTicks,
                        rejectedTarget: default,
                        rejectedUntilTick: 0,
                        state.PendingAttacker)
                    : state;
        }

        private static bool TryConsumePendingAttacker(
            BattleWorld world,
            TeamId teamId,
            TargetingStateComponent state,
            out EntityId attacker)
        {
            attacker = state.PendingAttacker;
            return attacker.IsValid && IsValidEnemy(world, teamId, attacker);
        }

        private static bool IsValidEnemy(
            BattleWorld world,
            TeamId sourceTeam,
            EntityId candidate)
        {
            return BattleUnitQuery.TryGetAliveUnit(
                    world,
                    candidate,
                    out BattleUnitQueryResult unit)
                && BattleUnitQuery.IsTeamAllowed(
                    sourceTeam,
                    unit.TeamId,
                    BattleTargetTeamFilter.Enemies);
        }

        private static bool TryResolveForcedTarget(
            BattleWorld world,
            EntityId owner,
            TeamId ownerTeam,
            out EntityId forcedTarget)
        {
            forcedTarget = default;
            if (!world.StatusComponents.TryGet(owner, out StatusComponent component))
            {
                return false;
            }

            var hasSelected = false;
            var selectedPriority = 0;
            var selectedSourceUnitId = default(UnitId);
            string selectedStatusId = null;
            IReadOnlyList<StatusInstance> statuses = component.Statuses;
            for (var i = 0; i < statuses.Count; i++)
            {
                StatusInstance status = statuses[i];
                if (status.TargetingOverride != StatusTargetingOverride.ForceSource
                    || !BattleUnitQuery.TryGetAliveUnit(
                        world,
                        status.Source,
                        out BattleUnitQueryResult source)
                    || !BattleUnitQuery.IsTeamAllowed(
                        ownerTeam,
                        source.TeamId,
                        BattleTargetTeamFilter.Enemies))
                {
                    continue;
                }

                if (!hasSelected
                    || status.TargetingPriority > selectedPriority
                    || status.TargetingPriority == selectedPriority
                    && source.UnitId.Value < selectedSourceUnitId.Value
                    || status.TargetingPriority == selectedPriority
                    && source.UnitId.Equals(selectedSourceUnitId)
                    && StringComparer.Ordinal.Compare(status.Id, selectedStatusId) < 0)
                {
                    hasSelected = true;
                    selectedPriority = status.TargetingPriority;
                    selectedSourceUnitId = source.UnitId;
                    selectedStatusId = status.Id;
                    forcedTarget = source.Entity;
                }
            }

            return hasSelected;
        }

        private static TargetingStateComponent BeginTrackingTarget(
            BattleWorld world,
            EntityId entity,
            TargetingStateComponent state,
            EntityId target,
            BattleTick tick,
            bool clearRejection)
        {
            BattleScalar progressBaseline =
                TryGetEngagementDistances(
                    world,
                    entity,
                    target,
                    tick,
                    out BattleScalar targetDistance,
                    out _)
                    ? targetDistance
                    : BattleScalar.Zero;
            return new TargetingStateComponent(
                trackedTarget: target,
                progressBaseline,
                noProgressTicks: 0,
                rejectedTarget: clearRejection ? default : state.RejectedTarget,
                rejectedUntilTick: clearRejection ? 0 : state.RejectedUntilTick,
                pendingAttacker: default);
        }

        private static bool TryGetEngagementDistances(
            BattleWorld world,
            EntityId entity,
            EntityId target,
            BattleTick tick,
            out BattleScalar targetDistance,
            out BattleScalar remainingDistance)
        {
            if (!world.PositionComponents.TryGet(
                    entity,
                    out PositionComponent position)
                || !world.PositionComponents.TryGet(
                    target,
                    out PositionComponent targetPosition)
                || !world.AbilityComponents.TryGet(
                    entity,
                    out AbilityComponent abilities)
                || !AbilityEngagement.TryGetEnemyMovementRange(
                    world,
                    entity,
                    target,
                    abilities,
                    tick,
                    out BattleScalar engagementRange))
            {
                targetDistance = BattleScalar.Zero;
                remainingDistance = BattleScalar.Zero;
                return false;
            }

            targetDistance = BattleVector2.DistanceScalar(
                position.Position,
                targetPosition.Position);
            remainingDistance = targetDistance > engagementRange
                ? targetDistance - engagementRange
                : BattleScalar.Zero;
            return true;
        }

        private static TargetingStateComponent WithoutPendingAttacker(
            TargetingStateComponent state)
        {
            return new TargetingStateComponent(
                state.TrackedTarget,
                state.ProgressBaseline,
                state.NoProgressTicks,
                state.RejectedTarget,
                state.RejectedUntilTick,
                pendingAttacker: default);
        }

        private static TargetingStateComponent ClearTrackingAndPending(
            TargetingStateComponent state)
        {
            return new TargetingStateComponent(
                trackedTarget: default,
                progressBaseline: BattleScalar.Zero,
                noProgressTicks: 0,
                state.RejectedTarget,
                state.RejectedUntilTick,
                pendingAttacker: default);
        }

        private static void ClearPendingAttacker(BattleWorld world, EntityId entity)
        {
            if (!world.TargetingStateComponents.TryGet(
                entity,
                out TargetingStateComponent state)
                || !state.PendingAttacker.IsValid)
            {
                return;
            }

            world.TargetingStateComponents.Set(
                entity,
                WithoutPendingAttacker(state));
        }

        private static void SetTarget(
            BattleWorld world,
            EntityId entity,
            EntityId target)
        {
            world.TargetComponents.Set(entity, new TargetComponent(target));
        }
    }
}
