using System;

namespace Combat.Core.Battle
{
    public enum BattleUnitLocomotionMode
    {
        Hold = 1,
        MoveToPosition = 2,
        AutomaticApproach = 3
    }

    public enum BattleUnitEngagementMode
    {
        Disabled = 1,
        Automatic = 2,
        FocusTarget = 3
    }

    public enum BattleActionInterruptionMode
    {
        Preserve = 1,
        Interrupt = 2
    }

    public enum UnitOrderLifecycleState
    {
        Active = 1,
        Completed = 2
    }

    public enum UnitOrderRejectionReason
    {
        None = 0,
        InvalidFocusTarget = 1
    }

    public readonly struct BattleUnitOrder : IEquatable<BattleUnitOrder>
    {
        private BattleUnitOrder(
            BattleUnitLocomotionMode locomotionMode,
            BattleUnitEngagementMode engagementMode,
            BattleVector2 destination,
            BattleScalar arrivalTolerance,
            UnitId focusTargetUnitId)
        {
            LocomotionMode = ValidateLocomotionMode(locomotionMode);
            EngagementMode = ValidateEngagementMode(engagementMode);

            if (locomotionMode == BattleUnitLocomotionMode.MoveToPosition)
            {
                if (arrivalTolerance <= BattleScalar.Zero)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(arrivalTolerance),
                        "MoveToPosition requires a positive arrival tolerance.");
                }
            }
            else if (!destination.Equals(BattleVector2.Zero)
                || arrivalTolerance != BattleScalar.Zero)
            {
                throw new ArgumentException(
                    "Only MoveToPosition orders may carry a destination and arrival tolerance.");
            }

