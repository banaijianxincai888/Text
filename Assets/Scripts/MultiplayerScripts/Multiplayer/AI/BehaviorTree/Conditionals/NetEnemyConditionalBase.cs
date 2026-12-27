using BehaviorDesigner.Runtime.Tasks;
using ns.Net;
using System.Collections;
using UnityEngine;

namespace ns.Net
{
    /// <summary>联机 AI 条件节点基类（仅 Server 端运行，只读 Core 与 Blackboard）</summary>
    public abstract class NetEnemyConditionalBase : Conditional
    {
        protected NetEnemyCore Core { get; private set; }
        protected NetEnemyBlackboard Blackboard => Core != null ? Core.Blackboard : null;

        public override void OnAwake()
        {
            Core = GetComponent<NetEnemyCore>();
        }
    }
}