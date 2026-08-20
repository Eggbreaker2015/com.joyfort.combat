using Combat.Core.Battle;

namespace Combat.Runtime.Display
{
    public readonly struct ProjectileViewSnapshot
    {
        public ProjectileViewSnapshot(
            ProjectileId projectileId,
            TeamId teamId,
            UnitId sourceUnitId,
            BattleVector2 position,
            ProjectileCategory category = ProjectileCategory.WorldTrajectory)
        {
            ProjectileId = projectileId;
            TeamId = teamId;
            SourceUnitId = sourceUnitId;
            Position = position;
            Category = category;
        }

        public ProjectileId ProjectileId { get; }
        public TeamId TeamId { get; }
        public UnitId SourceUnitId { get; }
        public BattleVector2 Position { get; }
        public ProjectileCategory Category { get; }
    }
}
