using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ns.Net
{
    /// <summary>
    /// 联机场景 UI 总控中心（本地单例，严禁继承 NetworkBehaviour）
    /// 【四大全局职责】
    ///   1. HUD 生命周期托管：监听本机玩家 Spawn/Despawn，统一驱动所有 INetPlayerHUD 绑定与清理
    ///   2. 泛型面板注册表：通过 GetHUD<T>() 替代写死十几个 public 字段，新增面板时本类 0 改动
    ///   3. 模态窗口与光标统一仲裁：用 HashSet 统计打开的弹窗（死亡/暂停/解谜），彻底杜绝多界面争抢 Cursor.lockState
    ///   4. 公共动效工具：防协程冲突的 CanvasGroup 透明度渐变
    /// </summary>
    public class NetUIManager : MonoBehaviour
    {
        public static NetUIManager Instance { get; private set; }

        [Header("Shared Static Config")]
        [Tooltip("拖入与玩家 NetPlayerBag 相同的物品映射表资产")]
        public NetItemDatabaseSO itemDatabase;

        private INetPlayerHUD[] hudPanels;
        private readonly Dictionary<Type, INetPlayerHUD> hudLookup = new();
        private NetPlayerCore boundPlayer;

        // 【联机关键设计：模态弹窗仲裁表】
        // 联机模式严禁使用 Time.timeScale = 0 暂停游戏！
        // 所有需要鼠标点击的弹窗（死亡面板、ESC 暂停菜单、密码锁解谜）打开时调用 RegisterModalOpen(this)，
        // 关闭时调用 UnregisterModalClose(this)。只有当所有弹窗全关掉，才自动锁回鼠标。
        private readonly HashSet<object> activeModals = new();
        public bool IsAnyModalOpen => activeModals.Count > 0;

        private readonly Dictionary<CanvasGroup, Coroutine> fadeCoroutines = new();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            // 自动扫描 Canvas 下所有子 HUD（含未激活节点）并建立 O(1) 类型索引
            hudPanels = GetComponentsInChildren<INetPlayerHUD>(true);
            hudLookup.Clear();
            for (int i = 0; i < hudPanels.Length; i++)
            {
                hudLookup[hudPanels[i].GetType()] = hudPanels[i];
            }
        }

        private void OnEnable()
        {
            NetPlayerCore.OnLocalPlayerSpawned += HandleLocalPlayerSpawned;
            NetPlayerCore.OnLocalPlayerDespawned += HandleLocalPlayerDespawned;

            // 补发兜底：若 UI 晚于本机玩家启用，立即补做一次绑定
            if (NetPlayerCore.Local != null && boundPlayer != NetPlayerCore.Local)
            {
                HandleLocalPlayerSpawned(NetPlayerCore.Local);
            }
            else
            {
                RefreshCursorState();
            }
        }

        private void OnDisable()
        {
            NetPlayerCore.OnLocalPlayerSpawned -= HandleLocalPlayerSpawned;
            NetPlayerCore.OnLocalPlayerDespawned -= HandleLocalPlayerDespawned;
        }

        private void OnDestroy()
        {
            if (boundPlayer != null)
            {
                HandleLocalPlayerDespawned(boundPlayer);
            }
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// 泛型按需获取任意子 HUD（例如 NetUIManager.Instance.GetHUD<NetBagUI>()）
        /// </summary>
        public T GetHUD<T>() where T : class, INetPlayerHUD
        {
            return hudLookup.TryGetValue(typeof(T), out INetPlayerHUD panel) ? panel as T : null;
        }

        // ============================================================
        // 1. 模态弹窗与光标统一仲裁
        // ============================================================

        public void RegisterModalOpen(object modalOwner)
        {
            if (modalOwner == null) return;
            activeModals.Add(modalOwner);
            RefreshCursorState();
        }

        public void UnregisterModalClose(object modalOwner)
        {
            if (modalOwner == null) return;
            activeModals.Remove(modalOwner);
            RefreshCursorState();
        }

        private void RefreshCursorState()
        {
            // 大厅未生成角色，或局内有任意弹窗处于打开状态 -> 解锁显示鼠标
            bool shouldUnlock = boundPlayer == null || IsAnyModalOpen;
            Cursor.lockState = shouldUnlock ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = shouldUnlock;
        }

        // ============================================================
        // 2. 本机玩家生命周期绑定
        // ============================================================

        private void HandleLocalPlayerSpawned(NetPlayerCore localPlayer)
        {
            if (localPlayer == null || boundPlayer == localPlayer) return;

            if (boundPlayer != null)
                HandleLocalPlayerDespawned(boundPlayer);

            boundPlayer = localPlayer;
            activeModals.Clear();

            for (int i = 0; i < hudPanels.Length; i++)
            {
                hudPanels[i].BindLocalPlayer(localPlayer);
            }

            RefreshCursorState();
        }

        private void HandleLocalPlayerDespawned(NetPlayerCore localPlayer)
        {
            if (boundPlayer == null || boundPlayer != localPlayer) return;

            for (int i = 0; i < hudPanels.Length; i++)
            {
                hudPanels[i].UnbindLocalPlayer(localPlayer);
            }

            boundPlayer = null;
            activeModals.Clear();
            RefreshCursorState();
        }

        // ============================================================
        // 3. 防冲突 CanvasGroup 渐变工具
        // ============================================================

        public void FadeCanvasGroup(CanvasGroup group, float targetAlpha, float duration, float holdBeforeFade = 0f)
        {
            if (group == null) return;

            if (fadeCoroutines.TryGetValue(group, out Coroutine running) && running != null)
            {
                StopCoroutine(running);
            }

            fadeCoroutines[group] = StartCoroutine(FadeRoutine(group, targetAlpha, duration, holdBeforeFade));
        }

        private IEnumerator FadeRoutine(CanvasGroup group, float targetAlpha, float duration, float holdBeforeFade)
        {
            if (holdBeforeFade > 0f)
                yield return new WaitForSeconds(holdBeforeFade);

            float startAlpha = group.alpha;
            if (duration <= 0f)
            {
                group.alpha = targetAlpha;
                fadeCoroutines.Remove(group);
                yield break;
            }

            float timer = 0f;
            while (timer < duration)
            {
                timer += Time.deltaTime;
                group.alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(timer / duration));
                yield return null;
            }

            group.alpha = targetAlpha;
            fadeCoroutines.Remove(group);
        }
    }
}