using Combat.Core.Battle;
using Combat.Foundation.Events;
using NUnit.Framework;

namespace Combat.Tests.Core
{
    public sealed class UnitOrderContractTests
    {
        [Test]
        public void UseAbilityRequest_DoesNotReplacePersistentOrder()
        {
            var world = new BattleWorld();
            var sourceUnitId = new UnitId(1);
            var targetUnitId = new UnitId(2);
            SpawnCombatant(
                world,
                sourceUnitId,
                new TeamId(1),
                BattleVector2.Zero);
            SpawnCombatant(
                world,
                targetUnitId,
                new TeamId(2),
                BattleVector2.Right);
            world.TryFindEntity(sourceUnitId, out EntityId source);
            var sequence = new EventSequence();
            BattleUnitOrder order = BattleUnitOrder.Hold(
                BattleUnitEngagementMode.Automatic);

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        sourceUnitId,
                        order,
                        BattleActionInterruptionMode.Preserve)
                }),
                new EventBuffer<BattleEvent>(),
                sequence,
                new BattleTick(1));
            UnitOrderComponent beforeRequest =
                world.UnitOrderComponents.Get(source);
            var requestEvents = new EventBuffer<BattleEvent>();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.UseAbilityRequest(
                        sourceUnitId,
                        abilityIndex: 0,
                        targetUnitId: targetUnitId)
                }),
                requestEvents,
                sequence,
                new BattleTick(2));

            UnitOrderComponent afterRequest =
                world.UnitOrderComponents.Get(source);
            Assert.That(afterRequest.Order, Is.EqualTo(order));
            Assert.That(
                afterRequest.Revision,
                Is.EqualTo(beforeRequest.Revision));
            Assert.That(
                world.UnitActionRequestComponents.Has(source),
                Is.True);
            Assert.That(
                CountEvents(
                    requestEvents,
                    BattleEventType.UnitOrderAccepted),
                Is.Zero);
        }

        [Test]
        public void EquivalentOrder_DoesNotIncreaseRevisionOrRepeatAcceptedEvent()
        {
            var world = new BattleWorld();
            var unitId = new UnitId(1);
            SpawnCombatant(
                world,
                unitId,
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(unitId, out EntityId entity);
            var sequence = new EventSequence();
            BattleUnitOrder order = BattleUnitOrder.Hold(
                BattleUnitEngagementMode.Automatic);
            var acceptedEvents = new EventBuffer<BattleEvent>();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        unitId,
                        order,
                        BattleActionInterruptionMode.Preserve)
                }),
                acceptedEvents,
                sequence,
                new BattleTick(1));

            UnitOrderComponent acceptedOrder =
                world.UnitOrderComponents.Get(entity);
            BattleEvent acceptedEvent = FindSingleEvent(
                acceptedEvents,
                BattleEventType.UnitOrderAccepted);
            Assert.That(
                acceptedEvent.OrderRevision,
                Is.EqualTo(acceptedOrder.Revision));
            var equivalentEvents = new EventBuffer<BattleEvent>();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        unitId,
                        order,
                        BattleActionInterruptionMode.Preserve)
                }),
                equivalentEvents,
                sequence,
                new BattleTick(2));

            UnitOrderComponent equivalentOrder =
                world.UnitOrderComponents.Get(entity);
            Assert.That(
                equivalentOrder.Revision,
                Is.EqualTo(acceptedOrder.Revision));
            Assert.That(equivalentOrder.Order, Is.EqualTo(order));
            Assert.That(
                CountEvents(
                    equivalentEvents,
                    BattleEventType.UnitOrderAccepted),
                Is.Zero);
        }

        [Test]
        public void EquivalentHoldOrder_DeploysGarrisonedUnitWithoutRevisionChurn()
        {
            var world = new BattleWorld();
            var unitId = new UnitId(1);
            SpawnCombatant(
                world,
                unitId,
                new TeamId(1),
                BattleVector2.Zero);
            world.TryFindEntity(unitId, out EntityId entity);
            var sequence = new EventSequence();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.Garrison(unitId)
                }),
                new EventBuffer<BattleEvent>(),
                sequence,
                new BattleTick(1));

            UnitOrderComponent garrisonedOrder =
                world.UnitOrderComponents.Get(entity);
            Assert.That(world.GarrisonedComponents.Has(entity), Is.True);
            Assert.That(
                garrisonedOrder.Order,
                Is.EqualTo(BattleUnitOrder.Hold()));
            var deploymentEvents = new EventBuffer<BattleEvent>();

            InputIntentSystem.Run(
                world,
                new BattleInputFrame(new[]
                {
                    BattleInputCommand.SetUnitOrder(
                        unitId,
                        BattleUnitOrder.Hold(),
                        BattleActionInterruptionMode.Preserve)
                }),
                deploymentEvents,
                sequence,
                new BattleTick(2));

            UnitOrderComponent deployedOrder =
                world.UnitOrderComponents.Get(entity);
            Assert.That(world.GarrisonedComponents.Has(entity), Is.False);
            Assert.That(
                deployedOrder.Revision,
                Is.EqualTo(garrisonedOrder.Revision));
            Assert.That(
                CountEvents(
                    deploymentEvents,
                    BattleEventType.UnitDeployed),
                Is.EqualTo(1));
            Assert.That(
                CountEvents(
                    deploymentEvents,
                    BattleEventType.UnitOrderAccepted),
                Is.Zero);
        }

        private static int CountEvents(
            EventBuffer<BattleEvent> events,
            BattleEventType type)
        {
            var count = 0;
            for (var i = 0; i < events.Count; i++)
            {
                if (events.AsStream()[i].Type == type)
                {
                    count++;
                }
            }

            return count;
        }

        private static BattleEvent FindSingleEvent(
            EventBuffer<BattleEvent> events,
            BattleEventType type)
        {
            BattleEvent found = default;
            var count = 0;
            for (var i = 0; i < events.Count; i++)
            {
                BattleEvent item = events.AsStream()[i];
                if (item.Type != type)
                {
                    continue;
                }

                found = item;
                count++;
            }

            Assert.That(count, Is.EqualTo(1));
            return found;
        }

        private static void SpawnCombatant(
            BattleWorld world,
            UnitId unitId,
            TeamId teamId,
            BattleVector2 position)
        {
            world.CommandBuffer.SpawnCombatant(new SpawnCombatantCommand(
                unitId,
                new CombatantSpawnData(
                    teamId,
                    "unit",
                    position,
                    maxHealth: 20,
                    radius: BattleScalar.FromFloat(0.25f),
                    moveSpeed: BattleScalar.One,
                    basicAbility: TestCombatants.AbilitySpawn(
                        "basic-attack",
                        1f,
                        1,
                        1),
                    abilities: new AbilitySpawnData[0])));
            world.FlushSpawnCombatantCommands(
                new EventBuffer<BattleEvent>(),
                new EventSequence(),
                new BattleTick(0));
        }
    }
}
