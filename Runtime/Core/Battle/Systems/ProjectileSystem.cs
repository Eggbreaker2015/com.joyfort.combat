using System;
using System.Collections.Generic;
using Combat.Foundation.Events;

namespace Combat.Core.Battle
{
    internal static class ProjectileSystem
    {
        internal sealed class Scratch
        {
            private const int DefaultProjectileCapacity = 32;
            private const int DefaultTargetCapacity = 32;

            private readonly List<ProjectileCollisionSnapshot> _projectileSnapshots = new List<ProjectileCollisionSnapshot>(DefaultProjectileCapacity);
            private readonly List<ProjectileTargetSnapshot> _targetSnapshots = new List<ProjectileTargetSnapshot>(DefaultTargetCapacity);
            private readonly List<BattleUnitQueryResult> _unitSnapshots = new List<BattleUnitQueryResult>(DefaultTargetCapacity);
            private readonly List<ProjectileHit> _hits = new List<ProjectileHit>(DefaultProjectileCapacity);
            private readonly List<ProjectileHitContext> _resolvedHits = new List<ProjectileHitContext>(DefaultProjectileCapacity);
            private readonly List<ExpiredProjectile> _expiredProjectiles = new List<ExpiredProjectile>(DefaultProjectileCapacity);
            private readonly List<WallBlockedProjectile> _wallBlockedProjectiles = new List<WallBlockedProjectile>(DefaultProjectileCapacity);
            private readonly HashSet<EntityId> _destroyedProjectiles = new HashSet<EntityId>();
            private readonly HashSet<ProjectileId> _exhaustedProjectiles = new HashSet<ProjectileId>();

            internal List<ProjectileCollisionSnapshot> ProjectileSnapshots => _projectileSnapshots;
            internal List<ProjectileTargetSnapshot> TargetSnapshots => _targetSnapshots;
            internal List<BattleUnitQueryResult> UnitSnapshots => _unitSnapshots;
            internal List<ProjectileHit> Hits => _hits;
            internal List<ProjectileHitContext> ResolvedHits => _resolvedHits;
            internal List<ExpiredProjectile> ExpiredProjectiles => _expiredProjectiles;
            internal List<WallBlockedProjectile> WallBlockedProjectiles => _wallBlockedProjectiles;
            internal HashSet<EntityId> DestroyedProjectiles => _destroyedProjectiles;
            internal HashSet<ProjectileId> ExhaustedProjectiles => _exhaustedProjectiles;

            public void Clear()
            {
                ProjectileSnapshots.Clear();
                TargetSnapshots.Clear();
                UnitSnapshots.Clear();
                Hits.Clear();
                ResolvedHits.Clear();
                ExpiredProjectiles.Clear();
                WallBlockedProjectiles.Clear();
                DestroyedProjectiles.Clear();
                ExhaustedProjectiles.Clear();
            }

            public void EnsureCapacity(int projectileCapacity, int targetCapacity)
            {
                EnsureListCapacity(ProjectileSnapshots, projectileCapacity);
                EnsureListCapacity(TargetSnapshots, targetCapacity);
                EnsureListCapacity(UnitSnapshots, targetCapacity);
                EnsureListCapacity(Hits, projectileCapacity);
                EnsureListCapacity(ResolvedHits, projectileCapacity);
                EnsureListCapacity(ExpiredProjectiles, projectileCapacity);
                EnsureListCapacity(WallBlockedProjectiles, projectileCapacity);
            }

            private static void EnsureListCapacity<T>(List<T> list, int capacity)
            {
                if (list.Capacity < capacity)
                {
                    list.Capacity = capacity;
                }
            }
        }

        public static void Run(
            BattleWorld world,
            IProjectileCollisionDetector collisionDetector,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick,
            ProjectileCullingBounds cullingBounds = default)
        {
            if (world.ProjectileComponents.Entities.Count == 0)
            {
                return;
            }

            Run(world, collisionDetector, events, eventSequence, tick, new Scratch(), cullingBounds);
        }

