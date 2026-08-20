using System;
using System.Collections.Generic;
using Combat.Core.Battle;
using NUnit.Framework;

namespace Combat.Tests.Core
{
    public sealed class BattleInputFrameTests
    {
        [Test]
        public void Empty_HasNoCommands()
        {
            BattleInputFrame frame = BattleInputFrame.Empty;

            Assert.AreEqual(0, frame.Commands.Count);
        }

        [Test]
        public void Constructor_CopiesCommands()
        {
            var commands = new List<BattleInputCommand>
            {
                TestOrders.Automatic(new UnitId(1))
            };

            var frame = new BattleInputFrame(commands);
            commands.Add(TestOrders.Automatic(new UnitId(2)));

            Assert.AreEqual(1, frame.Commands.Count);
            Assert.AreEqual(
                BattleInputCommandType.SetUnitOrder,
                frame.Commands[0].Type);
            Assert.AreEqual(new UnitId(1), frame.Commands[0].UnitId);
        }

        [Test]
        public void AutomaticOrderCommand_StoresUnitIdAndOrder()
        {
            BattleInputCommand command = TestOrders.Automatic(new UnitId(7));

            Assert.AreEqual(
                BattleInputCommandType.SetUnitOrder,
                command.Type);
            Assert.AreEqual(new UnitId(7), command.UnitId);
            Assert.AreEqual(
                BattleUnitOrder.Automatic(),
                command.Order);
        }

        [Test]
        public void HoldOrderCommand_StoresInterruptionPolicy()
        {
            BattleInputCommand command = TestOrders.Hold(new UnitId(7));

            Assert.AreEqual(
                BattleInputCommandType.SetUnitOrder,
                command.Type);
            Assert.AreEqual(new UnitId(7), command.UnitId);
            Assert.AreEqual(
                BattleActionInterruptionMode.Interrupt,
                command.InterruptionMode);
        }

        [Test]
        public void FocusTargetOrderCommand_StoresTargetInOrder()
        {
            BattleInputCommand command = TestOrders.FocusTarget(new UnitId(7), new UnitId(9));

            Assert.AreEqual(
                BattleInputCommandType.SetUnitOrder,
                command.Type);
            Assert.AreEqual(new UnitId(7), command.UnitId);
            Assert.AreEqual(
                new UnitId(9),
                command.Order.FocusTargetUnitId);
        }

        [Test]
        public void UseAbilityRequest_StoresAbilityIndexAndTargetUnitId()
        {
            BattleInputCommand command = TestOrders.UseAbilityRequest(new UnitId(7), abilityIndex: 2, targetUnitId: new UnitId(9));

            Assert.AreEqual(
                BattleInputCommandType.UseAbilityRequest,
                command.Type);
            Assert.AreEqual(new UnitId(7), command.UnitId);
            Assert.AreEqual(2, command.AbilityIndex);
            Assert.AreEqual(new UnitId(9), command.TargetUnitId);
        }

        [Test]
        public void Constructor_RejectsDuplicateOrdersForSameUnit()
        {
            var unitId = new UnitId(7);

            Assert.Throws<ArgumentException>(
                () => new BattleInputFrame(
                    new[]
                    {
                        TestOrders.Automatic(unitId),
                        TestOrders.Hold(unitId)
                    }));
        }

        [Test]
        public void Constructor_RejectsDuplicateAbilityRequestsForSameUnit()
        {
            var unitId = new UnitId(7);

            Assert.Throws<ArgumentException>(
                () => new BattleInputFrame(
                    new[]
                    {
                        TestOrders.UseAbilityRequest(unitId, 0, new UnitId(8)),
                        TestOrders.UseAbilityRequest(unitId, 1, new UnitId(9))
                    }));
        }

        [Test]
        public void Constructor_AllowsOneOrderAndOneAbilityRequestForSameUnit()
        {
            var unitId = new UnitId(7);

            var frame = new BattleInputFrame(
                new[]
                {
                    TestOrders.Hold(unitId),
                    TestOrders.UseAbilityRequest(unitId, 0, new UnitId(8))
                });

            Assert.AreEqual(2, frame.Commands.Count);
        }

        [Test]
        public void Constructor_RejectsTwoPersistentControlCommandsForSameUnit()
        {
            var unitId = new UnitId(7);

            Assert.Throws<ArgumentException>(
                () => new BattleInputFrame(
                    new[]
                    {
                        BattleInputCommand.Garrison(unitId),
                        TestOrders.Automatic(unitId)
                    }));
        }
    }
}
