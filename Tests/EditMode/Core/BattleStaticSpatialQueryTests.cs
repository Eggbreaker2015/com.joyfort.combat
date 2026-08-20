using Combat.Core.Battle;
using NUnit.Framework;

namespace Combat.Tests.Core
{
    public sealed class BattleStaticSpatialQueryTests
    {
        [Test]
        public void TryFindFirstBlockingHit_UsesExpandedAabbAndStableIdTieBreak()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Aabb(9, new BattleVector2(2f, 0f), new BattleVector2(1f, 2f)),
                Aabb(3, new BattleVector2(2f, 0f), new BattleVector2(1f, 2f))
            });

            bool found = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                BattleVector2.Zero,
                new BattleVector2(4f, 0f),
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out BattleStaticSpatialHit hit);

            Assert.That(found, Is.True);
            Assert.That(hit.StableId, Is.EqualTo(3));
            Assert.That(hit.Fraction, Is.EqualTo(BattleScalar.FromFloat(0.3125f)));
            Assert.That(hit.Position, Is.EqualTo(new BattleVector2(1.25f, 0f)));
        }

        [Test]
        public void TryFindFirstBlockingHit_CircleSweepIsContinuous()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Circle(1, new BattleVector2(2f, 0f), BattleScalar.FromFloat(0.5f))
            });

            bool found = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                BattleVector2.Zero,
                new BattleVector2(4f, 0f),
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.WorldProjectile,
                out BattleStaticSpatialHit hit);

            Assert.That(found, Is.True);
            Assert.That(hit.Position, Is.EqualTo(new BattleVector2(1.25f, 0f)));
        }

        [Test]
        public void HasLineOfSight_HonorsEntryMaskAndBlockingCategory()
        {
            var ignoredForLos = new BattleSpatialEntryDefinition(
                stableId: 1,
                shapeType: BattleSpatialShapeType.Aabb,
                center: new BattleVector2(1f, 0f),
                radius: BattleScalar.Zero,
                size: new BattleVector2(0.5f, 2f),
                categoryBits: BattleSpatialCategories.Blocking,
                maskBits: BattleSpatialQueryCategories.UnitMovement);
            var dangerOnly = new BattleSpatialEntryDefinition(
                stableId: 2,
                shapeType: BattleSpatialShapeType.Aabb,
                center: new BattleVector2(2f, 0f),
                radius: BattleScalar.Zero,
                size: new BattleVector2(0.5f, 2f),
                categoryBits: 1u << 1,
                maskBits: uint.MaxValue);
            var map = new BattleSpatialMapDefinition(new[] { ignoredForLos, dangerOnly });

            Assert.That(
                BattleStaticSpatialQuery.HasLineOfSight(
                    map,
                    BattleVector2.Zero,
                    new BattleVector2(3f, 0f)),
                Is.True);
        }

        [Test]
        public void TryFindFirstBlockingHit_DiagonalAabbCornerMissIsNotBoxInflated()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Aabb(1, new BattleVector2(2f, 0f), new BattleVector2(1f, 1f))
            });

            bool found = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1f, 0.5f),
                new BattleVector2(1.5f, 1f),
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);

            Assert.That(found, Is.False);
        }

        [Test]
        public void TryFindFirstBlockingHit_AllowsLeavingAabbContact()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Aabb(1, new BattleVector2(2f, 0f), new BattleVector2(1f, 2f))
            });

            bool leaving = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.25f, 0f),
                BattleVector2.Zero,
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);
            bool entering = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.25f, 0f),
                new BattleVector2(2f, 0f),
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out BattleStaticSpatialHit hit);

            Assert.That(leaving, Is.False);
            Assert.That(entering, Is.True);
            Assert.That(hit.Fraction, Is.EqualTo(BattleScalar.Zero));
        }

        [Test]
        public void TryFindFirstBlockingHit_AllowsLeavingCircleContact()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Circle(1, new BattleVector2(2f, 0f), BattleScalar.FromFloat(0.5f))
            });

            bool found = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.25f, 0f),
                BattleVector2.Zero,
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);

            Assert.That(found, Is.False);
        }

        [Test]
        public void TryFindFirstBlockingHit_ValidatesDomainEvenForEmptyMap()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() =>
                BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                    BattleSpatialMapDefinition.Empty,
                    new BattleVector2(10001f, 0f),
                    BattleVector2.Zero,
                    BattleScalar.Zero,
                    BattleSpatialQueryCategories.LineOfSight,
                    out _));
        }

        [Test]
        public void HasLineOfSight_FromAabbBoundaryBlocksEnteringButAllowsLeaving()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Aabb(1, new BattleVector2(2f, 0f), new BattleVector2(1f, 2f))
            });

            Assert.That(
                BattleStaticSpatialQuery.HasLineOfSight(
                    map,
                    new BattleVector2(1.5f, 0f),
                    new BattleVector2(1f, 0f)),
                Is.True);
            Assert.That(
                BattleStaticSpatialQuery.HasLineOfSight(
                    map,
                    new BattleVector2(1.5f, 0f),
                    new BattleVector2(2f, 0f)),
                Is.False);
        }

        [Test]
        public void TryFindFirstBlockingHit_UnitMovementCanEscapeStrictAabbOverlap()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Aabb(1, new BattleVector2(2f, 0f), new BattleVector2(1f, 2f))
            });

            bool leaving = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.3f, 0f),
                BattleVector2.Zero,
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);
            bool entering = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.3f, 0f),
                new BattleVector2(2f, 0f),
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);

            Assert.That(leaving, Is.False);
            Assert.That(entering, Is.True);
        }

        [Test]
        public void TryFindFirstBlockingHit_UnitMovementCanEscapeStrictCircleOverlap()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Circle(1, new BattleVector2(2f, 0f), BattleScalar.FromFloat(0.5f))
            });

            bool leaving = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.3f, 0f),
                BattleVector2.Zero,
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);
            bool entering = BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                map,
                new BattleVector2(1.3f, 0f),
                new BattleVector2(2f, 0f),
                BattleScalar.FromFloat(0.25f),
                BattleSpatialQueryCategories.UnitMovement,
                out _);

            Assert.That(leaving, Is.False);
            Assert.That(entering, Is.True);
        }

        [Test]
        public void HasLineOfSight_FromExactAabbCornerAllowsAnyNonEnteringDirection()
        {
            var map = new BattleSpatialMapDefinition(new[]
            {
                Aabb(1, new BattleVector2(1.5f, 1.5f), new BattleVector2(1f, 1f))
            });

            Assert.That(
                BattleStaticSpatialQuery.HasLineOfSight(
                    map,
                    new BattleVector2(1f, 1f),
                    new BattleVector2(2f, 0f)),
                Is.True);
            Assert.That(
                BattleStaticSpatialQuery.HasLineOfSight(
                    map,
                    new BattleVector2(1f, 1f),
                    new BattleVector2(2f, 2f)),
                Is.False);
        }

        private static BattleSpatialEntryDefinition Aabb(
            int stableId,
            BattleVector2 center,
            BattleVector2 size)
        {
            return new BattleSpatialEntryDefinition(
                stableId,
                BattleSpatialShapeType.Aabb,
                center,
                BattleScalar.Zero,
                size,
                BattleSpatialCategories.Blocking,
                uint.MaxValue);
        }

        private static BattleSpatialEntryDefinition Circle(
            int stableId,
            BattleVector2 center,
            BattleScalar radius)
        {
            return new BattleSpatialEntryDefinition(
                stableId,
                BattleSpatialShapeType.Circle,
                center,
                radius,
                BattleVector2.Zero,
                BattleSpatialCategories.Blocking,
                uint.MaxValue);
        }
    }
}
