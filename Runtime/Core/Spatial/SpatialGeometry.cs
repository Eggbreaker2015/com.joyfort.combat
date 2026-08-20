using System;
using Combat.Core.Battle;

namespace Combat.Core.Spatial
{
    internal static class SpatialGeometry
    {
        public static bool CirclesOverlap(
            BattleVector2 firstPosition,
            BattleScalar firstRadius,
            BattleVector2 secondPosition,
            BattleScalar secondRadius)
        {
            ValidateRadius(firstRadius, nameof(firstRadius));
            ValidateRadius(secondRadius, nameof(secondRadius));
            SpatialDomain.ValidatePosition(firstPosition, nameof(firstPosition));
            SpatialDomain.ValidatePosition(secondPosition, nameof(secondPosition));

            BattleScalar combinedRadius = firstRadius + secondRadius;
            return BattleVector2.SqrDistanceScalar(firstPosition, secondPosition)
                <= combinedRadius * combinedRadius;
        }

        public static bool TrySweepCircleAgainstCircle(
            BattleVector2 start,
            BattleVector2 delta,
            BattleScalar movingRadius,
            BattleVector2 targetPosition,
            BattleScalar targetRadius,
            out SpatialSweepHit hit)
        {
            ValidateRadius(movingRadius, nameof(movingRadius));
            ValidateRadius(targetRadius, nameof(targetRadius));
            SpatialDomain.ValidatePosition(start, nameof(start));
            SpatialDomain.ValidatePosition(targetPosition, nameof(targetPosition));
            SpatialDomain.ValidateStep(delta, nameof(delta));

            BattleVector2 relativeStart = start - targetPosition;
            BattleScalar combinedRadius = movingRadius + targetRadius;
            BattleScalar c = SpatialMath.Dot(relativeStart, relativeStart)
                - combinedRadius * combinedRadius;
            if (c <= BattleScalar.Zero)
            {
                bool startedOverlapping = c < BattleScalar.Zero;
                BattleVector2 normal = ResolveNormal(relativeStart, delta);
                hit = CreateHit(
                    BattleScalar.Zero,
                    start,
                    movingRadius,
                    normal,
                    startedOverlapping);
                return true;
            }

            BattleScalar lengthSquared = SpatialMath.Dot(delta, delta);
            if (lengthSquared <= BattleScalar.Epsilon)
            {
                hit = default;
                return false;
            }

            BattleScalar length = BattleScalar.Sqrt(lengthSquared);
            BattleVector2 direction = delta / length;
            BattleScalar projection = -SpatialMath.Dot(relativeStart, direction);
            if (projection < BattleScalar.Zero)
            {
                hit = default;
                return false;
            }

            BattleScalar radiusSquared = combinedRadius * combinedRadius;
            BattleScalar closestDistanceSquared = SpatialMath.Dot(relativeStart, relativeStart)
                - projection * projection;
            if (closestDistanceSquared < BattleScalar.Zero)
            {
                closestDistanceSquared = BattleScalar.Zero;
            }

            if (closestDistanceSquared > radiusSquared)
            {
                hit = default;
                return false;
            }

            BattleScalar contactOffsetSquared = radiusSquared - closestDistanceSquared;
            if (contactOffsetSquared < BattleScalar.Zero)
            {
                contactOffsetSquared = BattleScalar.Zero;
            }

            BattleScalar contactDistance = projection - BattleScalar.Sqrt(contactOffsetSquared);
            if (contactDistance < BattleScalar.Zero)
            {
                contactDistance = BattleScalar.Zero;
            }

            if (contactDistance > length)
            {
                hit = default;
                return false;
            }

            BattleScalar fraction = contactDistance / length;
            BattleVector2 position = start + delta * fraction;
            BattleVector2 normalAtHit = ResolveNormal(position - targetPosition, delta);
            hit = CreateHit(
                fraction,
                position,
                movingRadius,
                normalAtHit,
                startedOverlapping: false);
            return true;
        }

        public static bool CircleOverlapsAabb(
            BattleVector2 circlePosition,
            BattleScalar circleRadius,
            SpatialAabb bounds)
        {
            ValidateRadius(circleRadius, nameof(circleRadius));
            SpatialDomain.ValidatePosition(circlePosition, nameof(circlePosition));

            BattleScalar closestX = SpatialMath.Clamp(
                circlePosition.XScalar,
                bounds.Minimum.XScalar,
                bounds.Maximum.XScalar);
            BattleScalar closestY = SpatialMath.Clamp(
                circlePosition.YScalar,
                bounds.Minimum.YScalar,
                bounds.Maximum.YScalar);
            var closest = new BattleVector2(closestX, closestY);
            return BattleVector2.SqrDistanceScalar(circlePosition, closest)
                <= circleRadius * circleRadius;
        }

