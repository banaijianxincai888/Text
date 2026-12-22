using ns; // 【联机改动点 1】直接引入单机命名空间，复用 PlayerStateType 枚举和 AnimPara 类
using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.Rendering;

namespace ns.Net
{
    // 【联机改动点 2】单机版继承 MonoSingleton<PlayerCore>（默认全场景只有一个玩家）
    // 联机版必须改为继承 NetworkBehaviour（NGO 网络脚本基类，提供 IsOwner、IsServer、OnNetworkSpawn 等核心能力）
    // 强制挂载三个 NGO 核心组件：网络身份(NetworkObject)、位移同步(NetworkTransform)、动画同步(NetworkAnimator)
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(NetworkAnimator))]
    public class NetPlayerCore : NetworkBehaviour
    {
        // 【联机改动点 3】消灭单机版的 PlayerCore.Instance 全局单例
        // 联机场景中会有多个玩家预制体实例，改用 Local 指向“本机玩家自己”，用 OnlinePlayers 记录“房间内所有在线玩家”
        public static NetPlayerCore Local { get; private set; }
        public static readonly Dictionary<ulong, NetPlayerCore> OnlinePlayers = new();

        [Header("Visuals & Sockets")]
        [SerializeField] private SkinnedMeshRenderer headRenderer;
        public GameObject carryBoxVisual; // 玩家手里拿着的箱子视觉模型（默认取消勾选激活）
        public Transform dropBoxTF;       // 与 carryBoxVisual 放一起，统一管理箱子挂点

        [Header("Components")]
        public Animator anim;
        public CharacterController controller;
        public NetworkAnimator netAnim; // 【联机改动点 4】新增：用于同步瞬时 Trigger 动画（如死亡、开门、拾取）
        public NetPlayerMovement movement;
        public NetPlayerCamera playerCamera;
        public NetPlayerInteractor interactor;
        public NetPlayerInputEvent inputEvent;

        public NetPlayerBag bag;

        public NetPlayerAnimEvent animEvent;

        // 【新增】统一由 Core 持有并管理 C# 输入表生命周期，替代 Unity 的 PlayerInput 组件
        public InputSystemAutoGenerate InputActions { get; private set; }

        //  顶部新增 using System; 并在字典下方新增 2 个静态生命周期事件：
        public static event Action<NetPlayerCore> OnLocalPlayerSpawned;
        public static event Action<NetPlayerCore> OnLocalPlayerDespawned;

        [Header("Animation (直接复用单机版 AnimPara)")]
        public AnimPara animPara = new();

        // 【联机改动点 5】NetworkVariable（网络变量）：用于在主机与所有客户端之间自动同步状态数据
        // 泛型参数必须是值类型/枚举；参数依次为：默认值、读权限(全员可读)、写权限(仅归属客户端可写)
        public NetworkVariable<PlayerStateType> CurrentState = new(
            PlayerStateType.Walk,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner
        );

        // 【联机改动点 6】死亡状态采用 Server 权威（写权限为 Server）
        // 原因：伤害结算与敌人 AI 都在 Host/Server 端运行，防止客户端篡改本地血量作弊
        public NetworkVariable<bool> IsDeath = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        // 【架构定稿：单槽位多态占用】
        // 用唯一 1 个 struct 网络变量替代所有玩法专属引用（箱子 / 躲藏 / 未来的捕熊夹等）：
        //   1. 原子同步：IsOccupied + StateType + TargetRef 同帧送达，消灭状态撕裂与非法组合
        //   2. 依赖倒置：Core 不再认识 NetBox / NetHideout 等具体类，只依赖 INetOccupiable 接口，彻底防止膨胀为上帝类
        public NetworkVariable<NetOccupationData> Occupation = new(
            NetOccupationData.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        // 运行时本地解析缓存（避免每帧通过 TargetRef.TryGet 查询 NGO SpawnManager 字典）
        public INetOccupiable CurrentOccupiable { get; private set; }

        // 【关键细节】缓存最近一次绑定的对象（解绑瞬间不置空）
        // 用途：出柜时 Server 会先清空 Occupation，随后出柜动画播到一半触发 OpenCabinetDoor() 动画事件，
        //       此时可通过 LastOccupiable 精准找回刚才那个柜子推开门，避免空引用
        public INetOccupiable LastOccupiable { get; private set; }

        // ===== 面向状态机、移动、相机、输入的统一查询属性 =====
        public bool IsOccupied => Occupation.Value.IsOccupied;
        public bool IsOccupiedBy(PlayerStateType type) => IsOccupied && Occupation.Value.StateType == type;

        // 统一拦截判定：一行替代无限增长的 if (IsHiding || IsTrapped || ...)
        public bool IsMovementBlocked => isAniming || IsDeath.Value || (CurrentOccupiable?.BlocksMovement ?? false);
        public bool IsWorldInteractBlocked => isAniming || IsDeath.Value || (CurrentOccupiable?.BlocksWorldInteract ?? false);

        [HideInInspector] public bool isAniming;

        private void Awake()
        {
            // 注意：Awake() 时物体刚 Instantiate，尚未向 NGO 注册，此时 IsOwner / IsServer 均为无效默认值！
            // 这里只能做纯粹的本地组件缓存和输入表实例化
            if (anim == null) anim = GetComponent<Animator>();
            if (controller == null) controller = GetComponent<CharacterController>();
            if (netAnim == null) netAnim = GetComponent<NetworkAnimator>();
            if (movement == null) movement = GetComponent<NetPlayerMovement>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<NetPlayerCamera>();
            if (interactor == null) interactor = GetComponent<NetPlayerInteractor>();
            if (inputEvent == null) inputEvent = GetComponent<NetPlayerInputEvent>();
            if (bag == null) bag = GetComponent<NetPlayerBag>();
            if(animEvent == null) animEvent = GetComponent<NetPlayerAnimEvent>();

            // 防御性初始化：确保手部箱子模型默认隐藏
            if (carryBoxVisual != null) carryBoxVisual.SetActive(false);

            // 提前在 Awake 实例化（先不 Enable），保证其他子组件在 OnNetworkSpawn 订阅事件时绝不为 null
            InputActions = new InputSystemAutoGenerate();
        }

        // 【联机改动点 7】OnNetworkSpawn 取代单机版的 Start() 作为网络初始化入口
        // 只有走到这里，NGO 才完成了网络 ID 分配和所有权(Ownership)绑定，IsOwner / IsServer 才真正有效
        public override void OnNetworkSpawn()
        {
            // 将当前生成的玩家注册进全局在线字典（Key 为 NGO 分配的唯一 OwnerClientId）
            OnlinePlayers[OwnerClientId] = this;

            if (IsOwner)
            {
                // 分支 A：这是“本机玩家自己操控”的角色
                Local = this;
                InputActions.Player.Enable(); // 仅本机玩家启用输入表
                SetLocalComponents(true);
                SetLocalHeadShadowsOnly(true); // 本机：隐藏头部模型，仅保留阴影
            }
            else
            {
                // 分支 B：这是“其他玩家在本机上的远程镜像 (Proxy)”
                // 必须关闭它的输入、移动脚本和虚拟相机，否则队友加入时会抢占你的屏幕视角并响应你的按键
                SetLocalComponents(false);
                SetLocalHeadShadowsOnly(false); // 远程镜像：正常显示头部与阴影

                // 【联机改动点 8：极高频面试考点】远程镜像必须强制关闭 RootMotion！
                // 原因：NetworkAnimator 会驱动远程角色播放走路动画，如果开启 RootMotion，动画位移会和
                // NetworkTransform 同步过来的网络坐标发生冲突，导致远程角色原地鬼畜抖动
                if (anim != null) anim.applyRootMotion = false;
            }

            // 订阅通用占用槽位变更，并立即执行一次对齐（确保中途加入的新客户端也能立刻同步队友的举箱子/躲藏表现）
            Occupation.OnValueChanged += OnOccupationChanged;
            ResolveOccupation(Occupation.Value);

            // 必须放在 OnNetworkSpawn 最后一行，确保所有组件与网络状态就绪后再通知 Canvas 绑定 HUD
            if (IsOwner)
            {
                OnLocalPlayerSpawned?.Invoke(this);
            }
        }

        // 【联机改动点 9】网络销毁回调（玩家断线或退出房间时触发），用于清理静态引用、输入开关与占用物善后
        public override void OnNetworkDespawn()
        {
            if (IsOwner)
            {
                // 先通知所有 HUD 解绑事件并清空画面，再禁用输入表，防止幽灵回调
                OnLocalPlayerDespawned?.Invoke(this);
                InputActions?.Player.Disable();
            }

            // 【重要顺序】先在 Server 端释放当前占用的场景物（掉箱子、释柜坑、复位陷阱一网打尽），再从在线表移除自身
            if (IsServer && CurrentOccupiable != null)
            {
                CurrentOccupiable.ServerForceRelease(this);
            }

            Occupation.OnValueChanged -= OnOccupationChanged;
            CurrentOccupiable = null;

            OnlinePlayers.Remove(OwnerClientId);
            if (IsOwner && Local == this) Local = null;
        }

        // 【新增】必须重写 OnDestroy 释放 New Input System 底层原生内存
        public override void OnDestroy()
        {
            base.OnDestroy();
            InputActions?.Dispose();
        }

        /// <summary>
        /// 控制头部是否仅投射阴影（后续切第三人称被抓相机时可传 false 恢复显示头部）
        /// </summary>
        public void SetLocalHeadShadowsOnly(bool shadowsOnly)
        {
            if (headRenderer == null) return;

            headRenderer.shadowCastingMode = shadowsOnly
                ? ShadowCastingMode.ShadowsOnly
                : ShadowCastingMode.On;
        }

        /// <summary>
        /// 控制手里举着的箱子视觉模型显隐（由 NetBox.OnClientBound / OnClientUnbound 在全端调用）
        /// </summary>
        public void SetCarryBoxVisible(bool visible)
        {
            if (carryBoxVisual != null)
                carryBoxVisual.SetActive(visible);
        }

        /// <summary>
        /// 【Server 权威统一绑定入口】将玩家绑定到任意 INetOccupiable，或传 null 解除占用
        /// </summary>
        /// <param name="target">目标场景物体（必须继承 NetworkBehaviour 且实现 INetOccupiable）</param>
        /// <param name="forceOverride">
        /// 是否允许高优先级状态强制顶替当前占用：
        ///   - false：普通交互（捡箱子 / 进柜子），玩家已被占用时直接拒绝
        ///   - true：突发控制（例如抱着箱子踩到捕熊夹），自动先触发旧物体的 ServerForceRelease 原地掉箱子，再锁进陷阱
        /// </param>
        public bool ServerSetOccupation(NetworkBehaviour target, bool forceOverride = false)
        {
            if (!IsServer) return false;

            if (target == null)
            {
                Occupation.Value = NetOccupationData.None;
                return true;
            }

            if (target is not INetOccupiable next) return false;
            if (IsOccupied && !forceOverride) return false;

            if (IsOccupied && forceOverride)
            {
                CurrentOccupiable?.ServerForceRelease(this);
            }

            // 整体赋新 struct 值，触发 NGO 脏检查并向全房间原子同步
            Occupation.Value = new NetOccupationData
            {
                IsOccupied = true,
                StateType = next.OccupyStateType,
                TargetRef = new NetworkObjectReference(target.NetworkObject)
            };
            return true;
        }

        private void OnOccupationChanged(NetOccupationData prev, NetOccupationData next)
        {
            ResolveOccupation(next);
        }

        private void ResolveOccupation(NetOccupationData data)
        {
            // 1. 先让旧占用物在本地执行解绑表现（如隐藏手部箱子视觉模型）
            CurrentOccupiable?.OnClientUnbound(this);

            // 2. 通过 NetworkObjectReference 在本地 SpawnManager 字典中 O(1) 找回新占用物
            INetOccupiable next = null;
            if (data.IsOccupied && data.TargetRef.TryGet(out NetworkObject netObj))
            {
                next = netObj.GetComponent<INetOccupiable>();
            }

            CurrentOccupiable = next;

            // 3. 记录历史缓存并触发新占用物的全端绑定表现
            if (CurrentOccupiable != null)
            {
                LastOccupiable = CurrentOccupiable;
                CurrentOccupiable.OnClientBound(this);
            }
        }

        private void SetLocalComponents(bool isLocal)
        {
            if (movement != null) movement.enabled = isLocal;
            if (playerCamera != null) playerCamera.enabled = isLocal;
            if (interactor != null) interactor.enabled = isLocal;
            if (inputEvent != null) inputEvent.enabled = isLocal;
            // 【重要】严禁在此禁用 animEvent！远程镜像需要靠 NetPlayerAnimEvent 同步响应柜门开合与 3D 音效，
            // Owner 专属逻辑（如 isAniming、切跟随相机）已在 NetPlayerAnimEvent 内部用 IsOwner 严格隔离
        }

        // 供后续 Host 端 AI 攻击或陷阱结算调用的死亡接口
        public void ServerKill()
        {
            // 【联机改动点 10】写权限为 Server 的网络变量，修改前必须校验 IsServer，否则客户端调用会直接抛异常
            if (!IsServer || IsDeath.Value) return;

            // 若死前被任意场景物占用（抱箱子、躲柜子、踩捕熊夹），通过多态协议一键善后并清空槽位
            if (CurrentOccupiable != null)
            {
                CurrentOccupiable.ServerForceRelease(this);
                ServerSetOccupation(null);
            }

            IsDeath.Value = true;
        }
    }
}