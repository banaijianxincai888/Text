using System;
using UnityEngine;

namespace ns.Net
{
    /// <summary>
    /// 联机 AI 巡逻路线插件（挂载在 NetEnemy/Sensors 下，非 Server 端自动禁用）
    /// 管理当前巡逻路点与安全游标，彻底解耦 NetEnemyCore 与场景刷怪导演
    /// </summary>
    public class NetEnemyPatrolRoute : MonoBehaviour, INetEnemyServerModule
    {
        [Tooltip("默认巡逻点（无 Director 时独立循环；有 Director 时由其动态覆盖）")]
        public Transform[] checkPoints;

        /// <summary>走完最后一个巡逻点时通知外部导演（如 NetEnemyDirector）</summary>
        public event Action OnRouteCompleted;

        public int CurrentIndex { get; private set; }
        public bool HasValidRoute => checkPoints != null && checkPoints.Length > 0;

        public Transform CurrentWaypoint =>
            HasValidRoute && CurrentIndex >= 0 && CurrentIndex < checkPoints.Length
                ? checkPoints[CurrentIndex]
                : null;

        public void OnEnemySpawned(NetEnemyCore core) => ResetIndex();

        public void OnEnemyDespawned(NetEnemyCore core) => ResetIndex();

        /// <summary>由外部导演动态下发新巡逻路线，强制复位游标防止数组越界</summary>
        public void SetRoute(Transform[] newPoints)
        {
            checkPoints = newPoints;
            CurrentIndex = 0;
        }

        public void ResetIndex() => CurrentIndex = 0;

        /// <summary>
        /// 推进到下一个巡逻点；若已走完最后一站则复位游标、触发 OnRouteCompleted 并返回 true
        /// </summary>
        public bool AdvanceOrComplete()
        {
            if (!HasValidRoute) return false;

            if (CurrentIndex >= checkPoints.Length - 1)
            {
                CurrentIndex = 0;
                OnRouteCompleted?.Invoke();
                return true;
            }

            CurrentIndex++;
            return false;
        }
    }
}