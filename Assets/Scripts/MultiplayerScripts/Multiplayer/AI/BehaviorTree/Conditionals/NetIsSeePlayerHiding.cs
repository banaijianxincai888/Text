using BehaviorDesigner.Runtime.Tasks;
using ns;
using ns.Net;
using System.Collections;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace ns.Net
{
    /// <summary>4. 追击过程中是否目击目标躲进柜子/桌下</summary>
    [TaskCategory("NetEnemy/Conditionals")]
    public class NetIsSeePlayerHiding : NetEnemyConditionalBase
    {
        public override TaskStatus OnUpdate()
        {
            if (Blackboard == null || !Blackboard.TryGet(out EnemyTargetFact fact) || !fact.IsChasing)
                return TaskStatus.Failure;

            bool isTargetHiding = fact.Target.IsOccupiedBy(PlayerStateType.Hide)
                && fact.Target.CurrentOccupiable is NetHideout;

            return isTargetHiding ? TaskStatus.Success : TaskStatus.Failure;
        }
    }
}