using System;
using System.Collections.Generic;
using UnityEngine;

namespace ns.Net
{
    /// <summary>服务端动画关键帧接收协议（ISP：仅需监听动画帧的行为节点实现此接口）</summary>
    public interface IEnemyServerSignalReceiver
    {
        void OnEnemyServerSignal(string signal);
    }

    public static class EnemyAnimSignals
    {
        public const string AttackPlayer = "AttackPlayer";
        public const string BreakDoor = "BreakDoor";
        public const string SetAIInteract = "SetAIInteract";
        public const string CancelAIInteract = "CancelAIInteract";
        public const string OpenCabinet = "OpenCabinet";
        public const string CloseCabinet = "CloseCabinet";
        public const string CatchPlayer = "CatchPlayer";
        public const string SetTrap = "SetTrap";

        public const string FootStep = "FootStep";
        public const string AxeSound = "AxeSound";
    }

    public class NetEnemyAnimEvent : MonoBehaviour
    {
        public NetEnemyCore core;

        // 全端音效只在 Spawn/Despawn 绑定一次，保留普通事件即可
        public event Action<string> OnVisualSignal;

        // 服务端行为树节点高频进出，改用预分配 List 实现 0 GC 注册与分发
        private readonly List<IEnemyServerSignalReceiver> serverReceivers = new(2);

        private bool IsServerReady => core != null && core.IsSpawned && core.IsServer;

        private void Awake()
        {
            if (core == null) core = GetComponentInParent<NetEnemyCore>();
        }

        public void RegisterServerReceiver(IEnemyServerSignalReceiver receiver)
        {
            if (receiver != null && !serverReceivers.Contains(receiver))
                serverReceivers.Add(receiver);
        }

        public void UnregisterServerReceiver(IEnemyServerSignalReceiver receiver)
        {
            if (receiver != null)
                serverReceivers.Remove(receiver);
        }

        public void EmitServerSignal(string signal)
        {
            if (!IsServerReady || string.IsNullOrEmpty(signal)) return;

            // 倒序遍历 + 越界保护：即使回调中立刻停树或移除接收者也不会抛集合修改异常
            for (int i = serverReceivers.Count - 1; i >= 0; i--)
            {
                if (i < serverReceivers.Count)
                    serverReceivers[i]?.OnEnemyServerSignal(signal);
            }
        }

        public void EmitVisualSignal(string signal)
        {
            if (core != null && core.IsSpawned && !string.IsNullOrEmpty(signal))
                OnVisualSignal?.Invoke(signal);
        }

        public void OnCancelAnim(string animPara)
        {
            if (IsServerReady && core.anim != null && !string.IsNullOrEmpty(animPara))
                core.anim.SetBool(animPara, false);
        }

        // ===== 兼容单机既有 Animation Clip 事件名 =====
        public void AttackPlayer() => EmitServerSignal(EnemyAnimSignals.AttackPlayer);
        public void BreakDoor() => EmitServerSignal(EnemyAnimSignals.BreakDoor);
        public void SetAIInteract() => EmitServerSignal(EnemyAnimSignals.SetAIInteract);
        public void CancelAIInteract() => EmitServerSignal(EnemyAnimSignals.CancelAIInteract);
        public void OpenCabinet() => EmitServerSignal(EnemyAnimSignals.OpenCabinet);
        public void CloseCabinet() => EmitServerSignal(EnemyAnimSignals.CloseCabinet);
        public void CatchPlayer() => EmitServerSignal(EnemyAnimSignals.CatchPlayer);
        public void SetTrap() => EmitServerSignal(EnemyAnimSignals.SetTrap);

        public void FootStep() => EmitVisualSignal(EnemyAnimSignals.FootStep);
        public void AxeSound() => EmitVisualSignal(EnemyAnimSignals.AxeSound);
    }
}