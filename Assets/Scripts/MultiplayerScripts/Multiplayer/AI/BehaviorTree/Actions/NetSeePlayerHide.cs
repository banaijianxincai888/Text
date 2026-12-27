using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;
using ns;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetSeePlayerHide : NetEnemyActionBase, IEnemyServerSignalReceiver
    {
        private enum Stage : byte { Moving, Rotating, Playing }

        public float arriveDistance = 0.2f;
        public float alignAngle = 5f;


        private EnemyTargetFact targetFact;
        private NetHideout targetHideout;
        private string activeSearchPara;
        private Stage stage;

        protected override void OnActionStart()
        {
            targetFact = null;
            targetHideout = null;
            activeSearchPara = string.Empty;
            stage = Stage.Moving;

            if (Blackboard == null || !Blackboard.TryGet(out targetFact) || !targetFact.IsTargetValid)
                return;

            targetHideout = targetFact.Target.CurrentOccupiable as NetHideout;
            if (targetHideout == null || !targetHideout.IsSpawned)
                return;

            SetAnimBool(AnimPara?.walkPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (targetFact == null || !targetFact.IsTargetValid || targetHideout == null || !targetHideout.IsSpawned)
                return TaskStatus.Failure;

            // 演出期间持续续期追击，防止旋转或动画播到一半超时丢失目标
            targetFact.ExtendChase(1f);

            return stage switch
            {
                Stage.Moving => TickMoving(),
                Stage.Rotating => TickRotating(),
                Stage.Playing => GetAnimBool(activeSearchPara) ? TaskStatus.Running : TaskStatus.Success,
                _ => TaskStatus.Failure
            };
        }

        private TaskStatus TickMoving()
        {
            Vector3 destPos = targetHideout.aiSearchPoint != null
                ? targetHideout.aiSearchPoint.position
                : targetFact.Target.transform.position;

            if (DistanceXZ(transform.position, destPos) > arriveDistance)
            {
                AgentMoveAndRotate(destPos);
                return TaskStatus.Running;
            }

            // 到达目标点：停步并关闭走路动画，切入旋转对齐阶段
            StopAgent();
            SetAnimBool(AnimPara?.walkPara, false);
            stage = Stage.Rotating;

            // 同帧立即检测一次朝向：若本就正对目标，避免多卡 1 帧 Idle
            return TickRotating();
        }

        private TaskStatus TickRotating()
        {
            if (!TryAlignToTarget())
                return TaskStatus.Running;

            activeSearchPara = targetHideout.GetEnemySearchAnimPara(AnimPara);
            if (string.IsNullOrEmpty(activeSearchPara))
                return TaskStatus.Failure;

            SetAnimBool(activeSearchPara, true);
            stage = Stage.Playing;
            return TaskStatus.Running;
        }

        /// <summary>
        /// 仅在水平 XZ 平面内对齐朝向，防止目标点存在轻微俯仰角或高度差导致永远转不到位
        /// </summary>
        private bool TryAlignToTarget()
        {
            Vector3 desiredForward = targetHideout.aiSearchPoint != null
                ? targetHideout.aiSearchPoint.forward
                : targetFact.Target.transform.forward;

            desiredForward.y = 0f;
            if (desiredForward.sqrMagnitude < 0.0001f)
                return true;

            desiredForward.Normalize();
            RotateToRotation(Quaternion.LookRotation(desiredForward, Vector3.up));

            Vector3 currentForward = transform.forward;
            currentForward.y = 0f;
            if (currentForward.sqrMagnitude < 0.0001f)
                return true;

            return Vector3.Angle(currentForward.normalized, desiredForward) <= alignAngle;
        }

        protected override void OnActionEnd()
        {
            StopAgent();
            SetAnimBool(AnimPara?.walkPara, false);
            SetAnimBool(activeSearchPara, false);

            if (targetHideout != null && targetHideout.IsSpawned)
                targetHideout.isAIInteract.Value = false;

            targetHideout = null;
            activeSearchPara = string.Empty;
        }

        public void OnEnemyServerSignal(string signal)
        {
            if (targetHideout == null || !targetHideout.IsSpawned) return;

            switch (signal)
            {
                case EnemyAnimSignals.SetAIInteract:
                    targetHideout.isAIInteract.Value = true;
                    break;
                case EnemyAnimSignals.CancelAIInteract:
                    targetHideout.isAIInteract.Value = false;
                    break;
                case EnemyAnimSignals.OpenCabinet:
                    // 第四步将在 NetHideout 升级为全端 RPC 同步开合
                    targetHideout.OpenDoor();
                    break;
                case EnemyAnimSignals.CloseCabinet:
                    targetHideout.CloseDoor();
                    break;
                case EnemyAnimSignals.CatchPlayer:
                    if (targetFact != null && targetFact.IsTargetValid)
                    {
                        // 第四步将在 NetHideout 补全 Owner 权威击退与被抓动画演出 RPC
                        //targetFact.Target.ServerKill();
                        targetHideout.ServerCatchOccupant(targetFact.Target);
                    }
                    break;
            }
        }

       
    }
}