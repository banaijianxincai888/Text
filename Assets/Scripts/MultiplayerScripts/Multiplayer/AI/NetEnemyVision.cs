using UnityEngine;
using ns; // 复用单机 PlayerStateType

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ns.Net
{
    /// <summary>
    /// 视觉感知写入黑板的纯事实对象（行为树节点只依赖此数据结构，不耦合 NetEnemyVision）
    /// </summary>
    public sealed class EnemyTargetFact
    {
        public NetPlayerCore Target;
        public Vector3 LastSeenPos;
        public float LoseSightAtTime;
        public bool IsInSight;
        public bool NeedsSearch;
        public bool HasReachedLastPos;

        public bool IsTargetValid => Target != null && Target.IsSpawned && !Target.IsDeath.Value;
        public bool IsChasing => IsTargetValid && Time.time < LoseSightAtTime;

        /// <summary>供柜前抓人等动作在演出期间续期追击，防止动画播一半触发丢失超时</summary>
        public void ExtendChase(float extraSeconds)
        {
            LoseSightAtTime = Mathf.Max(LoseSightAtTime, Time.time + extraSeconds);
        }

        /// <summary>搜寻分支（去最后位置 -> 放夹子）全部完成后调用，闭环退出搜寻态</summary>
        public void CompleteSearch()
        {
            NeedsSearch = false;
            HasReachedLastPos = false;
            if (!IsChasing) Target = null;
        }

        public void Clear()
        {
            Target = null;
            IsInSight = false;
            NeedsSearch = false;
            HasReachedLastPos = false;
            LoseSightAtTime = 0f;
        }
    }

    /// <summary>
    /// 联机 AI 视觉感知插件（挂载在 NetEnemy/Sensors 下，非 Server 端由 NetEnemyCore 自动禁用）
    /// 只负责扫描在线玩家并刷新 Blackboard 中的 EnemyTargetFact，不涉足任何门/柜子/BGM 逻辑
    /// </summary>
    public class NetEnemyVision : MonoBehaviour, INetEnemyServerModule
    {
        [Header("Front & Back Sector (对齐单机视野配置)")]
        public float viewRadius = 6f;
        [Range(0f, 360f)] public float viewAngle = 150f;
        public float alarmRadius = 2f;
        [Range(0f, 360f)] public float backViewAngle = 210f;
        public float eyeHeight = 1.3f;
        public float targetChestHeight = 1.1f;

        [Header("Tracking & Hysteresis")]
        public float scanInterval = 0.25f;
        public float lostTime = 8f;
        [Tooltip("仇恨粘性(米)：避免两名队友距离相近时 AI 在两人间每帧来回切换目标")]
        public float switchHysteresis = 1.5f;
        [Tooltip("勾选墙壁/障碍物层与玩家层，切勿勾入触发器或空气墙层")]
        public LayerMask visionMask = ~0;

        private NetEnemyCore core;
        private float nextScanTime;

        public void OnEnemySpawned(NetEnemyCore enemyCore)
        {
            core = enemyCore;
            nextScanTime = 0f;
            core.OnServerWorldActiveChanged += HandleWorldActiveChanged;
        }

        public void OnEnemyDespawned(NetEnemyCore enemyCore)
        {
            if (core != null)
                core.OnServerWorldActiveChanged -= HandleWorldActiveChanged;
            core = null;
        }

        private void HandleWorldActiveChanged(bool visible)
        {
            // 重新现身时重置扫描冷却，确保首帧即可感知周围玩家
            nextScanTime = 0f;
        }

        private void Update()
        {
            if (core == null || !core.IsActiveInWorld.Value) return;

            EnemyTargetFact fact = core.Blackboard.GetOrCreate<EnemyTargetFact>();

            // 1. 当前锁定目标死亡或断线 -> 立即清空事实，由行为树自然回落巡逻或改追其他队友
            if (fact.Target != null && !fact.IsTargetValid)
            {
                fact.Clear();
                core.ServerSetTargetClient(NetEnemyCore.NoTargetId);
            }

            // 2. 周期执行多目标视野扫描
            if (Time.time >= nextScanTime)
            {
                nextScanTime = Time.time + scanInterval;
                NetPlayerCore seen = FindBestVisiblePlayer(fact.Target);

                if (seen != null)
                {
                    fact.Target = seen;
                    fact.LastSeenPos = seen.transform.position;
                    fact.LoseSightAtTime = Time.time + lostTime;
                    fact.IsInSight = true;
                    fact.NeedsSearch = true;
                    fact.HasReachedLastPos = false;
                    core.ServerSetTargetClient(seen.OwnerClientId);
                    return;
                }

                fact.IsInSight = false;
            }

            // 3. 追击宽限期内持续同步最后位置；一旦超时立即释放追击锁定，行为树自动切入 Searching 分支
            if (fact.IsChasing)
            {
                fact.LastSeenPos = fact.Target.transform.position;
            }
            else if (core.TargetClientId.Value != NetEnemyCore.NoTargetId)
            {
                core.ServerSetTargetClient(NetEnemyCore.NoTargetId);
            }
        }

        private NetPlayerCore FindBestVisiblePlayer(NetPlayerCore currentTarget)
        {
            // 始终以敌人根节点为准，防止 Sensors 子节点误偏移导致视野错位
            Transform root = core.transform;
            Vector3 eyePos = root.position + Vector3.up * eyeHeight;
            float maxRadius = Mathf.Max(viewRadius, alarmRadius);

            NetPlayerCore best = null;
            float bestScore = float.MaxValue;

            foreach (NetPlayerCore player in NetPlayerCore.OnlinePlayers.Values)
            {
                if (player == null || !player.IsSpawned || player.IsDeath.Value) continue;

                // 未被追击时躲在柜/桌内的玩家免疫视野；被追击中当面躲藏仍保留追踪
                if (player.IsOccupiedBy(PlayerStateType.Hide) && player != currentTarget) continue;

                Vector3 toPlayer = player.transform.position - root.position;
                float dist = toPlayer.magnitude;
                if (dist > maxRadius || !IsInVisionSector(root, toPlayer, dist)) continue;
                if (!HasLineOfSight(eyePos, player)) continue;

                float score = player == currentTarget ? dist - switchHysteresis : dist;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = player;
                }
            }

            return best;
        }

        private bool IsInVisionSector(Transform root, Vector3 toPlayer, float dist)
        {
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.0001f) return true;

            if (dist <= viewRadius && Vector3.Angle(root.forward, toPlayer) <= viewAngle * 0.5f)
                return true;

            return dist <= alarmRadius && Vector3.Angle(-root.forward, toPlayer) <= backViewAngle * 0.5f;
        }

        private bool HasLineOfSight(Vector3 eyePos, NetPlayerCore player)
        {
            Vector3 targetPos = player.transform.position + Vector3.up * targetChestHeight;
            Vector3 dir = targetPos - eyePos;
            float dist = dir.magnitude;
            if (dist < 0.001f) return true;

            return Physics.Raycast(eyePos, dir / dist, out RaycastHit hit, dist, visionMask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<NetPlayerCore>() == player;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Transform root = core != null ? core.transform : (GetComponentInParent<NetEnemyCore>()?.transform ?? transform);
            Vector3 center = root.position + Vector3.up * eyeHeight;

            DrawSectorGizmo(center, root.forward, viewAngle, viewRadius, new Color(1f, 0f, 0f, 0.18f));
            DrawSectorGizmo(center, -root.forward, backViewAngle, alarmRadius, new Color(1f, 0.92f, 0.016f, 0.18f));
        }

        private static void DrawSectorGizmo(Vector3 center, Vector3 forward, float angle, float radius, Color color)
        {
            if (radius <= 0f || angle <= 0f) return;

            Vector3 leftBound = Quaternion.Euler(0f, -angle * 0.5f, 0f) * forward;
            Vector3 rightBound = Quaternion.Euler(0f, angle * 0.5f, 0f) * forward;

            Handles.color = color;
            Handles.DrawSolidArc(center, Vector3.up, leftBound, angle, radius);
            Handles.DrawLine(center, center + leftBound * radius);
            Handles.DrawLine(center, center + rightBound * radius);
        }
#endif
    }
}