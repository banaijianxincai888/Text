using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetAttack : NetEnemyActionBase, IEnemyServerSignalReceiver
    {
        public SharedFloat attackDistance = 2f;
        public float attackDamage = 20f;
        public float hitGraceMargin = 0.35f;
        public float attackCooldown = 3f;

        private EnemyTargetFact targetFact;
        private float lastAttackTime;

        protected override void OnActionStart()
        {
            targetFact = null;
            if (Blackboard == null || !Blackboard.TryGet(out targetFact) || !targetFact.IsTargetValid)
                return;

            StopAgent();
            lastAttackTime = Time.time;
            SetAnimBool(AnimPara?.atkPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (targetFact == null || !targetFact.IsTargetValid)
                return TaskStatus.Success;

            if (!GetAnimBool(AnimPara?.atkPara) && Time.time - lastAttackTime >= attackCooldown)
                return TaskStatus.Success;

            RotateToTarget(targetFact.Target.transform.position);
            return TaskStatus.Running;
        }

        protected override void OnActionEnd()
        {
            SetAnimBool(AnimPara?.atkPara, false);
        }

        public void OnEnemyServerSignal(string signal)
        {
            if (signal != EnemyAnimSignals.AttackPlayer) return;
            if (targetFact == null || !targetFact.IsTargetValid) return;

            float dist = Vector3.Distance(targetFact.Target.transform.position, transform.position);
            if (dist <= attackDistance.Value + hitGraceMargin)
            {
                // TODO: 接入 NetPlayerHealth 后替换为一刀扣血
                //targetFact.Target.ServerKill();
            }
        }
    }
}