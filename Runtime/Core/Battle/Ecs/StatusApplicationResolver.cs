using System;
using System.Collections.Generic;

namespace Combat.Core.Battle
{
    internal readonly struct StatusApplicationResult
    {
        private StatusApplicationResult(
            bool wasApplied,
            string id,
            StatusPolarity polarity,
            int stackCount,
            int maxStacks,
            StatusControlEffect controlEffect)
        {
            WasApplied = wasApplied;
            Id = string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("Status id is required.", nameof(id)) : id;
            Polarity = polarity;
            MaxStacks = maxStacks > 0 ? maxStacks : throw new ArgumentOutOfRangeException(nameof(maxStacks));
            StackCount = wasApplied
                && stackCount > 0
                && stackCount <= MaxStacks
                    ? stackCount
                    : !wasApplied && stackCount == 0
                        ? 0
                        : throw new ArgumentOutOfRangeException(nameof(stackCount));
            ControlEffect = StatusDefinition.ValidateControlEffect(controlEffect);
        }

        public bool WasApplied { get; }
        public bool WasResisted => !WasApplied;
        public string Id { get; }
        public StatusPolarity Polarity { get; }
        public int StackCount { get; }
        public int MaxStacks { get; }
        public StatusControlEffect ControlEffect { get; }

        public static StatusApplicationResult Applied(StatusInstance status)
        {
            return new StatusApplicationResult(
                true,
                status.Id,
                status.Polarity,
                status.StackCount,
                status.MaxStacks,
                status.ControlEffect);
        }

        public static StatusApplicationResult Resisted(
            StatusApplicationData status)
        {
            return new StatusApplicationResult(
                false,
                status.Id,
                status.Polarity,
                stackCount: 0,
                maxStacks: status.MaxStacks,
                controlEffect: status.ControlEffect);
        }
    }

    internal static class StatusApplicationResolver
    {
        public static StatusApplicationResult ApplyOrRefresh(BattleWorld world, EntityId source, EntityId target, StatusApplicationData status)
        {
            StatusComponent existingComponent =
                world.StatusComponents.TryGet(
                    target,
                    out StatusComponent existing)
                    ? existing
                    : new StatusComponent(Array.Empty<StatusInstance>());
            bool isControlled =
                status.ControlEffect != StatusControlEffect.None;
            if (isControlled
                && existingComponent.ControlProtectionRemainingTicks > 0)
            {
                return StatusApplicationResult.Resisted(status);
            }

            ControlResistanceData resistance =
                world.UnitComponents.TryGet(target, out UnitComponent unit)
                    ? unit.ControlResistance
                    : default;
            int durationTicks = isControlled
                ? ResolveControlledDuration(
                    status.DurationTicks,
                    resistance,
                    existingComponent.ControlResistanceApplications)
                : status.DurationTicks;
            StatusRuntimeDefinition definition =
                StatusRuntimeDefinition.FromApplicationData(status);
            int barrierMaximum = ResolveBarrierMaximum(
                world,
                target,
                status);
            var applied = new StatusInstance(
                definition,
                source,
                durationTicks,
                status.TickIntervalTicks,
                stackCount: 1,
                barrierRemaining: null,
                barrierMaximum: barrierMaximum);

            StatusComponent component = ApplyOrRefresh(
                existingComponent,
                applied);
            if (isControlled)
            {
                int protectionTicks = status.ControlProtectionTicks == 0
                    ? 0
                    : SaturatingAdd(
                        durationTicks,
                        status.ControlProtectionTicks);
                int resistanceApplications = resistance.HasIncrementalResistance
                    ? SaturatingAdd(
                        existingComponent.ControlResistanceApplications,
                        1)
                    : 0;
                int resistanceRemainingTicks = resistance.HasIncrementalResistance
                    ? resistance.ResistanceWindowTicks
                    : 0;
                component = component.WithControlState(
                    protectionTicks,
                    resistanceApplications,
                    resistanceRemainingTicks);
            }

            world.StatusComponents.Set(target, component);
            StatusInstance current = FindCurrentStatus(component.Statuses, applied.Id);
            return StatusApplicationResult.Applied(current);
        }