        public static void Run(
            BattleWorld world,
            IProjectileCollisionDetector collisionDetector,
            EventBuffer<BattleEvent> events,
            EventSequence eventSequence,
            BattleTick tick,
            Scratch scratch,
            ProjectileCullingBounds cullingBounds = default)
        {
            if (scratch == null)
            {
                throw new ArgumentNullException(nameof(scratch));
            }

            IReadOnlyList<EntityId> projectileEntities = world.ProjectileComponents.Entities;
            if (projectileEntities.Count == 0)
            {
                scratch.Clear();
                return;
            }

            scratch.Clear();
            scratch.EnsureCapacity(projectileEntities.Count, world.UnitComponents.Entities.Count);
            List<ProjectileCollisionSnapshot> projectileSnapshots = scratch.ProjectileSnapshots;
            List<ProjectileHit> hits = scratch.Hits;
            List<ExpiredProjectile> expiredProjectiles = scratch.ExpiredProjectiles;
            List<WallBlockedProjectile> wallBlockedProjectiles =
                scratch.WallBlockedProjectiles;
            HashSet<EntityId> destroyedProjectiles = scratch.DestroyedProjectiles;
            for (var i = 0; i < projectileEntities.Count; i++)
            {
                EntityId entity = projectileEntities[i];
                if (ProjectileLifecycle.HasPendingDestroy(world, entity)
                    || !world.ProjectileComponents.TryGet(entity, out ProjectileComponent projectile)
                    || tick.Value < projectile.ActivateOnTick.Value)
                {
                    continue;
                }

                BattleVector2 startPosition = projectile.Position;
                if (projectile.Category == ProjectileCategory.LockedTarget)
                {
                    bool hasOriginalTargetPosition =
                        TryResolveLockedTargetPosition(
                        world,
                        projectile,
                        out BattleVector2 targetPosition);
                    bool hasActiveTarget = hasOriginalTargetPosition
                        && world.IsBattlefieldActiveUnit(
                            projectile.LockedTarget);
                    BattleVector2 lastValidTargetPosition =
                        hasOriginalTargetPosition
                        ? targetPosition
                        : projectile.LastValidTargetPosition;
                    int lockedNextLifetime =
                        projectile.LifetimeRemainingTicks - 1;
                    BattleVector2 lockedNextPosition = AdvanceLockedTarget(
                        startPosition,
                        lastValidTargetPosition,
                        projectile.Velocity.MagnitudeScalar,
                        lockedNextLifetime <= 0,
                        out bool reachedTargetPosition);
                    ProjectileComponent lockedUpdated =
                        projectile.WithLockedTargetState(
                            lockedNextPosition,
                            lastValidTargetPosition,
                            lockedNextLifetime > 1 ? lockedNextLifetime : 1);
                    world.ProjectileComponents.Set(entity, lockedUpdated);
                    events.Write(BattleEvent.ProjectileMoved(
                        eventSequence.Next(),
                        tick,
                        projectile.ProjectileId,
                        lockedNextPosition));

                    if (reachedTargetPosition)
                    {
                        if (hasActiveTarget)
                        {
                            hits.Add(new ProjectileHit(
                                projectile.ProjectileId,
                                entity,
                                projectile.LockedTargetUnitId,
                                projectile.LockedTarget,
                                lockedNextPosition,
                                BattleScalar.One));
                        }
                        else
                        {
                            expiredProjectiles.Add(new ExpiredProjectile(
                                projectile.ProjectileId,
                                entity));
                        }
                    }

                    continue;
                }

                BattleVector2 nextPosition = ProjectileMotion.Advance(projectile);
                int nextLifetime = projectile.LifetimeRemainingTicks - 1;
                BattleStaticSpatialHit wallHit = default;
                bool hitsWall = projectile.WallInteraction
                        == ProjectileWallInteraction.Blocked
                    && BattleStaticSpatialQuery.TryFindFirstBlockingHit(
                    world.SpatialMap,
                    startPosition,
                    nextPosition,
                    projectile.Radius,
                    BattleSpatialQueryCategories.WorldProjectile,
                    out wallHit);
                if (hitsWall)
                {
                    nextPosition = wallHit.Position;
                    wallBlockedProjectiles.Add(new WallBlockedProjectile(
                        projectile.ProjectileId,
                        entity));
                }

                ProjectileComponent updated = projectile.WithPositionAndLifetime(nextPosition, nextLifetime > 1 ? nextLifetime : 1);
                world.ProjectileComponents.Set(entity, updated);
                events.Write(BattleEvent.ProjectileMoved(eventSequence.Next(), tick, projectile.ProjectileId, nextPosition));

                if (!hitsWall && cullingBounds.ShouldCull(nextPosition))
                {
                    ProjectileLifecycle.QueueDestroy(
                        world,
                        events,
                        eventSequence,
                        tick,
                        projectile.ProjectileId,
                        entity,
                        destroyedProjectiles);
                    continue;
                }

                projectileSnapshots.Add(new ProjectileCollisionSnapshot(
                    projectile.ProjectileId,
                    entity,
                    projectile.Source,
                    projectile.TeamId,
                    startPosition,
                    nextPosition,
                    projectile.Radius));

                if (!hitsWall && nextLifetime <= 0)
                {
                    expiredProjectiles.Add(new ExpiredProjectile(projectile.ProjectileId, entity));
                }
            }

            if (projectileSnapshots.Count > 0)
            {
                List<ProjectileTargetSnapshot> targetSnapshots = scratch.TargetSnapshots;
                BuildTargetSnapshots(world, targetSnapshots, scratch.UnitSnapshots);
                if (targetSnapshots.Count > 0)
                {
                    collisionDetector.CollectHits(new ProjectileCollisionFrame(projectileSnapshots, targetSnapshots), hits);
                }
            }

            RemoveWallTiedOrLaterUnitHits(hits, wallBlockedProjectiles);

            List<ProjectileHitContext> resolvedHits = scratch.ResolvedHits;
            ProjectileHitResolution.SelectValidHits(
                world,
                hits,
                scratch.ExhaustedProjectiles,
                resolvedHits);
            ProjectileHitResolution.Apply(
                world,
                resolvedHits,
                events,
                eventSequence,
                tick,
                destroyedProjectiles);

            for (var i = 0; i < wallBlockedProjectiles.Count; i++)
            {
                WallBlockedProjectile blocked = wallBlockedProjectiles[i];
                if (!destroyedProjectiles.Contains(blocked.Entity)
                    && !ProjectileLifecycle.HasPendingDestroy(
                        world,
                        blocked.Entity))
                {
                    ProjectileLifecycle.QueueDestroy(
                        world,
                        events,
                        eventSequence,
                        tick,
                        blocked.ProjectileId,
                        blocked.Entity,
                        destroyedProjectiles);
                }
            }

            if (expiredProjectiles.Count > 1)
            {
                expiredProjectiles.Sort(CompareExpiredProjectiles);
            }
            for (var i = 0; i < expiredProjectiles.Count; i++)
            {
                ExpiredProjectile expired = expiredProjectiles[i];
                ProjectileLifecycle.QueueDestroy(
                    world,
                    events,
                    eventSequence,
                    tick,
                    expired.ProjectileId,
                    expired.Entity,
                    destroyedProjectiles);
            }
        }

