using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Combat.Core.Battle
{
    public enum StatusPolarity
    {
        Buff,
        Debuff,
        Neutral
    }

    public enum StatusStackPolicy
    {
        RefreshDurationAndAddStack,
        RefreshDuration,
        KeepStrongerAndRefreshDuration,
        AddBarrierAndRefreshDuration
    }

    public enum StatusTargetingOverride
    {
        None,
        ForceSource
    }

    public enum StatusControlCategory
    {
        None,
        Controlled
    }

    public enum StatusControlEffect
    {
        None,
        Root,
        Stun
    }

    public sealed class StatusDefinition
    {
        private readonly BattleModifierDefinition[] _modifiers;
        private readonly ReadOnlyCollection<BattleModifierDefinition> _readOnlyModifiers;
        private readonly BattleTriggerDefinition[] _triggers;
        private readonly ReadOnlyCollection<BattleTriggerDefinition> _readOnlyTriggers;

        public StatusDefinition(string id, StatusPolarity polarity, int durationTicks, int tickIntervalTicks, int periodicDamage, IReadOnlyList<BattleModifierDefinition> modifiers, IReadOnlyList<BattleTriggerDefinition> triggers)
            : this(id, polarity, durationTicks, tickIntervalTicks, periodicDamage, modifiers, triggers, maxStacks: 1, StatusStackPolicy.RefreshDurationAndAddStack)
        {
        }

        public StatusDefinition(string id, StatusPolarity polarity, int durationTicks, int tickIntervalTicks, int periodicDamage, IReadOnlyList<BattleModifierDefinition> modifiers, IReadOnlyList<BattleTriggerDefinition> triggers, int maxStacks)
            : this(id, polarity, durationTicks, tickIntervalTicks, periodicDamage, modifiers, triggers, maxStacks, StatusStackPolicy.RefreshDurationAndAddStack)
        {
        }

        public StatusDefinition(
            string id,
            StatusPolarity polarity,
            int durationTicks,
            int tickIntervalTicks,
            int periodicDamage,
            IReadOnlyList<BattleModifierDefinition> modifiers,
            IReadOnlyList<BattleTriggerDefinition> triggers,
            int maxStacks,
            StatusStackPolicy stackPolicy,
            int barrierCapacity = 0,
            StatusTargetingOverride targetingOverride = StatusTargetingOverride.None,
            int targetingPriority = 0,
            int barrierMaximumBasisPoints = 0,
            BattleScalar potency = default,
            StatusControlEffect controlEffect = StatusControlEffect.None,
            int controlProtectionTicks = 0)
        {
            Id = string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("Status definition id is required.", nameof(id)) : id;
            Polarity = polarity;
            DurationTicks = durationTicks > 0 ? durationTicks : throw new ArgumentOutOfRangeException(nameof(durationTicks));
            TickIntervalTicks = tickIntervalTicks > 0 ? tickIntervalTicks : throw new ArgumentOutOfRangeException(nameof(tickIntervalTicks));
            PeriodicDamage = periodicDamage >= 0 ? periodicDamage : throw new ArgumentOutOfRangeException(nameof(periodicDamage));
            MaxStacks = maxStacks > 0 ? maxStacks : throw new ArgumentOutOfRangeException(nameof(maxStacks));
            StackPolicy = ValidateStackPolicy(stackPolicy);
            BarrierCapacity = barrierCapacity >= 0
                ? barrierCapacity
                : throw new ArgumentOutOfRangeException(nameof(barrierCapacity));
            if (BarrierCapacity > 0 && MaxStacks != 1)
            {
                throw new ArgumentException("Barrier statuses require MaxStacks to be 1.", nameof(maxStacks));
            }
            TargetingOverride = ValidateTargetingOverride(targetingOverride);
            TargetingPriority = targetingPriority >= 0
                ? targetingPriority
                : throw new ArgumentOutOfRangeException(nameof(targetingPriority));
            BarrierMaximumBasisPoints = ValidateBarrierMaximumBasisPoints(
                BarrierCapacity,
                StackPolicy,
                barrierMaximumBasisPoints);
            Potency = potency >= BattleScalar.Zero
                ? potency
                : throw new ArgumentOutOfRangeException(nameof(potency));
            ControlEffect = ValidateControlEffect(controlEffect);
            ControlProtectionTicks = controlProtectionTicks >= 0
                ? controlProtectionTicks
                : throw new ArgumentOutOfRangeException(nameof(controlProtectionTicks));
            ValidatePolicyShape();
            _modifiers = CopyModifiers(modifiers);
            _readOnlyModifiers = new ReadOnlyCollection<BattleModifierDefinition>(_modifiers);
            _triggers = CopyTriggers(triggers);
            _readOnlyTriggers = new ReadOnlyCollection<BattleTriggerDefinition>(_triggers);
        }

        public string Id { get; }
        public StatusPolarity Polarity { get; }
        public int DurationTicks { get; }
        public int TickIntervalTicks { get; }
        public int PeriodicDamage { get; }
        public int MaxStacks { get; }
        public StatusStackPolicy StackPolicy { get; }
        public int BarrierCapacity { get; }
        public bool HasBarrier => BarrierCapacity > 0;
        public StatusTargetingOverride TargetingOverride { get; }
        public int TargetingPriority { get; }
        public int BarrierMaximumBasisPoints { get; }
        public BattleScalar Potency { get; }
        public StatusControlEffect ControlEffect { get; }
        public StatusControlCategory ControlCategory =>
            ControlEffect == StatusControlEffect.None
                ? StatusControlCategory.None
                : StatusControlCategory.Controlled;
        public int ControlProtectionTicks { get; }
        public IReadOnlyList<BattleModifierDefinition> Modifiers => _readOnlyModifiers;
        public IReadOnlyList<BattleTriggerDefinition> Triggers => _readOnlyTriggers;

        private static StatusStackPolicy ValidateStackPolicy(StatusStackPolicy stackPolicy)
        {
            switch (stackPolicy)
            {
                case StatusStackPolicy.RefreshDurationAndAddStack:
                case StatusStackPolicy.RefreshDuration:
                case StatusStackPolicy.KeepStrongerAndRefreshDuration:
                case StatusStackPolicy.AddBarrierAndRefreshDuration:
                    return stackPolicy;
                default:
                    throw new ArgumentOutOfRangeException(nameof(stackPolicy), stackPolicy, "Unsupported status stack policy.");
            }
        }

        internal static StatusControlEffect ValidateControlEffect(
            StatusControlEffect controlEffect)
        {
            switch (controlEffect)
            {
                case StatusControlEffect.None:
                case StatusControlEffect.Root:
                case StatusControlEffect.Stun:
                    return controlEffect;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(controlEffect),
                        controlEffect,
                        "Unsupported status control effect.");
            }
        }

        internal static BattleActionLocks ResolveControlLocks(
            StatusControlEffect controlEffect)
        {
            switch (ValidateControlEffect(controlEffect))
            {
                case StatusControlEffect.None:
                    return BattleActionLocks.None;
                case StatusControlEffect.Root:
                    return BattleActionLocks.Movement;
                case StatusControlEffect.Stun:
                    return BattleActionLocks.Movement
                        | BattleActionLocks.Facing
                        | BattleActionLocks.StartAnotherAction;
                default:
                    throw new ArgumentOutOfRangeException(nameof(controlEffect));
            }
        }

        private static int ValidateBarrierMaximumBasisPoints(
            int barrierCapacity,
            StatusStackPolicy stackPolicy,
            int barrierMaximumBasisPoints)
        {
            if (barrierCapacity == 0)
            {
                if (barrierMaximumBasisPoints != 0)
                {
                    throw new ArgumentException(
                        "Non-barrier statuses cannot define a barrier maximum.",
                        nameof(barrierMaximumBasisPoints));
                }

                return 0;
            }

            if (stackPolicy != StatusStackPolicy.AddBarrierAndRefreshDuration)
            {
                throw new ArgumentException(
                    "Barrier statuses must use AddBarrierAndRefreshDuration.",
                    nameof(stackPolicy));
            }

            return barrierMaximumBasisPoints > 0
                && barrierMaximumBasisPoints <= 10000
                ? barrierMaximumBasisPoints
                : throw new ArgumentOutOfRangeException(
                    nameof(barrierMaximumBasisPoints),
                    barrierMaximumBasisPoints,
                    "Barrier maximum must be between 1 and 10000 basis points.");
        }

        private void ValidatePolicyShape()
        {
            if (StackPolicy == StatusStackPolicy.KeepStrongerAndRefreshDuration
                && (MaxStacks != 1 || Potency <= BattleScalar.Zero))
            {
                throw new ArgumentException(
                    "KeepStrongerAndRefreshDuration requires MaxStacks 1 and positive potency.");
            }

            if (StackPolicy != StatusStackPolicy.RefreshDurationAndAddStack
                && MaxStacks != 1)
            {
                throw new ArgumentException(
                    "Only RefreshDurationAndAddStack supports MaxStacks greater than 1.",
                    nameof(MaxStacks));
            }

            if (ControlEffect == StatusControlEffect.None)
            {
                if (ControlProtectionTicks != 0)
                {
                    throw new ArgumentException(
                        "Only controlled statuses can grant control protection.",
                        nameof(ControlProtectionTicks));
                }

                return;
            }

            if (MaxStacks != 1
                || StackPolicy != StatusStackPolicy.RefreshDuration
                || HasBarrier)
            {
                throw new ArgumentException(
                    "Controlled statuses require RefreshDuration, MaxStacks 1, and no barrier.");
            }
        }

        internal static StatusTargetingOverride ValidateTargetingOverride(StatusTargetingOverride targetingOverride)
        {
            switch (targetingOverride)
            {
                case StatusTargetingOverride.None:
                case StatusTargetingOverride.ForceSource:
                    return targetingOverride;
                default:
                    throw new ArgumentOutOfRangeException(nameof(targetingOverride), targetingOverride, "Unsupported status targeting override.");
            }
        }

        private static BattleModifierDefinition[] CopyModifiers(IReadOnlyList<BattleModifierDefinition> modifiers)
        {
            if (modifiers == null)
            {
                throw new ArgumentNullException(nameof(modifiers));
            }

            var copy = new BattleModifierDefinition[modifiers.Count];
            for (var i = 0; i < modifiers.Count; i++)
            {
                BattleModifierDefinition modifier = modifiers[i] ?? throw new ArgumentNullException(nameof(modifiers));
                copy[i] = modifier.Target == BattleModifierTarget.Stat
                    ? BattleModifierDefinition.Stat(modifier.StatId, modifier.Operation, modifier.Value)
                    : BattleModifierDefinition.Damage(modifier.DamageStat, modifier.Operation, modifier.Value);
            }

            return copy;
        }

        private static BattleTriggerDefinition[] CopyTriggers(IReadOnlyList<BattleTriggerDefinition> triggers)
        {
            if (triggers == null)
            {
                throw new ArgumentNullException(nameof(triggers));
            }

            var copy = new BattleTriggerDefinition[triggers.Count];
            for (var i = 0; i < triggers.Count; i++)
            {
                copy[i] = triggers[i] ?? throw new ArgumentNullException(nameof(triggers));
            }

            return copy;
        }
    }
}
