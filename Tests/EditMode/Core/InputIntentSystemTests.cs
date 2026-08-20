using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Combat.Core.Battle;
using Combat.Foundation.Events;
using NUnit.Framework;

namespace Combat.Tests.Core
{
    public sealed class InputIntentSystemTests
    {
        [Test]
        public void BattleWorld_UnitOrderComponentsCleanUpWhenEntityIsDestroyed()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId entity);

            Assert.IsTrue(RawOrderStorageContains(world, entity));

            world.CommandBuffer.DestroyEntity(
                new DestroyEntityCommand(entity));
            world.ApplyStructuralCommands();

            Assert.IsFalse(RawOrderStorageContains(world, entity));
        }

        [Test]
        public void BattleWorld_DestroyEntityIgnoresLaterStructuralOrderAdd()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId entity);

            world.CommandBuffer.DestroyEntity(
                new DestroyEntityCommand(entity));
            world.CommandBuffer.AddComponent(
                entity,
                TestOrders.Active(BattleUnitOrder.Automatic()));

            Assert.DoesNotThrow(world.ApplyStructuralCommands);
            Assert.IsFalse(world.IsEntityAlive(entity));
            Assert.IsFalse(RawOrderStorageContains(world, entity));
        }

        [Test]
        public void DeadUnit_RetainsOrderForTerminalRuntimeSnapshot()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId entity);
            world.HealthComponents.Set(entity, new HealthComponent(0));
            world.LifeStateComponents.Set(
                entity,
                new LifeStateComponent(LifeState.Dead));

            InputIntentSystem.Run(
                world,
                BattleInputFrame.Empty,
                new EventBuffer<BattleEvent>(),
                new EventSequence(),
                new BattleTick(1));

            Assert.IsTrue(
                world.TryGetUnitRuntimeSnapshot(
                    new UnitId(1),
                    new BattleTick(1),
                    out UnitRuntimeSnapshot snapshot));
            Assert.AreEqual("Dead", snapshot.LifeState);
            Assert.AreEqual(
                BattleUnitOrder.Automatic(),
                snapshot.UnitOrder.Order);
        }

        [Test]
        public void SpawnedUnit_HasObservableDefaultAutomaticOrder()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId entity);

            UnitOrderComponent component =
                world.UnitOrderComponents.Get(entity);

            Assert.That(component.Revision, Is.EqualTo(1));
            Assert.That(
                component.LifecycleState,
                Is.EqualTo(UnitOrderLifecycleState.Active));
            Assert.That(
                component.Order,
                Is.EqualTo(BattleUnitOrder.Automatic()));
        }

        [Test]
        public void Run_InvalidSourceOrderIsIgnored()
        {
            var world = new BattleWorld();
            var frame = new BattleInputFrame(new[]
            {
                TestOrders.Automatic(new UnitId(404))
            });

            InputIntentSystem.Run(
                world,
                frame,
                null,
                null,
                new BattleTick(1));

            Assert.That(world.UnitOrderComponents.Entities, Is.Empty);
            Assert.That(world.CommandBuffer.ActionCommands, Is.Empty);
            Assert.That(world.CommandBuffer.EffectCommands, Is.Empty);
        }

        [Test]
        public void Run_HoldOrderSeparatesLocomotionAndEngagement()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId entity);
            BattleUnitOrder order = BattleUnitOrder.Hold(
                BattleUnitEngagementMode.Automatic);

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        new UnitId(1),
                        order,
                        BattleActionInterruptionMode.Preserve)
                }),
                null,
                null,
                new BattleTick(1));

            Assert.That(
                world.UnitOrderComponents.Get(entity).Order,
                Is.EqualTo(order));
            Assert.IsFalse(
                UnitOrderFilters.AllowsAutomaticApproach(
                    world,
                    entity));
            Assert.IsTrue(
                UnitOrderFilters.AllowsAutomaticEngagement(
                    world,
                    entity));
        }

        [Test]
        public void Run_MoveToPositionClearsAutomaticTargetAndMemory()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            SpawnCombatant(
                world,
                new UnitId(2),
                new TeamId(2),
                BattleVector2.Right);
            world.TryFindEntity(new UnitId(1), out EntityId source);
            world.TryFindEntity(new UnitId(2), out EntityId target);
            world.TargetComponents.Set(
                source,
                new TargetComponent(target));
            world.TargetingStateComponents.Set(
                source,
                new TargetingStateComponent(
                    target,
                    BattleScalar.One,
                    noProgressTicks: 2,
                    rejectedTarget: target,
                    rejectedUntilTick: 10,
                    pendingAttacker: target));

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    TestOrders.MoveToPosition(
                        new UnitId(1),
                        new BattleVector2(3f, 0f))
                }),
                null,
                null,
                new BattleTick(3));

            Assert.IsFalse(
                world.TargetComponents.Get(source).Target.IsValid);
            TargetingStateComponent state =
                world.TargetingStateComponents.Get(source);
            Assert.IsFalse(state.TrackedTarget.IsValid);
            Assert.AreEqual(
                BattleScalar.Zero,
                state.ProgressBaseline);
            Assert.AreEqual(0, state.NoProgressTicks);
            Assert.IsFalse(state.RejectedTarget.IsValid);
            Assert.IsFalse(state.PendingAttacker.IsValid);
        }

        [Test]
        public void Run_InvalidFocusRejectsAndPreservesCurrentOrder()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId source);
            UnitOrderComponent before =
                world.UnitOrderComponents.Get(source);
            var events = new EventBuffer<BattleEvent>();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        new UnitId(1),
                        BattleUnitOrder.FocusTarget(
                            new UnitId(404)),
                        BattleActionInterruptionMode.Interrupt)
                }),
                events,
                new EventSequence(),
                new BattleTick(1));

            UnitOrderComponent after =
                world.UnitOrderComponents.Get(source);
            Assert.That(after.Order, Is.EqualTo(before.Order));
            Assert.That(after.Revision, Is.EqualTo(before.Revision));
            BattleEvent rejected = events.AsStream().Single(
                item => item.Type
                    == BattleEventType.UnitOrderRejected);
            Assert.That(
                rejected.OrderRejectionReason,
                Is.EqualTo(
                    UnitOrderRejectionReason.InvalidFocusTarget));
        }

        [Test]
        public void Run_ActionRequestIsTransientAndDoesNotReplaceOrder()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(new UnitId(1), out EntityId source);
            UnitOrderComponent order =
                world.UnitOrderComponents.Get(source);

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    TestOrders.UseAbilityRequest(
                        new UnitId(1),
                        abilityIndex: 0,
                        targetUnitId: new UnitId(404))
                }),
                null,
                null,
                new BattleTick(1));

            UnitActionRequestComponent request =
                world.UnitActionRequestComponents.Get(source);
            Assert.That(request.AbilityIndex, Is.EqualTo(0));
            Assert.IsFalse(request.Target.IsValid);
            Assert.That(
                world.UnitOrderComponents.Get(source).Revision,
                Is.EqualTo(order.Revision));

            InputIntentSystem.Run(
                world,
                BattleInputFrame.Empty,
                null,
                null,
                new BattleTick(2));

            Assert.IsFalse(
                world.UnitActionRequestComponents.Has(source));
            Assert.That(
                world.UnitOrderComponents.Get(source).Order,
                Is.EqualTo(order.Order));
        }

        [Test]
        public void SetOrder_InterruptionPolicyControlsActiveAction()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            SpawnCombatant(
                world,
                new UnitId(2),
                new TeamId(2),
                BattleVector2.Right);
            world.TryFindEntity(new UnitId(1), out EntityId source);
            world.TryFindEntity(new UnitId(2), out EntityId target);
            world.UnitActionComponents.Set(
                source,
                ActiveAction(target));

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        new UnitId(1),
                        BattleUnitOrder.Hold(),
                        BattleActionInterruptionMode.Preserve)
                }),
                new EventBuffer<BattleEvent>(),
                new EventSequence(),
                new BattleTick(1));

            Assert.IsTrue(
                world.UnitActionComponents.Get(source).IsActive);

            var events = new EventBuffer<BattleEvent>();
            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        new UnitId(1),
                        BattleUnitOrder.MoveToPosition(
                            BattleVector2.Right,
                            BattleScalar.FromFloat(0.01f)),
                        BattleActionInterruptionMode.Interrupt)
                }),
                events,
                new EventSequence(),
                new BattleTick(2));

            Assert.IsFalse(
                world.UnitActionComponents.Get(source).IsActive);
            Assert.That(
                events.AsStream(),
                Has.Some.Property(nameof(BattleEvent.Type))
                    .EqualTo(BattleEventType.AbilityEnded));
        }

        [Test]
        public void GarrisonAndDeploy_EmitTransitionEventsOnlyOnce()
        {
            var world = new BattleWorld();
            SpawnCombatant(
                world,
                new UnitId(1),
                new TeamId(1),
                BattleVector2.Zero);
            var events = new EventBuffer<BattleEvent>();
            var sequence = new EventSequence();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(
                    new[]
                    {
                        BattleInputCommand.Garrison(new UnitId(1))
                    }),
                events,
                sequence,
                new BattleTick(1));
            InputIntentSystem.Run(
                world,
                new BattleInputFrame(
                    new[]
                    {
                        BattleInputCommand.Garrison(new UnitId(1))
                    }),
                events,
                sequence,
                new BattleTick(2));
            InputIntentSystem.Run(
                world,
                new BattleInputFrame(
                    new[]
                    {
                        TestOrders.Automatic(new UnitId(1))
                    }),
                events,
                sequence,
                new BattleTick(3));
            InputIntentSystem.Run(
                world,
                new BattleInputFrame(
                    new[]
                    {
                        TestOrders.Automatic(new UnitId(1))
                    }),
                events,
                sequence,
                new BattleTick(4));

            Assert.That(
                events.AsStream().Count(item =>
                    item.Type
                        == BattleEventType.UnitGarrisoned),
                Is.EqualTo(1));
            Assert.That(
                events.AsStream().Count(item =>
                    item.Type
                        == BattleEventType.UnitDeployed),
                Is.EqualTo(1));
        }

        private static UnitActionComponent ActiveAction(
            EntityId target)
        {
            return UnitActionComponent.Ability(
                0,
                "basic-attack",
                target,
                new BattleTick(0),
                new BattleTick(1),
                new BattleTick(2),
                BattleActionLocks.Movement);
        }

        private static bool RawOrderStorageContains(
            BattleWorld world,
            EntityId entity)
        {
            FieldInfo field =
                typeof(ComponentStorage<UnitOrderComponent>).GetField(
                    "_components",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field);
            var components =
                (Dictionary<EntityId, UnitOrderComponent>)
                    field.GetValue(world.UnitOrderComponents);
            return components.ContainsKey(entity);
        }

        private static void SpawnCombatant(
            BattleWorld world,
            UnitId unitId,
            TeamId teamId,
            BattleVector2 position)
        {
            world.CommandBuffer.SpawnCombatant(
                new SpawnCombatantCommand(
                    unitId,
                    new CombatantSpawnData(
                        teamId,
                        "unit",
                        position,
                        maxHealth: 20,
                        radius: BattleScalar.FromFloat(0.25f),
                        moveSpeed: BattleScalar.One,
                        basicAbility:
                            TestCombatants.AbilitySpawn(
                                "basic-attack",
                                1f,
                                1,
                                1),
                        abilities:
                            new AbilitySpawnData[0])));
            world.FlushSpawnCombatantCommands(
                new EventBuffer<BattleEvent>(),
                new EventSequence(),
                new BattleTick(0));
        }
    }
}
