using System.Collections;
using Unity.Netcode;
using UnityEngine;
using ns; // 复用单机 HideoutType、PlayerStateType 与 SoundManager

namespace ns.Net
{
    /// <summary>
    /// 服务端权威藏身点（整合单机 Hideout / Cabinet / Desk，同时实现 INetInteractable 与 INetHideoutOccupiable）
    ///
    /// 【网络组件配置铁律】
    ///   - 必须挂载：NetworkObject（赋予全网唯一 NetworkObjectId，供 NetworkObjectReference 跨端寻址）
    ///   - 严禁挂载：NetworkTransform（柜子与桌子是静态场景物体，柜门开合由全端动画事件本地驱动，挂 NetworkTransform 会浪费同步带宽）
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class NetHideout : NetworkBehaviour, INetInteractable, INetHideoutOccupiable
    {
        // 哨兵值：Host 的 ClientId 为 0，用 ulong.MaxValue 表示“当前无人躲藏”
        private const ulong EmptyId = ulong.MaxValue;

        [Header("Hideout Config")]
        public HideoutType hideoutType = HideoutType.Cabinet;
        public bool requireTriggerZone = true; // 勾选则与单机一致，需站在门口触发区内才能进入，保证 Root Motion 对齐
        public float interactCooldown = 0.8f;  // 服务端防连点与防重叠冷却（避免前一人刚按退出、后一人立刻抢进导致穿模）

        [Header("Cabinet Door (仅 Cabinet 类型需要配置)")]
        public Transform leftDoor;
        public Transform rightDoor;
        public float openAngle = 90f;
        public float openTime = 0.5f;

        /// <summary>
        /// 当前躲在里面的玩家 ClientId（Server 权威，全员可读）
        /// 作用：在服务端形成互斥锁，彻底杜绝两名玩家在同一帧按 E 挤进同一个柜子
        /// </summary>
        public NetworkVariable<ulong> occupantClientId = new(
            EmptyId,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// 预留给后续 Host 端 AI 搜柜/抓人状态的锁定标志（Server 权威）
        /// </summary>
        public NetworkVariable<bool> isAIInteract = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public bool IsOccupied => occupantClientId.Value != EmptyId;

        // ============================================================
        // INetOccupiable & INetHideoutOccupiable 协议属性实现
        // ============================================================

        public HideoutType HideoutType => hideoutType;

        // 绑定成功后驱动 NetPlayerFSM 自动进入躲藏状态
        public PlayerStateType OccupyStateType => PlayerStateType.Hide;

        // 躲藏期间锁死移动、身体旋转与主相机俯仰
        public bool BlocksMovement => true;

        // 躲藏期间禁止向外界物体发射交互射线（避免隔着柜门捡东西或开其他门）
        public bool BlocksWorldInteract => true;

        // 【联机多人生存细节】仅追踪“本机玩家自己 (IsOwner)”是否在触发区内
        // 单机版用共享的 hideoutInfo.isInside，多人下只要队友走进又走出触发区就会把你的状态覆盖成 false
        private bool isLocalPlayerInTrigger;
        private Quaternion initLeftRot;
        private Quaternion initRightRot;
        private Coroutine doorCoroutine;
        private float serverBusyUntilTime;

        private void Awake()
        {
            if (leftDoor != null) initLeftRot = leftDoor.localRotation;
            if (rightDoor != null) initRightRot = rightDoor.localRotation;
        }

        public override void OnNetworkDespawn()
        {
            // 防御性清理：若藏身点本身在运行时被销毁，确保内部玩家不会永久卡死在躲藏态
            if (IsServer && IsOccupied &&
                NetPlayerCore.OnlinePlayers.TryGetValue(occupantClientId.Value, out NetPlayerCore player) &&
                player != null && ReferenceEquals(player.CurrentOccupiable, this))
            {
                player.ServerSetOccupation(null);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            NetPlayerCore player = other.GetComponentInParent<NetPlayerCore>();
            if (player != null && player.IsOwner)
                isLocalPlayerInTrigger = true;
        }

        private void OnTriggerExit(Collider other)
        {
            NetPlayerCore player = other.GetComponentInParent<NetPlayerCore>();
            if (player != null && player.IsOwner)
                isLocalPlayerInTrigger = false;
        }

        // ============================================================
        // 阶段 1：客户端公开入口（进入 / 退出，均为纯意图发起）
        // ============================================================

        /// <summary>
        /// 准星射线命中时尝试进入藏身点（实现 INetInteractable）
        /// </summary>
        public void TryInteract(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return;
            if (isAIInteract.Value || IsOccupied) return;
            if (requireTriggerZone && !isLocalPlayerInTrigger) return;
            if (player.IsDeath.Value || player.IsOccupied) return;

            RequestEnterHideoutRpc();
        }

        /// <summary>
        /// 躲藏中再次按下交互键(E)时拦截输入并申请退出（重写 INetOccupiable 默认方法）
        /// 【注意】退出时不再校验 isLocalPlayerInTrigger，因为角色进柜后可能已离开门口触发区
        /// </summary>
        public bool TryHandleInteractInput(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return false;
            if (isAIInteract.Value || player.IsDeath.Value) return true; // 消费掉按键防止穿透触发其他交互
            if (occupantClientId.Value != NetworkManager.LocalClientId) return false;

            RequestExitHideoutRpc();
            return true;
        }

        // ============================================================
        // 阶段 2：服务端权威裁决
        // ============================================================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestEnterHideoutRpc(RpcParams rpcParams = default)
        {
            if (isAIInteract.Value || IsOccupied) return;
            if (Time.time < serverBusyUntilTime) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null)
                return;

            // 服务端防作弊校验：存活、未被其他物体占用、且在统一交互距离范围内
            if (player.IsDeath.Value || player.IsOccupied) return;
            float maxDist = (player.interactor != null ? player.interactor.interactDistance : 3f) + 1f;
            if (Vector3.Distance(player.transform.position, transform.position) > maxDist)
                return;

            // 原子双向绑定：先写入玩家单槽位，再锁定藏身点占用者
            if (!player.ServerSetOccupation(this)) return;

            serverBusyUntilTime = Time.time + interactCooldown;
            occupantClientId.Value = senderId;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestExitHideoutRpc(RpcParams rpcParams = default)
        {
            if (isAIInteract.Value) return;
            if (Time.time < serverBusyUntilTime) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (occupantClientId.Value != senderId) return;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null)
                return;

            if (player.IsDeath.Value) return;

            serverBusyUntilTime = Time.time + interactCooldown;

            // 解除双向绑定：随后全端 FSM 退出 HideState，出柜动画通过 player.LastOccupiable 驱动柜门开合
            occupantClientId.Value = EmptyId;
            player.ServerSetOccupation(null);
        }

        /// <summary>
        /// 【Server 权威善后钩子】实现 INetOccupiable
        /// 触发时机：玩家在柜中突然断线（OnNetworkDespawn）或被怪物在柜内击杀（ServerKill）
        /// 【防递归契约】只释放柜子自身的占坑锁，不反向调用 player.ServerSetOccupation(null)
        /// </summary>
        public void ServerForceRelease(NetPlayerCore player)
        {
            if (!IsServer || player == null) return;
            if (occupantClientId.Value == player.OwnerClientId)
                occupantClientId.Value = EmptyId;
        }

        // ============================================================
        // 阶段 3：全端表现钩子与柜门关键帧同步
        // ============================================================

        public void OnClientBound(NetPlayerCore player)
        {
            // 进入躲藏的动画、Root Motion 与跟随相机切换由 NetPlayerHideState 与 NetPlayerAnimEvent 协同驱动
        }

        public void OnClientUnbound(NetPlayerCore player)
        {
            // 退出躲藏的动画与切回主相机由 NetPlayerHideState.ExitState 与 NetPlayerAnimEvent.CancelHide 驱动
        }

        /// <summary>
        /// 打开柜门（由 NetPlayerAnimEvent.OpenCabinetDoor 在全房间随动画关键帧同步触发，无需额外 RPC）
        /// </summary>
        public void OpenDoor()
        {
            if (hideoutType != HideoutType.Cabinet || leftDoor == null || rightDoor == null) return;
            StartDoorLerp(true);
        }

        /// <summary>
        /// 关闭柜门（由 NetPlayerAnimEvent.CloseCabinetDoor 在全房间随动画关键帧同步触发）
        /// </summary>
        public void CloseDoor()
        {
            if (hideoutType != HideoutType.Cabinet || leftDoor == null || rightDoor == null) return;
            StartDoorLerp(false);
        }

        private void StartDoorLerp(bool isOpen)
        {
            if (doorCoroutine != null) StopCoroutine(doorCoroutine);
            doorCoroutine = StartCoroutine(DoorControlRoutine(openTime, isOpen));
        }

        private IEnumerator DoorControlRoutine(float controlTime, bool isOpen)
        {
            AK.Wwise.Event soundEvent = isOpen
                ? SoundManager.Instance?.cabinetOpen
                : SoundManager.Instance?.cabinetClose;
            soundEvent?.Post(gameObject);

            // 【优化】始终以初始局部旋转 initLeftRot / initRightRot 为基准计算目标角度
            // 相比单机版基于当前旋转累加 deltaAngle，这样即使动画中途被打断重新开合，柜门角度也绝不会永久偏移
            Quaternion startLeft = leftDoor.localRotation;
            Quaternion startRight = rightDoor.localRotation;
            Quaternion targetLeft = isOpen ? initLeftRot * Quaternion.Euler(0f, 0f, -openAngle) : initLeftRot;
            Quaternion targetRight = isOpen ? initRightRot * Quaternion.Euler(0f, 0f, -openAngle) : initRightRot;

            float timer = 0f;
            while (timer < controlTime)
            {
                timer += Time.deltaTime;
                float progress = Mathf.Clamp01(timer / controlTime);
                leftDoor.localRotation = Quaternion.Lerp(startLeft, targetLeft, progress);
                rightDoor.localRotation = Quaternion.Lerp(startRight, targetRight, progress);
                yield return null;
            }

            leftDoor.localRotation = targetLeft;
            rightDoor.localRotation = targetRight;
            doorCoroutine = null;
        }
    }
}