using BehaviorDesigner.Runtime.Tasks;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetPursuit : NetEnemyActionBase
    {
        protected override void OnActionStart()
        {
            SetAnimBool(AnimPara?.pursuitPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (Blackboard == null || !Blackboard.TryGet(out EnemyTargetFact fact) || !fact.IsChasing)
                return TaskStatus.Failure;

            AgentMoveAndRotate(fact.Target.transform.position);
            return TaskStatus.Running;
        }

        protected override void OnActionEnd()
        {
            StopAgent();
            SetAnimBool(AnimPara?.pursuitPara, false);
        }
    }
}