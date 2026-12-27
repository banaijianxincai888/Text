using System;
using System.Collections.Generic;
using BehaviorDesigner.Runtime;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.AI;
using ns; // 复用单机 ZombieAnimPara，保持单机源码零改动

namespace ns.Net
{
    /// <summary>
    /// 联机 AI 网络核心总机（1:1 镜像 NetPlayerCore：唯一 NetworkBehaviour，无 Update，无技能逻辑）
    /// 挂载：NetworkObject + NetworkTransform(Server权威) + NetworkAnimator(Server权威) + NavMeshAgent + BehaviorTree
    /// </summary>
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(NetworkAnimator))]
    public class NetEnemyCore : NetworkBehaviour
    {
        public const ulong NoTargetId = ulong.MaxValue;

        [Header("Root Components")]
        public NavMeshAgent agent;
        public Animator anim;
        public NetworkAnimator netAnim;
        public NetworkTransform netTransform;
        public BehaviorTree tree;
        public NetEnemyAnimEvent animEvent;

        [Header("Base Config")]
        [SerializeField] private bool activateOnSpawn;
        public ZombieAnimPara animPara = new();
        public float rotateSpeed = 180f;

        /// <summary>纯 C# 通用事实黑板（无脚本挂载）</summary>
        public NetEnemyBlackboard Blackboard { get; } = new();

        // ===== 全端最小网络同步面 =====

        /// <summary>逻辑显隐（替代 SetActive，安全支持刷怪隐藏与 Late-Join 同步）</summary>
        public NetworkVariable<bool> IsActiveInWorld = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>当前追击目标 ClientId（供客户端表现模块判定是否为本机玩家，驱动定向 BGM/呼吸）</summary>
        public NetworkVariable<ulong> TargetClientId = new(
            NoTargetId,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>Server 端高层生命周期事件：AI 显隐切换时通知模块重置内部计时/缓存</summary>
        public event Action<bool> OnServerWorldActiveChanged;

        private INetEnemyModule[] allModules;
        private readonly Dictionary<Type, INetEnemyModule> moduleLookup = new();
        private readonly List<INetEnemyModule> activeModules = new();
        private Renderer[] renderers;
        private Collider[] colliders;

        private void Awake()
        {
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (anim == null) anim = GetComponent<Animator>();
            if (netAnim == null) netAnim = GetComponent<NetworkAnimator>();
            if (netTransform == null) netTransform = GetComponent<NetworkTransform>();
            if (tree == null) tree = GetComponent<BehaviorTree>();
            if (animEvent == null) animEvent = GetComponentInChildren<NetEnemyAnimEvent>(true);

            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);

            // 自动扫描子节点下所有 AI 模块并建立 O(1) 类型表（镜像 NetUIManager）
            allModules = GetComponentsInChildren<INetEnemyModule>(true);
            moduleLookup.Clear();
            for (int i = 0; i < allModules.Length; i++)
            {
                moduleLookup[allModules[i].GetType()] = allModules[i];
            }
        }

        public override void OnNetworkSpawn()
        {
            IsActiveInWorld.OnValueChanged += HandleWorldActiveChanged;
            ApplyVisibility(IsActiveInWorld.Value);

            activeModules.Clear();
            for (int i = 0; i < allModules.Length; i++)
            {
                INetEnemyModule module = allModules[i];

                // 服务端专属模块：非 Server 端直接禁用且不绑定，彻底杜绝客户端空跑感知
                if (module is INetEnemyServerModule && !IsServer)
                {
                    if (module is Behaviour behaviour) behaviour.enabled = false;
                    continue;
                }

                activeModules.Add(module);
                module.OnEnemySpawned(this);
            }

            if (!IsServer)
            {
                // 客户端纯木偶模式：关闭行为树、寻路与 RootMotion
                if (tree != null) tree.enabled = false;
                if (agent != null) agent.enabled = false;
                if (anim != null) anim.applyRootMotion = false;
                return;
            }

            ServerSetWorldActive(activateOnSpawn);
            ServerSetBrainActive(activateOnSpawn);
        }

        public override void OnNetworkDespawn()
        {
            IsActiveInWorld.OnValueChanged -= HandleWorldActiveChanged;

            for (int i = activeModules.Count - 1; i >= 0; i--)
            {
                activeModules[i]?.OnEnemyDespawned(this);
            }
            activeModules.Clear();

            if (IsServer) Blackboard.Clear();
        }

        /// <summary>按需 O(1) 获取已挂载的子模块（镜像 NetUIManager.GetHUD&lt;T&gt;）</summary>
        public T GetModule<T>() where T : class, INetEnemyModule
        {
            return moduleLookup.TryGetValue(typeof(T), out INetEnemyModule mod) ? mod as T : null;
        }

        // ===== Server 权威原语操作（仅管实体自身，不涉具体技能）=====

        public void ServerSetTargetClient(ulong clientId)
        {
            if (IsServer && TargetClientId.Value != clientId)
                TargetClientId.Value = clientId;
        }

        public void ServerSetWorldActive(bool visible)
        {
            if (!IsServer) return;

            if (!visible)
            {
                ServerSetBrainActive(false);
                Blackboard.Clear();
                ServerSetTargetClient(NoTargetId);
            }

            IsActiveInWorld.Value = visible;
            OnServerWorldActiveChanged?.Invoke(visible);
        }

        public void ServerSetBrainActive(bool active)
        {
            if (!IsServer) return;

            if (agent != null) agent.enabled = active;
            if (tree != null)
            {
                if (active) tree.EnableBehavior();
                else tree.DisableBehavior();
            }
        }

        /// <summary>安全跨端瞬移（同步 Warp 寻路代理与 Teleport 网络变换，防止客户端拉丝穿墙）</summary>
        public void ServerTeleport(Vector3 pos, Quaternion rot)
        {
            if (!IsServer) return;

            Vector3 finalPos = NavMesh.SamplePosition(pos, out NavMeshHit hit, 2f, NavMesh.AllAreas)
                ? hit.position
                : pos;

            if (agent != null && agent.enabled) agent.Warp(finalPos);
            else transform.SetPositionAndRotation(finalPos, rot);

            netTransform?.Teleport(finalPos, rot, transform.localScale);
        }

        private void HandleWorldActiveChanged(bool prev, bool next) => ApplyVisibility(next);

        private void ApplyVisibility(bool visible)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = visible;

            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) colliders[i].enabled = visible;
        }
    }
}