            if (engagementMode == BattleUnitEngagementMode.FocusTarget)
            {
                if (focusTargetUnitId.Value <= 0)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(focusTargetUnitId),
                        "FocusTarget requires a valid target unit id.");
                }
            }
            else if (focusTargetUnitId.Value != 0)
            {
                throw new ArgumentException(
                    "Only FocusTarget engagement may carry a focus target.");
            }

            Destination = destination;
            ArrivalTolerance = arrivalTolerance;
            FocusTargetUnitId = focusTargetUnitId;
        }

        public BattleUnitLocomotionMode LocomotionMode { get; }
        public BattleUnitEngagementMode EngagementMode { get; }
        public BattleVector2 Destination { get; }
        public BattleScalar ArrivalTolerance { get; }
        public UnitId FocusTargetUnitId { get; }
        public bool IsValid =>
            (LocomotionMode == BattleUnitLocomotionMode.Hold
                || LocomotionMode == BattleUnitLocomotionMode.MoveToPosition
                || LocomotionMode == BattleUnitLocomotionMode.AutomaticApproach)
            && (EngagementMode == BattleUnitEngagementMode.Disabled
                || EngagementMode == BattleUnitEngagementMode.Automatic
                || EngagementMode == BattleUnitEngagementMode.FocusTarget);

        public static BattleUnitOrder Automatic()
        {
            return new BattleUnitOrder(
                BattleUnitLocomotionMode.AutomaticApproach,
                BattleUnitEngagementMode.Automatic,
                default,
                default,
                default);
        }

        public static BattleUnitOrder Hold(
            BattleUnitEngagementMode engagementMode =
                BattleUnitEngagementMode.Disabled,
            UnitId focusTargetUnitId = default)
        {
            return new BattleUnitOrder(
                BattleUnitLocomotionMode.Hold,
                engagementMode,
                default,
                default,
                focusTargetUnitId);
        }

        public static BattleUnitOrder MoveToPosition(
            BattleVector2 destination,
            BattleScalar arrivalTolerance,
            BattleUnitEngagementMode engagementMode =
                BattleUnitEngagementMode.Disabled,
            UnitId focusTargetUnitId = default)
        {
            return new BattleUnitOrder(
                BattleUnitLocomotionMode.MoveToPosition,
                engagementMode,
                destination,
                arrivalTolerance,
                focusTargetUnitId);
        }

        public static BattleUnitOrder FocusTarget(
            UnitId focusTargetUnitId,
            BattleUnitLocomotionMode locomotionMode =
                BattleUnitLocomotionMode.AutomaticApproach)
        {
            switch (locomotionMode)
            {
                case BattleUnitLocomotionMode.Hold:
                    return Hold(
                        BattleUnitEngagementMode.FocusTarget,
                        focusTargetUnitId);
                case BattleUnitLocomotionMode.AutomaticApproach:
                    return new BattleUnitOrder(
                        locomotionMode,
                        BattleUnitEngagementMode.FocusTarget,
                        default,
                        default,
                        focusTargetUnitId);
                case BattleUnitLocomotionMode.MoveToPosition:
                    throw new ArgumentException(
                        "Use MoveToPosition to provide destination data.",
                        nameof(locomotionMode));
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(locomotionMode),
                        locomotionMode,
                        "Unsupported locomotion mode.");
            }
        }

        public bool Equals(BattleUnitOrder other)
        {
            return LocomotionMode == other.LocomotionMode
                && EngagementMode == other.EngagementMode
                && Destination.Equals(other.Destination)
                && ArrivalTolerance.Equals(other.ArrivalTolerance)
                && FocusTargetUnitId.Equals(other.FocusTargetUnitId);
        }

        public override bool Equals(object obj)
        {
            return obj is BattleUnitOrder other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = (int)LocomotionMode;
                hash = (hash * 397) ^ (int)EngagementMode;
                hash = (hash * 397) ^ Destination.GetHashCode();
                hash = (hash * 397) ^ ArrivalTolerance.GetHashCode();
                hash = (hash * 397) ^ FocusTargetUnitId.GetHashCode();
                return hash;
            }
        }

        public override string ToString()
        {
            switch (LocomotionMode)
            {
                case BattleUnitLocomotionMode.MoveToPosition:
                    return $"{LocomotionMode}({Destination}, tolerance {ArrivalTolerance}) + {FormatEngagement()}";
                case BattleUnitLocomotionMode.Hold:
                case BattleUnitLocomotionMode.AutomaticApproach:
                    return $"{LocomotionMode} + {FormatEngagement()}";
                default:
                    return "Invalid";
            }
        }

        public static bool operator ==(
            BattleUnitOrder left,
            BattleUnitOrder right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(
            BattleUnitOrder left,
            BattleUnitOrder right)
        {
            return !left.Equals(right);
        }

        private static BattleUnitLocomotionMode ValidateLocomotionMode(
            BattleUnitLocomotionMode mode)
        {
            switch (mode)
            {
                case BattleUnitLocomotionMode.Hold:
                case BattleUnitLocomotionMode.MoveToPosition:
                case BattleUnitLocomotionMode.AutomaticApproach:
                    return mode;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(mode),
                        mode,
                        "Unsupported unit locomotion mode.");
            }
        }

        private static BattleUnitEngagementMode ValidateEngagementMode(
            BattleUnitEngagementMode mode)
        {
            switch (mode)
            {
                case BattleUnitEngagementMode.Disabled:
                case BattleUnitEngagementMode.Automatic:
                case BattleUnitEngagementMode.FocusTarget:
                    return mode;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(mode),
                        mode,
                        "Unsupported unit engagement mode.");
            }
        }

        private string FormatEngagement()
        {
            return EngagementMode == BattleUnitEngagementMode.FocusTarget
                ? $"{EngagementMode}({FocusTargetUnitId.Value})"
                : EngagementMode.ToString();
        }
    }

    public readonly struct UnitOrderSnapshot
    {
        public UnitOrderSnapshot(
            int revision,
            BattleUnitOrder order,
            UnitOrderLifecycleState lifecycleState)
        {
            Revision = revision > 0
                ? revision
                : throw new ArgumentOutOfRangeException(nameof(revision));
            Order = order;
            LifecycleState = lifecycleState == UnitOrderLifecycleState.Active
                || lifecycleState == UnitOrderLifecycleState.Completed
                    ? lifecycleState
                    : throw new ArgumentOutOfRangeException(
                        nameof(lifecycleState));
        }

        public int Revision { get; }
        public BattleUnitOrder Order { get; }
        public UnitOrderLifecycleState LifecycleState { get; }
    }
}
