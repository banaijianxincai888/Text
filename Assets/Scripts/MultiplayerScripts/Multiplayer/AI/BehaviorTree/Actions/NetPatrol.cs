using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetPatrol : NetEnemyActionBase
    {
        public float arriveDistance = 0.5f;

        private NetEnemyPatrolRoute route;
        private bool waitingForAlert;

        protected override void OnActionStart()
        {
            waitingForAlert = false;
            route = Core?.GetModule<NetEnemyPatrolRoute>();

            if (route != null && route.HasValidRoute)
                SetAnimBool(AnimPara?.walkPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (route == null || !route.HasValidRoute)
                return TaskStatus.Failure;

            if (waitingForAlert)
            {
                if (!GetAnimBool(AnimPara?.alarmPara))
                {
                    if (route.AdvanceOrComplete())
                        return TaskStatus.Success;

                    waitingForAlert = false;
                    SetAnimBool(AnimPara?.walkPara, true);
                }
                return TaskStatus.Running;
            }

            Transform waypoint = route.CurrentWaypoint;
            if (waypoint == null)
                return TaskStatus.Failure;

            if (DistanceXZ(transform.position, waypoint.position) <= arriveDistance)
            {
                StopAgent();
                SetAnimBool(AnimPara?.walkPara, false);
                SetAnimBool(AnimPara?.alarmPara, true);
                waitingForAlert = true;
            }
            else
            {
                AgentMoveAndRotate(waypoint.position);
            }

            return TaskStatus.Running;
        }

        protected override void OnActionEnd()
        {
            StopAgent();
            SetAnimBool(AnimPara?.walkPara, false);
            SetAnimBool(AnimPara?.alarmPara, false);
        }
    }
}