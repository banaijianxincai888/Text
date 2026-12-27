using ns; // 复用单机 SoundManager 与 PlayerStateType
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using WebSocketSharp;

namespace ns.Net
{
    /// <summary>
    /// 联机玩家动画事件接收器（替代单机 PlayerAnimEvent，必须挂在与 Animator 相同的节点上）
    ///
    /// 【网络同步核心原理：零冗余 RPC 的帧级同步】
    ///   1. 玩家根节点挂载了 NetworkAnimator，当本机(Owner)播放躲藏/出柜动画时，远程代理(Proxy)也会在本地同步播放同一段动画。
    ///   2. 动画播放到关键帧时，Unity 会在【所有客户端】的 Animator 节点上触发本脚本的同名事件方法：
    ///      - 本机控制类事件（锁定输入 isAniming、切换 FollowCamera）：必须加 if (!IsOwner) return 隔离，否则队友躲柜子会锁死你的操作或抢走你的屏幕视角。
    ///      - 世界视听类事件（推开/关闭柜门、播放衣物音效）：全端放行执行，让所有玩家看到柜门与角色手部动作帧级对齐，省去额外开关门 RPC。
    ///   3. 因此，NetPlayerCore.SetLocalComponents 中【绝不能禁用】本组件！
    /// </summary>
    public class NetPlayerAnimEvent : NetworkBehaviour
    {
        public NetPlayerCore core;

        // 【改动点 2】类中新增字段（在 NetPlayer 预制体上把右手 TwoBoneIKConstraint 拖进 lootRightRig）：
        [Header("Loot PickUp IK")]
        public TwoBoneIKConstraint lootRightRig;

        private NetLoot currentLoot;
        private float currentIkFadeOutTime = 0.2f;
        private Coroutine ikFadeCoroutine;

        private void Awake()
        {
            if (core == null) core = GetComponent<NetPlayerCore>();
        }

        // ============================================================
        // 1. Owner 专属本地控制事件（严格隔离，仅本机玩家生效）
        // ============================================================

        public void EnterAnim()
        {
            if (!IsOwner || core == null) return;
            core.isAniming = true;
        }

        public void ExitAnim()
        {
            if (!IsOwner || core == null) return;
            core.isAniming = false;
        }

        /// <summary>
        /// 进柜/出柜动画过渡期开始帧事件：锁定输入并切入跟随虚拟相机
        /// </summary>
        public void ActiveHide()
        {
            EnterAnim();
            ActiveCameraFollow();
        }

        /// <summary>
        /// 出柜动画结束帧事件：解除输入锁定并切回第一人称主虚拟相机
        /// </summary>
        public void CancelHide()
        {
            ExitAnim();
            CancelCameraFollow();
        }

        public void ActiveCameraFollow()
        {
            if (!IsOwner || core == null) return;
            core.playerCamera?.ControlFollowCamera(true);
        }

        public void CancelCameraFollow()
        {
          
            if (!IsOwner || core == null) return;

            // 防御守卫：若玩家仍处于躲藏或死亡状态，禁止提前切回基础相机
            if (core.IsOccupiedBy(PlayerStateType.Hide) || core.IsDeath.Value) return;

            core.playerCamera?.ControlFollowCamera(false);
        }

        // 预留：后续接入联机 AI 抓人动画时可直接复用同名事件
        public void ActiveCaught()
        {
            EnterAnim();
            ActiveCameraFollow();
        }

        public void ExitCaught()
        {
            ExitAnim();
            CancelCameraFollow();
            if (core != null && core.IsOwner && core.anim != null)
                core.anim.SetBool(core.animPara.isCaught, false);
        }

        // ============================================================
        // 2. 全端世界表现事件（Owner 与 远程代理 Proxy 同步触发）
        // ============================================================

        /// <summary>
        /// 推开柜门关键帧事件
        /// 【关键细节】出柜时 Server 会先清空 CurrentOccupiable，随后出柜动画播到一半才触发本事件，
        ///            因此通过 (CurrentOccupiable ?? LastOccupiable) 自动回退找回刚离开的柜子，避免空引用。
        /// </summary>
        public void OpenCabinetDoor()
        {
            if (core != null && (core.CurrentOccupiable ?? core.LastOccupiable) is INetHideoutOccupiable hideout)
            {
                hideout.OpenDoor();
            }
        }

        /// <summary>
        /// 关上柜门关键帧事件
        /// </summary>
        public void CloseCabinetDoor()
        {
            if (core != null && (core.CurrentOccupiable ?? core.LastOccupiable) is INetHideoutOccupiable hideout)
            {
                hideout.CloseDoor();
            }
        }

        /// <summary>
        /// 进出藏身点衣物摩擦音效（3D 空间音效，发声源为当前角色 gameObject）
        /// </summary>
        public void HideInSound()
        {
            SoundManager.Instance?.cloth?.Post(gameObject);
        }

        // ============================================================
        // 3. 兼容兜底空实现（防止复用单机其他动画剪辑时 Console 刷出 "has no receiver" 警告）
        // ============================================================

        public void WalkSound() { }
        public void RunSound() { }
        public void FallDownSound() { }
        public void FallUpSound() { }
        /// <summary>
        /// 动画事件（对齐单机 PlayerAnimEvent.PickUpLoot）：在手摸到战利品的那一帧播 3D 音效并隐藏地面模型
        /// </summary>
        public void PickUpLoot()
        {
            if (currentLoot == null) return;

            // 3D 音效挂在玩家身上播放，全房间附近玩家均可按距离听到
            currentLoot.itemSO?.pickUpSound?.Post(gameObject);
            currentLoot.HideVisuals();
            currentLoot = null;
        }

        /// <summary>
        /// 动画事件（对齐单机 PlayerAnimEvent.CancelRigIK）：平滑将右手 IK 权重归零
        /// </summary>
        public void CancelRigIK()
        {
            if (lootRightRig == null) return;

            if (ikFadeCoroutine != null) StopCoroutine(ikFadeCoroutine);
            ikFadeCoroutine = StartCoroutine(SmoothCancelLootRigIK());
        }

        private IEnumerator SmoothCancelLootRigIK()
        {
            float duration = Mathf.Max(0.01f, currentIkFadeOutTime);
            float elapsed = 0f;
            float startWeight = lootRightRig.weight;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                lootRightRig.weight = Mathf.Lerp(startWeight, 0f, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }

            lootRightRig.weight = 0f;
            ikFadeCoroutine = null;
        }

        // 【改动点 3】供 NetLoot.NotifyPickUpApprovedClientRpc 调用的绑定入口
        public void BeginPickUpLoot(NetLoot loot)
        {
            if (loot == null) return;

            currentLoot = loot;
            currentIkFadeOutTime = loot.ikFadeOutTime;

            //  【核心改动】只有本机 Owner 才开启右手 IK 权重，其他客户端直接跳过（只播纯动画）
            if (core == null || !core.IsOwner || lootRightRig == null) return;

            if (ikFadeCoroutine != null)
            {
                StopCoroutine(ikFadeCoroutine);
                ikFadeCoroutine = null;
            }

            lootRightRig.weight = 0.7f;
        }


    }
}