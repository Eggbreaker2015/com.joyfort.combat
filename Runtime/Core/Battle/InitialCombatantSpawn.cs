using System;

namespace Combat.Core.Battle
{
    public readonly struct InitialCombatantSpawn
    {
        private InitialCombatantSpawn(
            TeamId teamId,
            CombatantDefinition definition,
            BattleVector2 position,
            int currentHealth,
            int initialSkillCooldownTicks)
        {
            TeamId = teamId;
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Position = position;
            int maxHealth = definition.Stats.RequireInt(
                BattleStatId.MaxHealth,
                $"Combatant '{definition.Id}' initial spawn");
            if (currentHealth <= 0 || currentHealth > maxHealth)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentHealth),
                    currentHealth,
                    $"Initial current health must be between 1 and {maxHealth}.");
            }

            CurrentHealth = currentHealth;
            InitialSkillCooldownTicks = initialSkillCooldownTicks >= 0
                ? initialSkillCooldownTicks
                : throw new ArgumentOutOfRangeException(
                    nameof(initialSkillCooldownTicks));
        }

        public TeamId TeamId { get; }
        public CombatantDefinition Definition { get; }
        public BattleVector2 Position { get; }
        public int CurrentHealth { get; }
        public int InitialSkillCooldownTicks { get; }

        public static InitialCombatantSpawn AtFullHealth(
            TeamId teamId,
            CombatantDefinition definition,
            BattleVector2 position,
            int initialSkillCooldownTicks = 0)
        {
            if (definition == null)
            {
                throw new ArgumentNullException(nameof(definition));
            }

            int maxHealth = definition.Stats.RequireInt(
                BattleStatId.MaxHealth,
                $"Combatant '{definition.Id}' initial spawn");
            return new InitialCombatantSpawn(
                teamId,
                definition,
                position,
                maxHealth,
                initialSkillCooldownTicks);
        }

        public static InitialCombatantSpawn WithCurrentHealth(
            TeamId teamId,
            CombatantDefinition definition,
            BattleVector2 position,
            int currentHealth,
            int initialSkillCooldownTicks = 0)
        {
            return new InitialCombatantSpawn(
                teamId,
                definition,
                position,
                currentHealth,
                initialSkillCooldownTicks);
        }
    }
}
