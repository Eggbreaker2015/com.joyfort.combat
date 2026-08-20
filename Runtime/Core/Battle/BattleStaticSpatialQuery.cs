using System;
using Combat.Core.Spatial;

namespace Combat.Core.Battle
{
    public readonly struct BattleStaticSpatialHit
    {
        public BattleStaticSpatialHit(
            int stableId,
            BattleScalar fraction,
            BattleVector2 position)
        {
            StableId = stableId > 0
                ? stableId
                : throw new ArgumentOutOfRangeException(nameof(stableId));
            Fraction = fraction >= BattleScalar.Zero
                && fraction <= BattleScalar.One
                ? fraction
                : throw new ArgumentOutOfRangeException(nameof(fraction));
            Position = position;
        }

        public int StableId { get; }
        public BattleScalar Fraction { get; }
        public BattleVector2 Position { get; }
    }

    public static class BattleStaticSpatialQuery
    {
        private static BattleScalar Half =>
            BattleScalar.FromRaw(BattleScalar.One.RawValue / 2L);

        public static bool HasLineOfSight(
            BattleSpatialMapDefinition map,
            BattleVector2 start,
            BattleVector2 end)
        {
            return !TryFindFirstBlockingHit(
                map,
                start,
                end,
                BattleScalar.Zero,
                BattleSpatialQueryCategories.LineOfSight,
                out _);
        }

        public static bool TryFindFirstBlockingHit(
            BattleSpatialMapDefinition map,
            BattleVector2 start,
            BattleVector2 end,
            BattleScalar movingRadius,
            uint queryCategoryBits,
            out BattleStaticSpatialHit hit)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            if (movingRadius < BattleScalar.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(movingRadius));
            }

            if (queryCategoryBits == 0u)
            {
                throw new ArgumentOutOfRangeException(nameof(queryCategoryBits));
            }

            SpatialDomain.ValidatePosition(start, nameof(start));
            SpatialDomain.ValidatePosition(end, nameof(end));
            SpatialDomain.ValidateShapeExtent(movingRadius, nameof(movingRadius));
            SpatialDomain.ValidateStep(end - start, nameof(end));

            var queryFilter = new SpatialCollisionFilter(
                queryCategoryBits,
                BattleSpatialCategories.Blocking);
            BattleVector2 delta = end - start;
            var found = false;
            BattleScalar bestFraction = BattleScalar.One;
            int bestStableId = int.MaxValue;
            for (var i = 0; i < map.Entries.Count; i++)
            {
                BattleSpatialEntryDefinition entry = map.Entries[i];
                var entryFilter = new SpatialCollisionFilter(
                    entry.CategoryBits,
                    entry.MaskBits);
                if (!queryFilter.Allows(entryFilter)
                    || !TrySweep(
                        entry,
                        start,
                        delta,
                        movingRadius,
                        queryCategoryBits,
                        out BattleScalar fraction))
                {
                    continue;
                }

                if (!found
                    || fraction < bestFraction
                    || fraction == bestFraction
                    && entry.StableId < bestStableId)
                {
                    found = true;
                    bestFraction = fraction;
                    bestStableId = entry.StableId;
                }
            }

            if (!found)
            {
                hit = default;
                return false;
            }

