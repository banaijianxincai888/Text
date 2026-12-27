using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using ns; // 复用单机 PlayerStateType

namespace ns.Net
{
    /// <summary>
    /// 服务端权威可搬运箱子（同时实现 INetInteractable 射线交互 与 INetOccupiable 单槽位占用协议）
    ///
    /// 【网络同步双变量分工】
    ///   1. 本脚本的 carrierClientId（Server 权威）：管理“箱子 → 玩家”的归属锁，防双人同帧抢夺，并控制场景原箱子的渲染/碰撞显隐
    ///   2. 玩家的 core.Occupation（Server 权威）：管理“玩家 → 箱子”的绑定，驱动状态机进入 Lift 并控制玩家手部视觉模型显隐
    ///
    /// 【注意事项】搬起时严禁对 NetworkObject 调用 gameObject.SetActive(false)，必须改为开关 Renderer 与 Collider
    /// </summary>
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform))]
    public class NetBox : NetworkBehaviour, INetInteractable, INetOccupiable
    {
        // 哨兵值：Host 的 ClientId 永远是 0，ulong 不能为 null/-1，故用 ulong.MaxValue 表达“在地上无人搬运”
        private const ulong EmptyId = ulong.MaxValue;

        [Header("Visuals")]
        public PlayerMountType carryMount = PlayerMountType.CarryBox;

        /// <summary>
        /// 当前搬运该箱子的玩家 ClientId（Server 权威，全员可读）
        /// </summary>
        public NetworkVariable<ulong> carrierClientId = new(
            EmptyId,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public bool IsCarried => carrierClientId.Value != EmptyId;

        // ============================================================
        // INetOccupiable 协议属性配置
        // ============================================================

        // 绑定成功后驱动 NetPlayerFSM 自动切入举箱子状态
        public PlayerStateType OccupyStateType => PlayerStateType.Lift;

        // 搬运箱子时允许正常行走和转身
        public bool BlocksMovement => false;

        // 搬运箱子时是否禁止对其他物体发射交互射线（默认 false 允许开门；若设计为“手没空不能开门”改为 true 即可）
        public bool BlocksWorldInteract => true;

        private NetworkTransform netTransform;
        private Renderer[] renderers;
        private Collider[] colliders;

        private void Awake()
        {
            netTransform = GetComponent<NetworkTransform>();
            renderers = GetComponentsInChildren<Renderer>(true);
            colliders = GetComponentsInChildren<Collider>(true);
        }

        public override void OnNetworkSpawn()
        {
            carrierClientId.OnValueChanged += OnCarrierChanged;

            // 中途加入对齐：若箱子已经被队友抱在手里，新客户端进房直接隐藏场景中的原箱子
            SetWorldBoxVisible(!IsCarried);
        }

        public override void OnNetworkDespawn()
        {
            carrierClientId.OnValueChanged -= OnCarrierChanged;
        }

        // ============================================================
        // 阶段 1：客户端公开入口（举起 / 丢弃，均为纯意图发起）
        // ============================================================

        /// <summary>
        /// 尝试举起箱子（实现 INetInteractable，由 NetPlayerInteractor 射线命中后调用）
        /// </summary>
        public void TryInteract(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return;
            // 客户端前置拦截：死亡、已被其他物体占用（抱箱子/躲柜子/中陷阱）、或箱子已被别人拿走时直接忽略
            if (player.IsDeath.Value || player.IsOccupied || IsCarried) return;

            RequestPickUpRpc();
        }

        /// <summary>
        /// 响应丢弃按键（实现 INetOccupiable，由 NetPlayerInputEvent.OnDropBoxPerformed 多态调用）
        /// </summary>
        public bool TryHandleDropInput(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return false;
            if (player.IsDeath.Value || carrierClientId.Value != NetworkManager.LocalClientId) return false;

            // 从 NetPlayerCore 读取统一管理的落点挂点，未配置时回退到角色身前
            Transform dropTF = player.playerVisible != null ? player.playerVisible.DropPoint : player.transform;
            Vector3 dropPos = dropTF.position;
            Quaternion dropRot = dropTF != null ? dropTF.rotation : player.transform.rotation;

            RequestDropRpc(dropPos, dropRot);
            return true;
        }

        // ============================================================
        // 阶段 2：服务端权威裁决（RPC 全部 private 封装在 NetBox 内部）
        // ============================================================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestPickUpRpc(RpcParams rpcParams = default)
        {
            if (IsCarried) return;

            // 安全身份提取：永远从 RPC 底层上下文读取 SenderClientId，不信任客户端自报 ID
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null)
                return;

            // 服务端防作弊校验：存活、未被其他物体占用、且在玩家统一交互距离内（+1f 补偿网络延迟位移差）
            if (player.IsDeath.Value || player.IsOccupied) return;
            float maxInteractDist = (player.interactor != null ? player.interactor.interactDistance : 3f) + 1f;
            if (Vector3.Distance(player.transform.position, transform.position) > maxInteractDist)
                return;

            // 原子双向绑定：先尝试占用玩家单槽位（forceOverride = false），成功后锁死箱子归属
            if (!player.ServerSetOccupation(this)) return;
            carrierClientId.Value = senderId;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestDropRpc(Vector3 requestedPos, Quaternion requestedRot, RpcParams rpcParams = default)
        {
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (carrierClientId.Value != senderId) return;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null)
                return;

            // 坐标合法性保护：若客户端上报落点超距（防止穿墙丢物），钳制回角色身前安全坐标
            float maxDropDist = (player.interactor != null ? player.interactor.interactDistance : 3f) + 1f;
            Vector3 safePos = Vector3.Distance(player.transform.position, requestedPos) <= maxDropDist
                ? requestedPos
                : player.transform.position + player.transform.forward;

            // 【联机关键时序】先调用 Teleport 跳过插值瞬移归位，再解除归属与槽位，避免客户端看到箱子从旧点滑行飞来
            netTransform.Teleport(safePos, requestedRot, transform.localScale);
            carrierClientId.Value = EmptyId;
            player.ServerSetOccupation(null);
        }

        /// <summary>
        /// 【Server 权威善后钩子】实现 INetOccupiable
        /// 触发时机：玩家断线（OnNetworkDespawn）、死亡（ServerKill）、或抱着箱子踩到捕熊夹（forceOverride = true）
        /// 【防递归契约】此处只负责把箱子掉落在原地并重置 carrierClientId，严禁反向调用 player.ServerSetOccupation(null)
        /// </summary>
        public void ServerForceRelease(NetPlayerCore player)
        {
            if (!IsServer || player == null) return;
            if (carrierClientId.Value != player.OwnerClientId) return;

            Vector3 fallbackPos = player.transform.position + Vector3.up * 0.5f;
            netTransform.Teleport(fallbackPos, Quaternion.identity, transform.localScale);
            carrierClientId.Value = EmptyId;
        }

        // ============================================================
        // 阶段 3：全端本地表现（Owner + 远程代理 Proxy + 中途加入均自动执行）
        // ============================================================

        private void OnCarrierChanged(ulong prevId, ulong newId)
        {
            SetWorldBoxVisible(newId == EmptyId);
        }

        private void SetWorldBoxVisible(bool visible)
        {
            foreach (var r in renderers) if (r != null) r.enabled = visible;
            foreach (var c in colliders) if (c != null) c.enabled = visible;
        }

        /// <summary>
        /// 玩家成功绑定到此箱子时在全端触发：显现该角色手里的箱子视觉模型
        /// </summary>
        public void OnClientBound(NetPlayerCore player)
        {
            player.playerVisible?.SetMountActive(carryMount, true);
        }

        /// <summary>
        /// 玩家解除绑定时在全端触发：隐藏该角色手里的箱子视觉模型
        /// </summary>
        public void OnClientUnbound(NetPlayerCore player)
        {
            player.playerVisible?.SetMountActive(carryMount,false);
        }
    }
}