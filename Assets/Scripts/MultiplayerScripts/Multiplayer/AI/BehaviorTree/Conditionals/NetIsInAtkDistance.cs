using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using ns;
using ns.Net;
using System.Collections;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace ns.Net
{
    /// <summary>3. 目标玩家是否处于攻击距离内且未躲藏</summary>
    [TaskCategory("NetEnemy/Conditionals")]
    public class NetIsInAtkDistance : NetEnemyConditionalBase
    {
        public SharedFloat attackDistance = 2f;

        public override TaskStatus OnUpdate()
        {
            if (Blackboard == null || !Blackboard.TryGet(out EnemyTargetFact fact) || !fact.IsChasing)
                return TaskStatus.Failure;

            if (fact.Target.IsOccupiedBy(PlayerStateType.Hide))
                return TaskStatus.Failure;

            float dist = Vector3.Distance(fact.Target.transform.position, transform.position);
            return dist <= attackDistance.Value ? TaskStatus.Success : TaskStatus.Failure;
        }
    }
}