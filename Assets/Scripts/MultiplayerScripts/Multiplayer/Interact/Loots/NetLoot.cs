using System.Collections;
using Unity.Netcode;
using UnityEngine;
using ns; // 复用单机 ItemSO 与 MaterialEmission

namespace ns.Net
{
    /// <summary>
    /// 联机战利品基类（替代单机 Loot.cs）
    /// 【组件配置】挂载 NetworkObject + Collider(Interactable Tag) + NetLoot，无需挂 NetworkTransform
    /// 【设计亮点】
    ///   1. Server 权威入包：彻底防止多人同帧抢同一个道具刷物品
    ///   2. 视觉延迟隐藏：碰撞体立刻失效，模型网格等到拾取动画手摸到的那一帧（PickUpLoot 事件）再隐藏，兼顾手感与 NGO 安全
    ///   3. 双钩子扩展：子类按职责重写 OnServerPickedUp（世界机关/刷怪）与 OnClientPickedUp（个人教学提示）
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class NetLoot : NetworkBehaviour, INetInteractable
    {
        [Header("Loot Config (对齐单机 Loot)")]
        public ItemSO itemSO;
        public int pickUpQuantity = 1;
        [HideInInspector]
        public float ikFadeOutTime = 0.2f;

       

        [Header("Authority State")]
        /// <summary>是否已被拾取（Server 权威写入，保证全房间与中途加入客户端自动同步）</summary>
        public NetworkVariable<bool> isCollected = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        private Collider[] colliders;
        private Renderer[] renderers;
        private NetMaterialEmission materialEmission;
        private Coroutine fallbackHideCoroutine;
        private bool isVisualHidden;

        protected virtual void Awake()
        {
            colliders = GetComponentsInChildren<Collider>(true);
            renderers = GetComponentsInChildren<Renderer>(true);
            materialEmission = GetComponent<NetMaterialEmission>();
        }

        public override void OnNetworkSpawn()
        {
            isCollected.OnValueChanged += OnCollectedStateChanged;

            // 中途加入（Late-Join）对齐：若进房时该道具已被捡走，立即隐藏碰撞与模型
            if (isCollected.Value)
            {
                DisableInteractionImmediate();
                HideVisuals();
            }
        }

        public override void OnNetworkDespawn()
        {
            isCollected.OnValueChanged -= OnCollectedStateChanged;
            StopFallbackHide();
        }

        // ============================================================
        // 阶段 1：Owner 本地交互入口（对应单机 TryInteract）
        // 【需核对接口签名】若你的 INetInteractable 方法名或参数不同，对齐下面方法签名即可
        // ============================================================

        public void TryInteract(NetPlayerCore player)
        {
            if (player == null || !player.IsOwner) return;
            if (isCollected.Value || itemSO == null) return;

            // 本地快速预检：如果本机背包已经满了，直接提示且省去一次无意义的 RPC
            if (player.bag != null && !player.bag.CanAddItem(itemSO, pickUpQuantity))
            {
                player.bag.NotifyLocalBagFull();
                return;
            }

            RequestPickUpRpc();
        }

        // ============================================================
        // 阶段 2：Server 权威裁决与入包（防多人同时拾取刷物品）
        // ============================================================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestPickUpRpc(RpcParams rpcParams = default)
        {
            if (isCollected.Value || itemSO == null) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore picker) || picker == null)
                return;

            // 防作弊与状态兜底：死亡、被占用或无背包组件时拒绝拾取
            if (picker.IsDeath.Value || picker.IsWorldInteractBlocked || picker.bag == null)
                return;

            // 服务端权威写入个人背包（底层 NetworkList 自动只同步给 picker 本人）
            if (!picker.bag.ServerAddItem(itemSO, pickUpQuantity))
            {
                return;
            }

            // 锁定为已拾取，彻底堵死第二名玩家的同帧请求
            isCollected.Value = true;

