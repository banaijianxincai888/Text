using BehaviorDesigner.Runtime.Tasks;
using ns.Net;
using System.Collections;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace ns.Net
{
    /// <summary>1. 是否存在需要踢开的阻挡门（直接看见玩家时优先追人，不踢门）</summary>
    [TaskCategory("NetEnemy/Conditionals")]
    public class NetIsDoorBreaking : NetEnemyConditionalBase
    {
        public override TaskStatus OnUpdate()
        {
            if (Blackboard == null) return TaskStatus.Failure;

            // 铁律 1：视线内直接看见玩家，说明中间没门阻挡，忽略踢门分支
            if (Blackboard.TryGet(out EnemyTargetFact target) && target.IsInSight)
                return TaskStatus.Failure;

            if (Blackboard.TryGet(out NetDoor door) && door != null && door.IsSpawned && !door.IsOpen && !door.isLock.Value)
                return TaskStatus.Success;

            return TaskStatus.Failure;
        }
    }
}