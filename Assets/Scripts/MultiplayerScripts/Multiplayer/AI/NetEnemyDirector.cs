using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ns.Net
{
    /// <summary>
    /// 联机敌人刷怪导演（挂载在场景管理器物体上，纯 Server 调度，无需 NetworkObject）
    /// 单向依赖 NetEnemyCore / NetEnemyPatrolRoute，不掺杂陷阱等无关业务
    /// </summary>
    public class NetEnemyDirector : MonoBehaviour
    {
        [Header("Target Enemy")]
        public NetEnemyCore enemy;

        [Header("Respawn Timing")]
        public float respawnDelay = 60f;
        public float readyTime = 10f;
        public int randomCheckPointCount = 4;

        [Header("Spawn & Patrol Points")]
        public Transform[] spawnPoints;
        public Transform[] readyCheckPoints;
        public NetForceSpawnPoint[] forceSpawnPoints;

        private NetEnemyPatrolRoute patrolRoute;
        private Coroutine respawnRoutine;

        private bool IsServerActive => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        private void OnEnable()
        {
            if (enemy == null) return;

            // 直接 GetComponentInChildren，不受 NetEnemyCore.Awake 与本脚本 OnEnable 执行先后影响
            patrolRoute = enemy.GetComponentInChildren<NetEnemyPatrolRoute>(true);
            if (patrolRoute != null)
                patrolRoute.OnRouteCompleted += HandlePatrolCompleted;
        }

        private void OnDisable()
        {
            if (patrolRoute != null)
                patrolRoute.OnRouteCompleted -= HandlePatrolCompleted;
            StopRespawn();
        }

        /// <summary>
        /// 强制刷怪（供 NetLootFuse.OnServerPickedUp 传入 picker.transform.position 调用）
        /// </summary>
        public void ServerForceSpawn(Vector3 triggerPosition)
        {
            if (!IsServerActive || enemy == null || !enemy.IsSpawned) return;
            if (forceSpawnPoints == null || forceSpawnPoints.Length == 0) return;

            StopRespawn();

            NetForceSpawnPoint closest = forceSpawnPoints[0];
            float minDist = Vector3.Distance(closest.triggerItem.position, triggerPosition);

            for (int i = 1; i < forceSpawnPoints.Length; i++)
            {
                if (forceSpawnPoints[i].triggerItem == null) continue;
                float dist = Vector3.Distance(forceSpawnPoints[i].triggerItem.position, triggerPosition);
                if (dist < minDist)
                {
                    minDist = dist;
                    closest = forceSpawnPoints[i];
                }
            }

            patrolRoute?.SetRoute(closest.forceCheckPoints);
            enemy.ServerSetWorldActive(true);
            enemy.ServerSetBrainActive(true);
            enemy.ServerTeleport(closest.forceSpawnPoint.position, closest.forceSpawnPoint.rotation);
        }

        private void HandlePatrolCompleted()
        {
            if (!IsServerActive || enemy == null || !enemy.IsSpawned) return;

            StopRespawn();
            respawnRoutine = StartCoroutine(RespawnRoutine());
        }

        private IEnumerator RespawnRoutine()
        {
            enemy.ServerSetWorldActive(false);
            yield return new WaitForSeconds(respawnDelay);

            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                Transform pt = spawnPoints[UnityEngine.Random.Range(0, spawnPoints.Length)];
                enemy.ServerTeleport(pt.position, pt.rotation);
            }

            patrolRoute?.SetRoute(PickRandomPoints(readyCheckPoints, randomCheckPointCount));
            enemy.ServerSetWorldActive(true);

            // 预热动画期间先不开大脑与寻路
            string coldPara = enemy.animPara.coldAnimPara;
            if (!string.IsNullOrEmpty(coldPara)) enemy.anim?.SetBool(coldPara, true);

            yield return new WaitForSeconds(readyTime);

            if (!string.IsNullOrEmpty(coldPara)) enemy.anim?.SetBool(coldPara, false);
            enemy.ServerSetBrainActive(true);
            respawnRoutine = null;
        }

        private static Transform[] PickRandomPoints(Transform[] source, int count)
        {
            if (source == null || source.Length == 0) return Array.Empty<Transform>();

            int take = Mathf.Min(count, source.Length);
            Transform[] copy = (Transform[])source.Clone();
            for (int i = 0; i < take; i++)
            {
                int r = UnityEngine.Random.Range(i, copy.Length);
                (copy[i], copy[r]) = (copy[r], copy[i]);
            }

            Transform[] result = new Transform[take];
            Array.Copy(copy, result, take);
            return result;
        }

        private void StopRespawn()
        {
            if (respawnRoutine != null)
            {
                StopCoroutine(respawnRoutine);
                respawnRoutine = null;
            }
        }
    }

    [Serializable]
    public class NetForceSpawnPoint
    {
        public Transform triggerItem;
        public Transform forceSpawnPoint;
        public Transform[] forceCheckPoints;
    }
}