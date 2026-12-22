using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ns.Net
{
    /// <summary>
    /// 联机玩家交互发起器：统一管理准星检测、目标缓存、0 GC 交互获取与 RPC 发包节流
    /// 【重要职责划分】本脚本不监听任何按键输入（由 NetPlayerInputEvent 负责调用），也不处理具体物品业务
    /// </summary>
    public class NetPlayerInteractor : NetworkBehaviour
    {
        [Header("References")]
        public NetPlayerCore core;

        [Header("Raycast & Throttle")]
        // 【重要】全游戏统一的交互距离标准：所有服务端交互物（门/箱子/柜子）做距离防作弊校验时都直接读取此字段
        public float interactDistance = 3f;
        public float detectInterval = 0.1f;    // 准星检测间隔（替代 MouseUIManager 重复发射线）
        public float interactCooldown = 0.15f; // 客户端防连点发包节流，保护 Host 带宽
        public string interactTag = "Interactable";
        public LayerMask interactLayer = ~0;

        // 供本地准星 UI 订阅：是否正对可交互物体（只在状态切换时触发，零轮询开销）
        public event Action<bool> OnCanInteractChanged;
        public bool CanInteract { get; private set; }

        // 预分配容器，配合 GetComponents(List) 实现交互 0 GC
        private readonly List<INetInteractable> interactableCache = new(4);
        private Transform currentTarget;
        private float nextDetectTime;
        private float nextInteractTime;

        private void Awake()
        {
            if (core == null) core = GetComponent<NetPlayerCore>();
        }

        public override void OnNetworkSpawn()
        {
            if (!IsOwner)
            {
                // 远程代理彻底停用，不跑 Update 也不监听任何输入
                // 【重要】禁用组件仅停止 Update 等生命周期，Host 端依然可以安全读取此脚本的 interactDistance 字段做服务端距离校验
                enabled = false;
                return;
            }
        }

        private void Update()
        {
            if (!IsOwner || Time.time < nextDetectTime) return;
            nextDetectTime = Time.time + detectInterval;

            UpdateRaycastTarget();
        }

        private void UpdateRaycastTarget()
        {
            Transform hitTarget = null;

            // 【架构对齐】改用 !core.IsWorldInteractBlocked：躲藏在柜内或中陷阱期间自动关闭准星交互提示
            if (core != null && !core.IsWorldInteractBlocked && Camera.main != null)
            {
                Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactLayer))
                {
                    if (string.IsNullOrEmpty(interactTag) || hit.collider.CompareTag(interactTag))
                    {
                        hitTarget = hit.collider.transform;
                    }
                }
            }

            currentTarget = hitTarget;
            bool nextCanInteract = currentTarget != null;

            // 只有准星状态真正变化时才通知 UI 换图，避免每帧刷新 Image
            if (CanInteract != nextCanInteract)
            {
                CanInteract = nextCanInteract;
                OnCanInteractChanged?.Invoke(CanInteract);
            }
        }

        /// <summary>
        /// 对当前准星命中的物体发起交互（由 NetPlayerInputEvent 调用）
        /// </summary>
        public void TryInteractTarget()
        {
            // 【重要】三重拦截：仅本机可发起 + 世界交互未被锁定 + 客户端发包节流冷却
            if (!IsOwner || core == null || core.IsWorldInteractBlocked || Time.time < nextInteractTime) return;

            // 【重要】按键瞬间补发一次即时射线，消除 0.1s 定时检测可能带来的转头瞬间手感延迟
            UpdateRaycastTarget();
            if (currentTarget == null) return;

            nextInteractTime = Time.time + interactCooldown;

            // 使用复用 List 获取所有交互组件（支持同一物体同时挂门和解密锁），全程 0 GC
            interactableCache.Clear();
            currentTarget.GetComponents(interactableCache);
            if (interactableCache.Count == 0)
                currentTarget.GetComponentsInParent(false, interactableCache);

            for (int i = 0; i < interactableCache.Count; i++)
            {
                interactableCache[i].TryInteract(core);
            }
        }
    }
}