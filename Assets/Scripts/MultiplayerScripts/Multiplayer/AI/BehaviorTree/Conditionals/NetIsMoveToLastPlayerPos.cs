using BehaviorDesigner.Runtime.Tasks;
using ns.Net;
using System.Collections;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace ns.Net
{
    /// <summary>6. 是否尚未到达玩家最后消失的位置（对齐单机分支逻辑）</summary>
    [TaskCategory("NetEnemy/Conditionals")]
    public class NetIsMoveToLastPlayerPos : NetEnemyConditionalBase
    {
        public override TaskStatus OnUpdate()
        {
            return Blackboard != null
                && Blackboard.TryGet(out EnemyTargetFact fact)
                && !fact.HasReachedLastPos
                ? TaskStatus.Success
                : TaskStatus.Failure;
        }
    }
}