            hit = new BattleStaticSpatialHit(
                bestStableId,
                bestFraction,
                start + delta * bestFraction);
            return true;
        }

        private static bool TrySweep(
            BattleSpatialEntryDefinition entry,
            BattleVector2 start,
            BattleVector2 delta,
            BattleScalar movingRadius,
            uint queryCategoryBits,
            out BattleScalar fraction)
        {
            if (queryCategoryBits
                    == BattleSpatialQueryCategories.UnitMovement
                && IsEscapingStrictOverlap(
                    entry,
                    start,
                    delta,
                    movingRadius))
            {
                fraction = default;
                return false;
            }

            switch (entry.ShapeType)
            {
                case BattleSpatialShapeType.Circle:
                    BattleVector2 relativeStart = start - entry.Center;
                    BattleScalar combinedRadius =
                        movingRadius + entry.Radius;
                    if (relativeStart.SqrMagnitudeScalar
                            == combinedRadius * combinedRadius
                        && SpatialMath.Dot(delta, relativeStart)
                            >= BattleScalar.Zero)
                    {
                        fraction = default;
                        return false;
                    }

                    if (SpatialGeometry.TrySweepCircleAgainstCircle(
                        start,
                        delta,
                        movingRadius,
                        entry.Center,
                        entry.Radius,
                        out SpatialSweepHit circleHit))
                    {
                        fraction = circleHit.Fraction;
                        return true;
                    }

                    fraction = default;
                    return false;
                case BattleSpatialShapeType.Aabb:
                    BattleVector2 halfSize = entry.Size * Half;
                    if (SpatialGeometry.TrySweepCircleAgainstAabb(
                        start,
                        delta,
                        movingRadius,
                        new SpatialAabb(entry.Center, halfSize),
                        out SpatialSweepHit aabbHit))
                    {
                        fraction = aabbHit.Fraction;
                        return true;
                    }

                    fraction = default;
                    return false;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(entry),
                        entry.ShapeType,
                        "Unsupported battle spatial shape.");
            }
        }

        private static bool IsEscapingStrictOverlap(
            BattleSpatialEntryDefinition entry,
            BattleVector2 start,
            BattleVector2 delta,
            BattleScalar movingRadius)
        {
            if (delta.SqrMagnitudeScalar <= BattleScalar.Epsilon)
            {
                return false;
            }

            switch (entry.ShapeType)
            {
                case BattleSpatialShapeType.Circle:
                    BattleVector2 relativeStart = start - entry.Center;
                    BattleScalar combinedRadius =
                        movingRadius + entry.Radius;
                    if (relativeStart.SqrMagnitudeScalar
                        >= combinedRadius * combinedRadius)
                    {
                        return false;
                    }

                    return relativeStart.SqrMagnitudeScalar
                            <= BattleScalar.Epsilon
                        || SpatialMath.Dot(delta, relativeStart)
                            > BattleScalar.Zero;
                case BattleSpatialShapeType.Aabb:
                    BattleVector2 halfSize = entry.Size * Half;
                    var bounds = new SpatialAabb(entry.Center, halfSize);
                    BattleScalar closestX = SpatialMath.Clamp(
                        start.XScalar,
                        bounds.Minimum.XScalar,
                        bounds.Maximum.XScalar);
                    BattleScalar closestY = SpatialMath.Clamp(
                        start.YScalar,
                        bounds.Minimum.YScalar,
                        bounds.Maximum.YScalar);
                    BattleVector2 separation = start
                        - new BattleVector2(closestX, closestY);
                    BattleScalar radiusSquared =
                        movingRadius * movingRadius;
                    bool centerInside = start.XScalar
                            > bounds.Minimum.XScalar
                        && start.XScalar < bounds.Maximum.XScalar
                        && start.YScalar > bounds.Minimum.YScalar
                        && start.YScalar < bounds.Maximum.YScalar;
                    if (!centerInside
                        && separation.SqrMagnitudeScalar
                            >= radiusSquared)
                    {
                        return false;
                    }

                    if (separation.SqrMagnitudeScalar
                        > BattleScalar.Epsilon)
                    {
                        return SpatialMath.Dot(delta, separation)
                            > BattleScalar.Zero;
                    }

                    return IsMovingTowardsNearestAabbExit(
                        start,
                        delta,
                        bounds,
                        movingRadius);
                default:
                    return false;
            }
        }

        private static bool IsMovingTowardsNearestAabbExit(
            BattleVector2 start,
            BattleVector2 delta,
            SpatialAabb bounds,
            BattleScalar movingRadius)
        {
            BattleScalar leftDistance = start.XScalar
                - (bounds.Minimum.XScalar - movingRadius);
            BattleScalar rightDistance = bounds.Maximum.XScalar
                + movingRadius - start.XScalar;
            BattleScalar bottomDistance = start.YScalar
                - (bounds.Minimum.YScalar - movingRadius);
            BattleScalar topDistance = bounds.Maximum.YScalar
                + movingRadius - start.YScalar;
            BattleScalar nearest = Minimum(
                Minimum(leftDistance, rightDistance),
                Minimum(bottomDistance, topDistance));
            return leftDistance == nearest
                    && delta.XScalar < BattleScalar.Zero
                || rightDistance == nearest
                    && delta.XScalar > BattleScalar.Zero
                || bottomDistance == nearest
                    && delta.YScalar < BattleScalar.Zero
                || topDistance == nearest
                    && delta.YScalar > BattleScalar.Zero;
        }

        private static BattleScalar Minimum(
            BattleScalar left,
            BattleScalar right)
        {
            return left <= right ? left : right;
        }

    }
}