            // 触发子类服务端世界逻辑（如保险丝触发断电、关门、刷怪）
            OnServerPickedUp(picker);

            // 广播给全房间：同步该玩家的拾取动作、IK 权重，并等待动画事件隐藏模型
            NotifyPickUpApprovedClientRpc(senderId);
        }

        // ============================================================
        // 阶段 3：全端表现同步（碰撞关闭 + 拾取动画/IK + 延迟隐藏模型）
        // ============================================================

        private void OnCollectedStateChanged(bool previousValue, bool collected)
        {
            if (!collected) return;

            // 1. 立即关闭碰撞体与闪烁，防止其他人继续瞄准或触发准星高亮
            DisableInteractionImmediate();

            // 2. 兜底协程：正常情况由动画事件 PickUpLoot() 提前隐藏模型；
            //    若拾取途中玩家突然踩陷阱/死亡/断线导致动画中断，1.5 秒后强制隐藏，绝不留在地上穿帮
            if (!isVisualHidden)
            {
                StopFallbackHide();
                fallbackHideCoroutine = StartCoroutine(FallbackHideVisualsRoutine(1.5f));
            }
        }

        [Rpc(SendTo.Everyone)]
        private void NotifyPickUpApprovedClientRpc(ulong pickerClientId)
        {
            DisableInteractionImmediate();

            bool hasPicker = NetPlayerCore.OnlinePlayers.TryGetValue(pickerClientId, out NetPlayerCore picker) && picker != null;
            if (hasPicker)
            {
                // 全端绑定当前拾取物并抬起右手 IK，确保队友也能看到完整的伸手动作与 3D 拾取音效
                picker.animEvent?.BeginPickUpLoot(this);

                // 仅 Owner 触发 NetworkAnimator.SetTrigger（Owner 权威自动同步给全房间播放动画）
                if (picker.IsOwner && picker.netAnim != null)
                {
                    picker.netAnim.SetTrigger(picker.animPara.pickUpAnim);
                }

                OnClientPickedUp(picker, picker.IsOwner);
            }
            else
            {
                // 极端情况：RPC 到达时拾取者刚好掉线，直接隐藏模型
                HideVisuals();
            }
        }

        

        /// <summary>
        /// 由 NetPlayerAnimEvent.PickUpLoot() 动画事件调用：在手抓取的精确帧隐藏模型网格
        /// 【网络知识】禁用 Renderer 而不是 SetActive(false)，避免破坏 NGO 对 NetworkObject 激活状态的追踪
        /// </summary>
        public void HideVisuals()
        {
            if (isVisualHidden) return;
            isVisualHidden = true;
            StopFallbackHide();

            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].enabled = false;
            }
        }

        private void DisableInteractionImmediate()
        {
            if (colliders != null)
            {
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i] != null) colliders[i].enabled = false;
                }
            }

            if (materialEmission != null)
            {
                materialEmission.enabled = false;
            }
        }

        private IEnumerator FallbackHideVisualsRoutine(float delay)
        {
            yield return new WaitForSeconds(delay);
            HideVisuals();
        }

        private void StopFallbackHide()
        {
            if (fallbackHideCoroutine != null)
            {
                StopCoroutine(fallbackHideCoroutine);
                fallbackHideCoroutine = null;
            }
        }

        // ============================================================
        // 阶段 4：供子类重写的联机扩展钩子（取代单机版的单一 AfterMethod）
        // ============================================================

        /// <summary>仅在 Server 执行：用于世界级联动（如 LootFusil 断电、关门、刷怪）</summary>
        protected virtual void OnServerPickedUp(NetPlayerCore picker) { }

        /// <summary>在全端执行：用 isLocalPicker 区分“仅拾取者看到的教学提示”和“全端视觉/音效反馈”</summary>
        protected virtual void OnClientPickedUp(NetPlayerCore picker, bool isLocalPicker) { }

       
    }
}