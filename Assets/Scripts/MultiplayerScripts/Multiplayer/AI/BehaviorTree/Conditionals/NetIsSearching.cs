using BehaviorDesigner.Runtime.Tasks;
using ns.Net;
using System.Collections;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace ns.Net
{
    /// <summary>5. 丢失视线后是否需要前往最后位置搜寻</summary>
    [TaskCategory("NetEnemy/Conditionals")]
    public class NetIsSearching : NetEnemyConditionalBase
    {
        public override TaskStatus OnUpdate()
        {
            return Blackboard != null
                && Blackboard.TryGet(out EnemyTargetFact fact)
                && !fact.IsChasing
                && fact.NeedsSearch
                ? TaskStatus.Success
                : TaskStatus.Failure;
        }
    }
}