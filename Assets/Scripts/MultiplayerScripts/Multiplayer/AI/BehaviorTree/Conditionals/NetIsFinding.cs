using BehaviorDesigner.Runtime.Tasks;
using ns.Net;
using System.Collections;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace ns.Net
{
    /// <summary>2. 是否正处于发现/追击玩家状态</summary>
    [TaskCategory("NetEnemy/Conditionals")]
    public class NetIsFinding : NetEnemyConditionalBase
    {
        public override TaskStatus OnUpdate()
        {
            return Blackboard != null && Blackboard.TryGet(out EnemyTargetFact fact) && fact.IsChasing
                ? TaskStatus.Success
                : TaskStatus.Failure;
        }
    }
}