        private static bool TryResolveLockedTargetPosition(
            BattleWorld world,
            ProjectileComponent projectile,
            out BattleVector2 targetPosition)
        {
            targetPosition = default;
            if (projectile.LockedTarget.IsValid
                && world.TryGetUnitId(
                    projectile.LockedTarget,
                    out UnitId targetUnitId)
                && targetUnitId.Equals(projectile.LockedTargetUnitId)
                && world.TryGetTeamId(
                    projectile.LockedTarget,
                    out TeamId targetTeam)
                && !targetTeam.Equals(projectile.TeamId)
                && world.PositionComponents.TryGet(
                    projectile.LockedTarget,
                    out PositionComponent position))
            {
                targetPosition = position.Position;
                return true;
            }

            return false;
        }

        private static BattleVector2 AdvanceLockedTarget(
            BattleVector2 position,
            BattleVector2 targetPosition,
            BattleScalar speed,
            bool forceArrival,
            out bool reachedTargetPosition)
        {
            BattleVector2 offset = targetPosition - position;
            BattleScalar distance = offset.MagnitudeScalar;
            reachedTargetPosition = forceArrival || distance <= speed;
            return reachedTargetPosition
                ? targetPosition
                : position + (offset / distance) * speed;
        }

        private static int CompareExpiredProjectiles(
            ExpiredProjectile left,
            ExpiredProjectile right)
        {
            return left.ProjectileId.Value.CompareTo(right.ProjectileId.Value);
        }

        private static void RemoveWallTiedOrLaterUnitHits(
            List<ProjectileHit> hits,
            List<WallBlockedProjectile> wallBlockedProjectiles)
        {
            for (var hitIndex = hits.Count - 1; hitIndex >= 0; hitIndex--)
            {
                ProjectileHit hit = hits[hitIndex];
                if (hit.Fraction < BattleScalar.One)
                {
                    continue;
                }

                for (var wallIndex = 0;
                    wallIndex < wallBlockedProjectiles.Count;
                    wallIndex++)
                {
                    if (wallBlockedProjectiles[wallIndex].Entity
                        .Equals(hit.ProjectileEntity))
                    {
                        hits.RemoveAt(hitIndex);
                        break;
                    }
                }
            }
        }

        private static void BuildTargetSnapshots(BattleWorld world, List<ProjectileTargetSnapshot> targets, List<BattleUnitQueryResult> units)
        {
            BattleUnitQuery.CollectAliveUnits(world, units);
            for (var i = 0; i < units.Count; i++)
            {
                BattleUnitQueryResult unit = units[i];
                targets.Add(new ProjectileTargetSnapshot(unit.UnitId, unit.Entity, unit.TeamId, unit.Position, unit.Radius));
            }
        }


        internal readonly struct ExpiredProjectile
        {
            public ExpiredProjectile(ProjectileId projectileId, EntityId entity)
            {
                ProjectileId = projectileId;
                Entity = entity;
            }

            public ProjectileId ProjectileId { get; }
            public EntityId Entity { get; }
        }

        internal readonly struct WallBlockedProjectile
        {
            public WallBlockedProjectile(
                ProjectileId projectileId,
                EntityId entity)
            {
                ProjectileId = projectileId;
                Entity = entity;
            }

            public ProjectileId ProjectileId { get; }
            public EntityId Entity { get; }
        }
    }
}
