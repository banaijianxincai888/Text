using BehaviorDesigner.Runtime.Tasks;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetMoveToLastPlayerPos : NetEnemyActionBase
    {
        public float arriveDistance = 0.5f;

        private EnemyTargetFact targetFact;
        private bool waitingForAnim;

        protected override void OnActionStart()
        {
            waitingForAnim = false;
            targetFact = null;

            if (Blackboard == null || !Blackboard.TryGet(out targetFact))
                return;

            SetAnimBool(AnimPara?.walkPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (targetFact == null)
                return TaskStatus.Failure;

            if (waitingForAnim)
            {
                return GetAnimBool(AnimPara?.findLastPosPara)
                    ? TaskStatus.Running
                    : TaskStatus.Success;
            }

            if (DistanceXZ(transform.position, targetFact.LastSeenPos) > arriveDistance)
            {
                AgentMoveAndRotate(targetFact.LastSeenPos);
                return TaskStatus.Running;
            }

            targetFact.HasReachedLastPos = true;
            StopAgent();
            SetAnimBool(AnimPara?.walkPara, false);
            SetAnimBool(AnimPara?.findLastPosPara, true);
            waitingForAnim = true;
            return TaskStatus.Running;
        }

        protected override void OnActionEnd()
        {
            StopAgent();
            SetAnimBool(AnimPara?.walkPara, false);
            SetAnimBool(AnimPara?.findLastPosPara, false);
        }
    }
}