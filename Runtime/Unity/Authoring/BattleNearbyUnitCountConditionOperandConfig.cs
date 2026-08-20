using System;
using System.Collections.Generic;
using Combat.Core.Battle;
using UnityEngine;

namespace Combat.Unity.Authoring
{
    [Serializable]
    public sealed class BattleNearbyUnitCountConditionOperandConfig : BattleConditionOperandConfig
    {
        [SerializeField] private BattleConditionSubject _subject;
        [SerializeField] private BattleNearbyUnitTeamFilter _teamFilter = BattleNearbyUnitTeamFilter.Enemies;
        [SerializeField] private float _radius = 1f;

        public BattleNearbyUnitCountConditionOperandConfig()
        {
        }

        public BattleNearbyUnitCountConditionOperandConfig(
            BattleConditionSubject subject,
            BattleNearbyUnitTeamFilter teamFilter,
            float radius)
        {
            _subject = subject;
            _teamFilter = teamFilter;
            _radius = radius;
        }

        public BattleConditionSubject Subject => _subject;
        public BattleNearbyUnitTeamFilter TeamFilter => _teamFilter;
        public float Radius => _radius;
        public override BattleConditionOperandValueKind ValueKind => BattleConditionOperandValueKind.Int;

        public override BattleConditionOperandDefinition BuildDefinition()
        {
            return BattleConditionOperandDefinition.NearbyUnitCount(
                _subject,
                _teamFilter,
                BattleScalar.FromFloat(_radius));
        }

        public override void Validate(
            List<BattleConditionAuthoringValidationIssue> issues,
            string path)
        {
            base.Validate(issues, path);
            if (float.IsNaN(_radius) || float.IsInfinity(_radius) || _radius < 0f)
            {
                issues.Add(new BattleConditionAuthoringValidationIssue(
                    path + ".radius",
                    "Nearby-unit radius must be finite and non-negative."));
            }
        }
    }
}