        private static StatusComponent ApplyOrRefresh(StatusComponent component, StatusInstance applied)
        {
            IReadOnlyList<StatusInstance> statuses = component.Statuses;
            var next = new StatusInstance[statuses.Count + 1];
            var refreshed = false;
            for (var i = 0; i < statuses.Count; i++)
            {
                StatusInstance existing = statuses[i];
                if (StringComparer.Ordinal.Equals(existing.Id, applied.Id))
                {
                    next[i] = Refresh(existing, applied);
                    refreshed = true;
                }
                else
                {
                    next[i] = existing;
                }
            }

            if (!refreshed)
            {
                next[statuses.Count] = applied;
                return component.WithStatuses(next);
            }

            var trimmed = new StatusInstance[statuses.Count];
            Array.Copy(next, trimmed, trimmed.Length);
            return component.WithStatuses(trimmed);
        }

        private static StatusInstance Refresh(StatusInstance existing, StatusInstance applied)
        {
            switch (applied.StackPolicy)
            {
                case StatusStackPolicy.RefreshDurationAndAddStack:
                    int nextStackCount = existing.StackCount < applied.MaxStacks
                        ? existing.StackCount + 1
                        : applied.MaxStacks;
                    return Rebuild(
                        applied,
                        LongerDuration(existing, applied),
                        nextStackCount,
                        applied.BarrierRemaining,
                        applied.BarrierMaximum);
                case StatusStackPolicy.RefreshDuration:
                    return Rebuild(
                        applied,
                        LongerDuration(existing, applied),
                        stackCount: 1,
                        applied.BarrierRemaining,
                        applied.BarrierMaximum);
                case StatusStackPolicy.KeepStrongerAndRefreshDuration:
                    StatusInstance stronger = applied.Potency >= existing.Potency
                        ? applied
                        : existing;
                    return Rebuild(
                        stronger,
                        LongerDuration(existing, applied),
                        stackCount: 1,
                        stronger.BarrierRemaining,
                        stronger.BarrierMaximum);
                case StatusStackPolicy.AddBarrierAndRefreshDuration:
                    long combined =
                        (long)existing.BarrierRemaining
                        + applied.BarrierCapacity;
                    int barrierRemaining = combined >= applied.BarrierMaximum
                        ? applied.BarrierMaximum
                        : (int)combined;
                    return Rebuild(
                        applied,
                        LongerDuration(existing, applied),
                        stackCount: 1,
                        barrierRemaining,
                        applied.BarrierMaximum);
                default:
                    throw new ArgumentOutOfRangeException(nameof(applied), applied.StackPolicy, "Unsupported status stack policy.");
            }
        }

        private static StatusInstance Rebuild(
            StatusInstance source,
            int durationRemainingTicks,
            int stackCount,
            int barrierRemaining,
            int barrierMaximum)
        {
            return new StatusInstance(
                source.Definition,
                source.Source,
                durationRemainingTicks,
                source.TicksUntilNextPeriodicEffect,
                stackCount,
                barrierRemaining,
                barrierMaximum);
        }

        private static int LongerDuration(
            StatusInstance existing,
            StatusInstance applied)
        {
            return Math.Max(
                existing.DurationRemainingTicks,
                applied.DurationRemainingTicks);
        }

        private static int ResolveControlledDuration(
            int durationTicks,
            ControlResistanceData resistance,
            int priorApplicationCount)
        {
            int basisPoints = resistance.ResolveDurationBasisPoints(
                priorApplicationCount);
            long scaled = (long)durationTicks * basisPoints;
            long rounded = (scaled + 5000) / 10000;
            if (rounded <= 0)
            {
                return 1;
            }

            return rounded >= int.MaxValue
                ? int.MaxValue
                : (int)rounded;
        }

        private static int ResolveBarrierMaximum(
            BattleWorld world,
            EntityId target,
            StatusApplicationData status)
        {
            if (!status.HasBarrier)
            {
                return 0;
            }

            int maxHealth = BattleStatResolver.ResolveMaxHealth(world, target);
            long scaled =
                (long)maxHealth
                * status.BarrierMaximumBasisPoints;
            long rounded = (scaled + 5000) / 10000;
            if (rounded <= 0)
            {
                return 1;
            }

            return rounded >= int.MaxValue
                ? int.MaxValue
                : (int)rounded;
        }

        private static int SaturatingAdd(int left, int right)
        {
            long result = (long)left + right;
            return result >= int.MaxValue ? int.MaxValue : (int)result;
        }

        private static StatusInstance FindCurrentStatus(IReadOnlyList<StatusInstance> statuses, string id)
        {
            for (var i = 0; i < statuses.Count; i++)
            {
                if (StringComparer.Ordinal.Equals(statuses[i].Id, id))
                {
                    return statuses[i];
                }
            }

            throw new InvalidOperationException($"Applied status '{id}' was not found on the target.");
        }
    }
}
