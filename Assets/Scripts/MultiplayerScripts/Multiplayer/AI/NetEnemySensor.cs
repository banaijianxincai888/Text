using System;
using UnityEngine;
using ns;

namespace ns.Net
{
    [Serializable]
    public struct EnemyVisionConfig
    {
        public float viewRadius;
        [Range(0, 360)] public float viewAngle;
        public float alarmRadius;
        [Range(0, 360)] public float backViewAngle;
        public float eyeHeight;
        public float targetChestHeight;
        public float scanInterval;
        public float lostTime;
        [Tooltip("仇恨粘性(米)：避免两队友站近时 AI 来回横跳")]
        public float switchHysteresis;
        public LayerMask visionMask;

        public static EnemyVisionConfig Default => new()
        {
            viewRadius = 6f,
            viewAngle = 150f,
            alarmRadius = 2f,
            backViewAngle = 210f,
            eyeHeight = 1.3f,
            targetChestHeight = 1.1f,
            scanInterval = 0.25f,
            lostTime = 8f,
            switchHysteresis = 1.5f,
            visionMask = ~0
        };
    }

    /// <summary>
    /// 联机敌人纯 C# 视觉感知器（零 MonoBehaviour 挂载，仅 Server 端 Tick）
    /// </summary>
    public sealed class NetEnemySensor
    {
        private readonly Transform origin;
        private readonly EnemyVisionConfig cfg;
        private float nextScanTime;

        public NetEnemySensor(Transform origin, EnemyVisionConfig config)
        {
            this.origin = origin;
            this.cfg = config;
        }

        public void ResetTimer() => nextScanTime = 0f;

        /// <summary>按固定周期扫描在线玩家；未到扫描间隔返回 false（不覆写当前感知结果）</summary>
        public bool TryTickScan(NetPlayerCore currentTarget, out NetPlayerCore bestTarget)
        {
            bestTarget = null;
            if (Time.time < nextScanTime) return false;
            nextScanTime = Time.time + cfg.scanInterval;

            Vector3 eyePos = origin.position + Vector3.up * cfg.eyeHeight;
            float maxRadius = Mathf.Max(cfg.viewRadius, cfg.alarmRadius);
            float bestScore = float.MaxValue;

            foreach (NetPlayerCore p in NetPlayerCore.OnlinePlayers.Values)
            {
                if (p == null || !p.IsSpawned || p.IsDeath.Value) continue;
                // 未被追击时躲在柜/桌内的玩家免疫视野；已被追击时当面躲藏仍保持追踪
                if (p.IsOccupiedBy(PlayerStateType.Hide) && p != currentTarget) continue;

                Vector3 toPlayer = p.transform.position - origin.position;
                float dist = toPlayer.magnitude;
                if (dist > maxRadius || !IsInSector(toPlayer, dist)) continue;
                if (!HasLineOfSight(eyePos, p)) continue;

                float score = p == currentTarget ? dist - cfg.switchHysteresis : dist;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestTarget = p;
                }
            }

            return true;
        }

        private bool IsInSector(Vector3 toPlayer, float dist)
        {
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.001f) return true;

            if (dist <= cfg.viewRadius && Vector3.Angle(origin.forward, toPlayer) <= cfg.viewAngle * 0.5f)
                return true;

            return dist <= cfg.alarmRadius && Vector3.Angle(-origin.forward, toPlayer) <= cfg.backViewAngle * 0.5f;
        }

        private bool HasLineOfSight(Vector3 eyePos, NetPlayerCore player)
        {
            Vector3 dir = (player.transform.position + Vector3.up * cfg.targetChestHeight) - eyePos;
            float dist = dir.magnitude;
            if (dist < 0.001f) return true;

            return Physics.Raycast(eyePos, dir / dist, out RaycastHit hit, dist, cfg.visionMask, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<NetPlayerCore>() == player;
        }
    }
}