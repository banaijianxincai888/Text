using System.Collections;
using Unity.Netcode;
using UnityEngine;
using ns;

namespace ns.Net
{
    /// <summary>
    /// 服务端权威藏身点抽象基类（不可直接挂载，请挂载子类 NetDeskHideout / NetCabinetHideout）
    /// 只负责：网络占用互斥锁、进出裁决、AI 锁定与拉出指令分发
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public abstract class NetHideout : NetworkBehaviour, INetInteractable, INetHideoutOccupiable
    {
        protected const ulong EmptyId = ulong.MaxValue;

        [Header("Hideout Config")]
        public bool requireTriggerZone = true;
        public float interactCooldown = 0.8f;
        [Tooltip("AI 搜查/抓人时的标准站位与朝向点（Z 轴指向藏身点内部）")]
        public Transform aiSearchPoint;

        [Header("AI Catch Pull-Out")]
        public float catchHitBackDistance = 2f;
        public float catchHitBackTime = 0.5f;

        public NetworkVariable<ulong> occupantClientId = new(
            EmptyId,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public NetworkVariable<bool> isAIInteract = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        public bool IsOccupied => occupantClientId.Value != EmptyId;

        // ===== 子类必须实现的多态差异 =====
        public abstract HideoutType HideoutType { get; }
        public abstract string GetHideAnimPara(AnimPara animPara);
        public abstract string GetEnemySearchAnimPara(ZombieAnimPara animPara);
        protected abstract string GetFoundAnimPara(AnimPara animPara);

        // ===== 子类按需重写的扩展钩子 =====
        protected virtual bool HasDoor => false;
        public virtual void OpenDoor() { }
        public virtual void CloseDoor() { }
        public virtual void OnClientBound(NetPlayerCore player) { }
        public virtual void OnClientUnbound(NetPlayerCore player) { }
        protected virtual Vector3 GetPullOutOffset(NetPlayerCore local) => -local.transform.forward * catchHitBackDistance;

        // ===== INetOccupiable 通用协议 =====
        public PlayerStateType OccupyStateType => PlayerStateType.Hide;
        public bool BlocksMovement => true;
        public bool BlocksWorldInteract => true;

        private bool isLocalPlayerInTrigger;
        private float serverBusyUntilTime;
        private Coroutine serverCatchCoroutine;


        public override void OnNetworkDespawn()
        {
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
            if (player != null && player.IsOwner) isLocalPlayerInTrigger = true;
        }

        private void OnTriggerExit(Collider other)
        {
            NetPlayerCore player = other.GetComponentInParent<NetPlayerCore>();
            if (player != null && player.IsOwner) isLocalPlayerInTrigger = false;
        }

        // ===== 玩家进出意图与服务端裁决 =====

        public void TryInteract(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return;
            if (isAIInteract.Value || IsOccupied) return;
            if (requireTriggerZone && !isLocalPlayerInTrigger) return;
            if (player.IsDeath.Value || player.IsOccupied) return;

            RequestEnterHideoutRpc();
        }

        public bool TryHandleInteractInput(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return false;
            if (isAIInteract.Value || player.IsDeath.Value) return true;
            if (occupantClientId.Value != NetworkManager.LocalClientId) return false;

            RequestExitHideoutRpc();
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestEnterHideoutRpc(RpcParams rpcParams = default)
        {
            if (isAIInteract.Value || IsOccupied || Time.time < serverBusyUntilTime) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null) return;
            if (player.IsDeath.Value || player.IsOccupied) return;

            float maxDist = (player.interactor != null ? player.interactor.interactDistance : 3f) + 1f;
            if (Vector3.Distance(player.transform.position, transform.position) > maxDist) return;

            if (!player.ServerSetOccupation(this)) return;

            serverBusyUntilTime = Time.time + interactCooldown;
            occupantClientId.Value = senderId;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestExitHideoutRpc(RpcParams rpcParams = default)
        {
            if (isAIInteract.Value || Time.time < serverBusyUntilTime) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (occupantClientId.Value != senderId) return;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null) return;
            if (player.IsDeath.Value) return;

            serverBusyUntilTime = Time.time + interactCooldown;
            occupantClientId.Value = EmptyId;
            player.ServerSetOccupation(null);
        }

        public void ServerForceRelease(NetPlayerCore player)
        {
            if (!IsServer || player == null) return;
            if (occupantClientId.Value == player.OwnerClientId)
                occupantClientId.Value = EmptyId;
        }

        // ===== AI 开关门与拉出联动 =====

        public void ServerSetDoorOpenByAI(bool open)
        {
            // 无门藏身点（如桌子）直接短路，不发多余网络包
            if (IsServer && HasDoor)
                PlayDoorByAIRpc(open);
        }

        [Rpc(SendTo.Everyone)]
        private void PlayDoorByAIRpc(bool open)
        {
            if (open) OpenDoor();
            else CloseDoor();
        }

        public void ServerCatchOccupant(NetPlayerCore victim)
        {
            if (!IsServer || victim == null || !victim.IsSpawned || victim.IsDeath.Value) return;
            if (occupantClientId.Value != victim.OwnerClientId || serverCatchCoroutine != null) return;

            serverCatchCoroutine = StartCoroutine(ServerCatchRoutine(victim));
        }

        private IEnumerator ServerCatchRoutine(NetPlayerCore victim)
        {
            // 1. 先单播给受害者 Owner：置 isCaught = true（躲藏层瞬切 Empty）并起播被抓动画
            PlayCaughtAnimRpc(RpcTarget.Single(victim.OwnerClientId, RpcTargetUse.Temp));

            // 2. 错开 0.15s 再释放占用，确保 isCaught = true 先于 ExitState 里的 hide = false 到达
            yield return new WaitForSeconds(0.15f);

            if (victim != null && victim.IsSpawned)
            {
                if (occupantClientId.Value == victim.OwnerClientId)
                    occupantClientId.Value = EmptyId;

                if (ReferenceEquals(victim.CurrentOccupiable, this))
                    victim.ServerSetOccupation(null);
            }

            serverCatchCoroutine = null;
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void PlayCaughtAnimRpc(RpcParams rpcParams = default)
        {
            NetPlayerCore local = NetPlayerCore.Local;
            if (local == null || !local.IsOwner || local.IsDeath.Value || local.netAnim == null) return;

            // 保持输入锁定与 RootMotion，直到 5.37s 被抓动画结束事件释放
            local.isAniming = true;
            local.anim.SetBool(local.animPara.isCaught, true);

            string foundPara = GetFoundAnimPara(local.animPara);
            if (!string.IsNullOrEmpty(foundPara))
                local.netAnim.SetTrigger(foundPara);
        }
    }
}