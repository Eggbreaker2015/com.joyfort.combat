namespace Combat.Core.Battle
{
    internal readonly struct UnitOrderComponent
    {
        public UnitOrderComponent(
            BattleUnitOrder order,
            int revision,
            UnitOrderLifecycleState lifecycleState)
        {
            Order = order;
            Revision = revision;
            LifecycleState = lifecycleState;
        }

        public BattleUnitOrder Order { get; }
        public int Revision { get; }
        public UnitOrderLifecycleState LifecycleState { get; }

        public UnitOrderComponent Complete()
        {
            return new UnitOrderComponent(
                Order,
                Revision,
                UnitOrderLifecycleState.Completed);
        }
    }

    internal readonly struct UnitActionRequestComponent
    {
        public UnitActionRequestComponent(
            int abilityIndex,
            EntityId target)
        {
            AbilityIndex = abilityIndex;
            Target = target;
        }

        public int AbilityIndex { get; }
        public EntityId Target { get; }
    }

    internal readonly struct GarrisonedComponent
    {
    }
}
