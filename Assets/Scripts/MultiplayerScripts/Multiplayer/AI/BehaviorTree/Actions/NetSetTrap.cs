using System.Collections.Generic;
using BehaviorDesigner.Runtime;
using BehaviorDesigner.Runtime.Tasks;
using Unity.Netcode;
using UnityEngine;

namespace ns.Net
{
    [TaskCategory("NetEnemy/Actions")]
    public class NetSetTrap : NetEnemyActionBase, IEnemyServerSignalReceiver
    {
        [BehaviorDesigner.Runtime.Tasks.Tooltip("挂有 NetworkObject + NetBearTrap 的预制体（需加入 NetworkPrefabsList）")]
        public GameObject trapPrefab;
        [BehaviorDesigner.Runtime.Tasks.Tooltip("可选：指定放夹挂点；留空则使用 fallbackLocalOffset")]
        public SharedTransform trapSpawnPoint;
        public Vector3 fallbackLocalOffset = new(0f, 0f, 0.75f);
        public int maxTraps = 6;

        private readonly List<NetworkObject> spawnedTraps = new();

        protected override void OnActionStart()
        {
            SetAnimBool(AnimPara?.setTrapPara, true);
        }

        public override TaskStatus OnUpdate()
        {
            if (GetAnimBool(AnimPara?.setTrapPara))
                return TaskStatus.Running;

            // 搜寻分支闭环：放完夹子后显式退出 Searching
            if (Blackboard != null && Blackboard.TryGet(out EnemyTargetFact fact))
                fact.CompleteSearch();

            return TaskStatus.Success;
        }

        protected override void OnActionEnd()
        {
            SetAnimBool(AnimPara?.setTrapPara, false);
        }

        public void OnEnemyServerSignal(string signal)
        {
            if (signal != EnemyAnimSignals.SetTrap || trapPrefab == null || Core == null || !Core.IsServer)
                return;

            spawnedTraps.RemoveAll(t => t == null || !t.IsSpawned);
            if (spawnedTraps.Count >= maxTraps) return;

            bool hasSocket = trapSpawnPoint != null && trapSpawnPoint.Value != null;
            Vector3 pos = hasSocket ? trapSpawnPoint.Value.position : transform.TransformPoint(fallbackLocalOffset);
            Quaternion rot = hasSocket ? trapSpawnPoint.Value.rotation : transform.rotation;

            GameObject instance = Object.Instantiate(trapPrefab, pos, rot);
            if (instance.TryGetComponent(out NetworkObject netObj))
            {
                netObj.Spawn(destroyWithScene: true);
                spawnedTraps.Add(netObj);
            }
            else
            {
                Object.Destroy(instance);
            }
        }
    }
}