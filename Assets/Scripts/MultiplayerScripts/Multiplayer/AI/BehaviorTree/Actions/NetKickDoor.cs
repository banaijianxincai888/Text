using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetKickDoor : NetEnemyActionBase, IEnemyServerSignalReceiver
    {
        public int kicksToBreak = 3;
        public float arriveDistance = 0.5f;
        public float alignAngle = 5f;

        private NetDoor targetDoor;
        private Transform kickPoint;
        private int currentKicks;

        protected override void OnActionStart()
        {
            currentKicks = 0;
            targetDoor = null;
            kickPoint = null;

            if (Blackboard == null || !Blackboard.TryGet(out targetDoor) || targetDoor == null || !targetDoor.IsSpawned)
                return;

            targetDoor.isAIInteract.Value = true;
            kickPoint = targetDoor.SelectKickPoint(transform) ?? targetDoor.transform;
            SetAnimBool(AnimPara?.walkPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (targetDoor == null || !targetDoor.IsSpawned || targetDoor.IsOpen || targetDoor.isLock.Value)
                return TaskStatus.Success;

            if (currentKicks >= kicksToBreak)
                return TaskStatus.Success;

            if (DistanceXZ(transform.position, kickPoint.position) <= arriveDistance)
            {
                StopAgent();
                SetAnimBool(AnimPara?.walkPara, false);
                RotateToRotation(kickPoint.rotation);

                if (Vector3.Angle(transform.forward, kickPoint.forward) <= alignAngle)
                    SetAnimBool(AnimPara?.kickDoorPara, true);
            }
            else
            {
                SetAnimBool(AnimPara?.kickDoorPara, false);
                SetAnimBool(AnimPara?.walkPara, true);
                AgentMoveAndRotate(kickPoint.position);
            }

            return TaskStatus.Running;
        }

        protected override void OnActionEnd()
        {
            StopAgent();
            SetAnimBool(AnimPara?.walkPara, false);
            SetAnimBool(AnimPara?.kickDoorPara, false);

            if (targetDoor != null)
            {
                if (targetDoor.IsSpawned) targetDoor.isAIInteract.Value = false;
                Blackboard?.RemoveIfMatch(targetDoor);
                targetDoor = null;
            }
        }

        public void OnEnemyServerSignal(string signal)
        {
            if (signal != EnemyAnimSignals.BreakDoor || targetDoor == null || !targetDoor.IsSpawned)
                return;

            currentKicks++;
            if (currentKicks >= kicksToBreak)
                targetDoor.ServerForceOpenByAI(transform);
            else
                targetDoor.PlayDoorShakeRpc(isAI: true);
        }
    }
}