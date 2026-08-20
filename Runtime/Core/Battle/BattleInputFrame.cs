using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Combat.Core.Battle
{
    public enum BattleInputCommandType
    {
        SetUnitOrder,
        Garrison,
        UseAbilityRequest
    }

    public readonly struct BattleInputCommand
    {
        private BattleInputCommand(
            BattleInputCommandType type,
            UnitId unitId,
            UnitId targetUnitId,
            int abilityIndex,
            BattleUnitOrder order,
            BattleActionInterruptionMode interruptionMode)
        {
            Type = ValidateType(type);
            UnitId = unitId;
            TargetUnitId = targetUnitId;
            AbilityIndex = abilityIndex;
            Order = order;
            InterruptionMode = interruptionMode;
        }

        public BattleInputCommandType Type { get; }
        public UnitId UnitId { get; }
        public UnitId TargetUnitId { get; }
        public int AbilityIndex { get; }
        public BattleUnitOrder Order { get; }
        public BattleActionInterruptionMode InterruptionMode { get; }

        public static BattleInputCommand SetUnitOrder(
            UnitId unitId,
            BattleUnitOrder order,
            BattleActionInterruptionMode interruptionMode)
        {
            if (!order.IsValid)
            {
                throw new ArgumentException(
                    "A valid unit order is required.",
                    nameof(order));
            }

            switch (interruptionMode)
            {
                case BattleActionInterruptionMode.Preserve:
                case BattleActionInterruptionMode.Interrupt:
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(interruptionMode),
                        interruptionMode,
                        "Unsupported action interruption mode.");
            }

            return new BattleInputCommand(
                BattleInputCommandType.SetUnitOrder,
                unitId,
                default,
                -1,
                order,
                interruptionMode);
        }

        public static BattleInputCommand Garrison(UnitId unitId)
        {
            return new BattleInputCommand(
                BattleInputCommandType.Garrison,
                unitId,
                default,
                -1,
                default,
                BattleActionInterruptionMode.Interrupt);
        }

        public static BattleInputCommand UseAbilityRequest(
            UnitId unitId,
            int abilityIndex,
            UnitId targetUnitId)
        {
            if (abilityIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(abilityIndex));
            }

            return new BattleInputCommand(
                BattleInputCommandType.UseAbilityRequest,
                unitId,
                targetUnitId,
                abilityIndex,
                default,
                BattleActionInterruptionMode.Preserve);
        }

        private static BattleInputCommandType ValidateType(BattleInputCommandType type)
        {
            switch (type)
            {
                case BattleInputCommandType.SetUnitOrder:
                case BattleInputCommandType.Garrison:
                case BattleInputCommandType.UseAbilityRequest:
                    return type;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported battle input command type.");
            }
        }
    }

    public readonly struct BattleInputFrame
    {
        private static readonly ReadOnlyCollection<BattleInputCommand> EmptyCommands =
            new ReadOnlyCollection<BattleInputCommand>(Array.Empty<BattleInputCommand>());

        private readonly BattleInputCommand[] _commands;
        private readonly ReadOnlyCollection<BattleInputCommand> _readOnlyCommands;

        public BattleInputFrame(IReadOnlyList<BattleInputCommand> commands)
        {
            if (commands == null)
            {
                throw new ArgumentNullException(nameof(commands));
            }

            _commands = new BattleInputCommand[commands.Count];
            for (var i = 0; i < commands.Count; i++)
            {
                _commands[i] = commands[i];
                ValidateNoDuplicateCommand(_commands, i);
            }

            _readOnlyCommands = new ReadOnlyCollection<BattleInputCommand>(_commands);
        }

        public static BattleInputFrame Empty => default;
        public IReadOnlyList<BattleInputCommand> Commands => _readOnlyCommands ?? EmptyCommands;

        private static void ValidateNoDuplicateCommand(
            IReadOnlyList<BattleInputCommand> commands,
            int commandIndex)
        {
            BattleInputCommand command = commands[commandIndex];
            for (var i = 0; i < commandIndex; i++)
            {
                BattleInputCommand previous = commands[i];
                bool duplicateControlCommand =
                    IsPersistentControlCommand(previous.Type)
                    && IsPersistentControlCommand(command.Type);
                if ((duplicateControlCommand
                        || previous.Type == command.Type)
                    && previous.UnitId.Equals(command.UnitId))
                {
                    throw new ArgumentException(
                        $"Only one persistent control command and one ability request per unit are allowed in a battle input frame.",
                        nameof(commands));
                }
            }
        }

        private static bool IsPersistentControlCommand(
            BattleInputCommandType type)
        {
            return type == BattleInputCommandType.SetUnitOrder
                || type == BattleInputCommandType.Garrison;
        }
    }
}