        public static bool TrySweepCircleAgainstAabb(
            BattleVector2 start,
            BattleVector2 delta,
            BattleScalar movingRadius,
            SpatialAabb bounds,
            out SpatialSweepHit hit)
        {
            ValidateRadius(movingRadius, nameof(movingRadius));
            SpatialDomain.ValidatePosition(start, nameof(start));
            SpatialDomain.ValidateStep(delta, nameof(delta));
            BattleScalar closestX = SpatialMath.Clamp(
                start.XScalar,
                bounds.Minimum.XScalar,
                bounds.Maximum.XScalar);
            BattleScalar closestY = SpatialMath.Clamp(
                start.YScalar,
                bounds.Minimum.YScalar,
                bounds.Maximum.YScalar);
            var closest = new BattleVector2(closestX, closestY);
            BattleVector2 separation = start - closest;
            BattleScalar separationSquared = separation.SqrMagnitudeScalar;
            BattleScalar radiusSquared = movingRadius * movingRadius;
            bool centerInside = start.XScalar > bounds.Minimum.XScalar
                && start.XScalar < bounds.Maximum.XScalar
                && start.YScalar > bounds.Minimum.YScalar
                && start.YScalar < bounds.Maximum.YScalar;
            bool strictlyOverlapping = centerInside
                || separationSquared < radiusSquared;
            bool startsTouching = separationSquared == radiusSquared;
            BattleVector2 contactSeparation = separation;
            bool zeroRadiusBoundaryContact = startsTouching
                && movingRadius == BattleScalar.Zero
                && !centerInside;
            if (startsTouching
                && contactSeparation.SqrMagnitudeScalar == BattleScalar.Zero
                && !centerInside)
            {
                contactSeparation = ResolveAabbBoundaryNormal(start, bounds);
            }

            bool ignoreInitialTouch = startsTouching
                && !centerInside
                && (zeroRadiusBoundaryContact
                    ? !IsEnteringAabbFromBoundary(start, delta, bounds)
                    : SpatialMath.Dot(delta, contactSeparation)
                        >= BattleScalar.Zero);
            if (strictlyOverlapping
                || startsTouching && !ignoreInitialTouch)
            {
                BattleVector2 overlapNormal = contactSeparation
                    .SqrMagnitudeScalar > BattleScalar.Epsilon
                    ? contactSeparation.Normalized
                    : ResolveNormal(start - bounds.Center, delta);
                hit = new SpatialSweepHit(
                    BattleScalar.Zero,
                    start,
                    start - overlapNormal * movingRadius,
                    overlapNormal,
                    startedOverlapping: true);
                return true;
            }

            var found = false;
            BattleScalar bestFraction = BattleScalar.One;
            TryFace(
                start.XScalar,
                start.YScalar,
                delta.XScalar,
                delta.YScalar,
                bounds.Minimum.XScalar - movingRadius,
                bounds.Minimum.YScalar,
                bounds.Maximum.YScalar,
                ignoreInitialTouch,
                ref found,
                ref bestFraction);
            TryFace(
                start.XScalar,
                start.YScalar,
                delta.XScalar,
                delta.YScalar,
                bounds.Maximum.XScalar + movingRadius,
                bounds.Minimum.YScalar,
                bounds.Maximum.YScalar,
                ignoreInitialTouch,
                ref found,
                ref bestFraction);
            TryFace(
                start.YScalar,
                start.XScalar,
                delta.YScalar,
                delta.XScalar,
                bounds.Minimum.YScalar - movingRadius,
                bounds.Minimum.XScalar,
                bounds.Maximum.XScalar,
                ignoreInitialTouch,
                ref found,
                ref bestFraction);
            TryFace(
                start.YScalar,
                start.XScalar,
                delta.YScalar,
                delta.XScalar,
                bounds.Maximum.YScalar + movingRadius,
                bounds.Minimum.XScalar,
                bounds.Maximum.XScalar,
                ignoreInitialTouch,
                ref found,
                ref bestFraction);

            TryCorner(start, delta, movingRadius, bounds.Minimum, ignoreInitialTouch, ref found, ref bestFraction);
            TryCorner(
                start,
                delta,
                movingRadius,
                new BattleVector2(bounds.Minimum.XScalar, bounds.Maximum.YScalar),
                ignoreInitialTouch,
                ref found,
                ref bestFraction);
            TryCorner(
                start,
                delta,
                movingRadius,
                new BattleVector2(bounds.Maximum.XScalar, bounds.Minimum.YScalar),
                ignoreInitialTouch,
                ref found,
                ref bestFraction);
            TryCorner(start, delta, movingRadius, bounds.Maximum, ignoreInitialTouch, ref found, ref bestFraction);

            if (!found)
            {
                hit = default;
                return false;
            }

            BattleVector2 position = start + delta * bestFraction;
            BattleScalar hitClosestX = SpatialMath.Clamp(
                position.XScalar,
                bounds.Minimum.XScalar,
                bounds.Maximum.XScalar);
            BattleScalar hitClosestY = SpatialMath.Clamp(
                position.YScalar,
                bounds.Minimum.YScalar,
                bounds.Maximum.YScalar);
            BattleVector2 hitSeparation = position
                - new BattleVector2(hitClosestX, hitClosestY);
            BattleVector2 normal = hitSeparation.SqrMagnitudeScalar
                    > BattleScalar.Epsilon
                ? hitSeparation.Normalized
                : ResolveAabbBoundaryNormal(position, bounds);
            if (normal.SqrMagnitudeScalar <= BattleScalar.Epsilon)
            {
                normal = ResolveNormal(position - bounds.Center, delta);
            }

            hit = new SpatialSweepHit(
                bestFraction,
                position,
                position - normal * movingRadius,
                normal,
                startedOverlapping: false);
            return true;
        }

