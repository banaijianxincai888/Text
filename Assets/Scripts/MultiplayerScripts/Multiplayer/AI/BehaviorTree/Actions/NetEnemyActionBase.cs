using BehaviorDesigner.Runtime.Tasks;
using UnityEngine;
using UnityEngine.AI;

namespace ns.Net
{
    /// <summary>联机 AI 行为节点基类（封装寻路、转向、动画与信号安全访问）</summary>
    public abstract class NetEnemyActionBase : Action
    {
        protected NetEnemyCore Core { get; private set; }
        protected NetEnemyBlackboard Blackboard => Core != null ? Core.Blackboard : null;
        protected NavMeshAgent Agent => Core != null ? Core.agent : null;
        protected Animator Anim => Core != null ? Core.anim : null;
        protected NetEnemyAnimEvent AnimEvent => Core != null ? Core.animEvent : null;
        protected ZombieAnimPara AnimPara => Core != null ? Core.animPara : null;

        private IEnemyServerSignalReceiver signalReceiver;

        public override void OnAwake()
        {
            Core = GetComponent<NetEnemyCore>();
            // Awake 缓存接口引用，运行期零类型转换开销
            signalReceiver = this as IEnemyServerSignalReceiver;
        }

        // 【NVI 模板方法】封死 OnStart / OnEnd，彻底杜绝子类漏注销或漏调 base
        public sealed override void OnStart()
        {
            if (signalReceiver != null)
                AnimEvent?.RegisterServerReceiver(signalReceiver);

            OnActionStart();
        }

        public sealed override void OnEnd()
        {
            if (signalReceiver != null)
                AnimEvent?.UnregisterServerReceiver(signalReceiver);

            OnActionEnd();
        }

        public override void OnBehaviorComplete()
        {
            if (signalReceiver != null)
                AnimEvent?.UnregisterServerReceiver(signalReceiver);

            base.OnBehaviorComplete();
        }

        protected virtual void OnActionStart() { }
        protected virtual void OnActionEnd() { }

        protected void AgentMoveAndRotate(Vector3 targetPos)
        {
            if (Agent == null) return;
            if (!Agent.enabled) Agent.enabled = true;
            if (!Agent.isOnNavMesh) return;

            Agent.isStopped = false;
            Agent.SetDestination(targetPos);

            Vector3 dir = Agent.steeringTarget - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(dir);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, Core.rotateSpeed * Time.deltaTime);
            }
        }

        protected void StopAgent()
        {
            if (Agent != null && Agent.isActiveAndEnabled && Agent.isOnNavMesh)
            {
                Agent.isStopped = true;
                Agent.ResetPath();
            }
        }

        protected void RotateToTarget(Vector3 targetPos)
        {
            Vector3 dir = targetPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude <= 0.0001f) return;

            Quaternion targetRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, Core.rotateSpeed * Time.deltaTime);
        }

        protected void RotateToRotation(Quaternion targetRot)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, Core.rotateSpeed * Time.deltaTime);
        }

        protected void SetAnimBool(string para, bool value)
        {
            if (Anim != null && !string.IsNullOrEmpty(para))
                Anim.SetBool(para, value);
        }

        protected bool GetAnimBool(string para)
        {
            return Anim != null && !string.IsNullOrEmpty(para) && Anim.GetBool(para);
        }

        protected static float DistanceXZ(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}