        private static void TryFace(
            BattleScalar primaryStart,
            BattleScalar secondaryStart,
            BattleScalar primaryDelta,
            BattleScalar secondaryDelta,
            BattleScalar plane,
            BattleScalar secondaryMinimum,
            BattleScalar secondaryMaximum,
            bool ignoreInitialTouch,
            ref bool found,
            ref BattleScalar bestFraction)
        {
            if (primaryDelta == BattleScalar.Zero)
            {
                return;
            }

            BattleScalar candidate = (plane - primaryStart) / primaryDelta;
            if (candidate < BattleScalar.Zero
                || candidate > BattleScalar.One
                || ignoreInitialTouch && candidate == BattleScalar.Zero
                || found && candidate >= bestFraction)
            {
                return;
            }

            BattleScalar secondary = secondaryStart + secondaryDelta * candidate;
            if (secondary < secondaryMinimum || secondary > secondaryMaximum)
            {
                return;
            }

            found = true;
            bestFraction = candidate;
        }

        private static void TryCorner(
            BattleVector2 start,
            BattleVector2 delta,
            BattleScalar movingRadius,
            BattleVector2 corner,
            bool ignoreInitialTouch,
            ref bool found,
            ref BattleScalar bestFraction)
        {
            if (!TrySweepCircleAgainstCircle(
                    start,
                    delta,
                    movingRadius,
                    corner,
                    BattleScalar.Zero,
                    out SpatialSweepHit cornerHit)
                || ignoreInitialTouch
                    && cornerHit.Fraction == BattleScalar.Zero
                || found && cornerHit.Fraction >= bestFraction)
            {
                return;
            }

            found = true;
            bestFraction = cornerHit.Fraction;
        }

        private static BattleVector2 ResolveAabbBoundaryNormal(
            BattleVector2 position,
            SpatialAabb bounds)
        {
            if (position.XScalar == bounds.Minimum.XScalar)
            {
                return new BattleVector2(-BattleScalar.One, BattleScalar.Zero);
            }

            if (position.XScalar == bounds.Maximum.XScalar)
            {
                return BattleVector2.Right;
            }

            if (position.YScalar == bounds.Minimum.YScalar)
            {
                return new BattleVector2(BattleScalar.Zero, -BattleScalar.One);
            }

            if (position.YScalar == bounds.Maximum.YScalar)
            {
                return new BattleVector2(BattleScalar.Zero, BattleScalar.One);
            }

            return BattleVector2.Zero;
        }

        private static bool IsEnteringAabbFromBoundary(
            BattleVector2 position,
            BattleVector2 delta,
            SpatialAabb bounds)
        {
            var hasBoundary = false;
            var allBoundariesMoveInward = true;
            if (position.XScalar == bounds.Minimum.XScalar)
            {
                hasBoundary = true;
                allBoundariesMoveInward &=
                    delta.XScalar > BattleScalar.Zero;
            }

            if (position.XScalar == bounds.Maximum.XScalar)
            {
                hasBoundary = true;
                allBoundariesMoveInward &=
                    delta.XScalar < BattleScalar.Zero;
            }

            if (position.YScalar == bounds.Minimum.YScalar)
            {
                hasBoundary = true;
                allBoundariesMoveInward &=
                    delta.YScalar > BattleScalar.Zero;
            }

            if (position.YScalar == bounds.Maximum.YScalar)
            {
                hasBoundary = true;
                allBoundariesMoveInward &=
                    delta.YScalar < BattleScalar.Zero;
            }

            return hasBoundary && allBoundariesMoveInward;
        }

        private static SpatialSweepHit CreateHit(
            BattleScalar fraction,
            BattleVector2 position,
            BattleScalar movingRadius,
            BattleVector2 normal,
            bool startedOverlapping)
        {
            BattleVector2 point = position - normal * movingRadius;
            return new SpatialSweepHit(
                fraction,
                position,
                point,
                normal,
                startedOverlapping);
        }

        private static BattleVector2 ResolveNormal(
            BattleVector2 relativePosition,
            BattleVector2 delta)
        {
            if (relativePosition.SqrMagnitudeScalar > BattleScalar.Epsilon)
            {
                return relativePosition.Normalized;
            }

            if (delta.SqrMagnitudeScalar > BattleScalar.Epsilon)
            {
                return (delta * -BattleScalar.One).Normalized;
            }

            return BattleVector2.Right;
        }

        private static void ValidateRadius(BattleScalar radius, string parameterName)
        {
            SpatialDomain.ValidateShapeExtent(radius, parameterName);
        }
    }
}
