using System.Collections;
using Unity.Netcode;
using UnityEngine;
using ns; // 复用单机版 PlayerStateType 与 SoundManager

namespace ns.Net
{
    /// <summary>
    /// 服务端权威联机门（无自定义结构体版）
    /// 只需挂 NetworkObject，严禁挂 NetworkTransform（用状态+RPC驱动本地平滑旋转更省带宽且更顺滑）
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class NetDoor : NetworkBehaviour, INetInteractable
    {
        [Header("Initial Config")]
        [SerializeField] private bool startLocked = false;

        [Header("Door Motion (与单机 Door.cs 一致)")]
        public float doorInteractTime = 1.5f;
        public float doorBreakTime = 0.2f;
        public float openAngle = 90f;

        [Header("Direction Points (与单机一致)")]
        public Transform center;
        public Transform kickPointFront;
        public Transform kickPointBack;

        [Header("AI Detection")]
        [Tooltip("AI 正面朝向门的最大夹角（对齐单机 Door.cs 的 halfAngle）")]
        public float aiDetectHalfAngle = 30f;

        [Header("Shake Config (与单机一致)")]
        public float amplitude = 3f;
        public float frequency = 10f;
        public int shakeTimes = 3;

        // ============================================================
        // 【核心：直接用公开基础类型 NetworkVariable，不用自定义结构体】
        // ============================================================

        /// <summary>
        /// 门当前的开关与方向状态（Server 权威，全员可读）
        /// 0 = 关闭 | 1 = 朝正方向打开 | -1 = 朝反方向打开
        /// </summary>
        public NetworkVariable<int> openDir = new(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// 是否上锁（Server 权威，后续解密机关解锁时在 Host 端修改此值）
        /// </summary>
        public NetworkVariable<bool> isLock = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        /// <summary>
        /// 是否正在被 AI 踢门占用（Server 权威）
        /// </summary>
        public NetworkVariable<bool> isAIInteract = new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

        // 派生只读属性：外部脚本（如 AI、解谜）直接读 IsOpen 即可，无需再单独同步一个 bool isOpen
        public bool IsOpen => openDir.Value != 0;

        private Quaternion initLocalRot;
        private Coroutine moveCoroutine;
        private Coroutine shakeCoroutine;

        // 仅在 Server 端使用的防连点时间戳（替代单机版的 if (coroutine != null) return）
        private float serverBusyUntilTime;

        private void Awake()
        {
            initLocalRot = transform.localRotation;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                isLock.Value = startLocked;
            }

            // 【联机要点 1：中途加入对齐】
            // 新玩家进房时，根据已经同步下来的 openDir.Value 直接静默摆好门的角度（无声音、无过渡动画）
            transform.localRotation = CalculateTargetRotation(openDir.Value);
        }

        // ============================================================
        // 阶段 1：客户端发起意图（本地）
        // ============================================================
        public void TryInteract(NetPlayerCore interactor)
        {
            // 前置过滤：非本机玩家或门被 AI 占用时，根本不发网络包
            if (interactor == null || !interactor.IsOwner) return;
            if (isAIInteract.Value) return;

            // 客户端绝不直接改 openDir.Value（也没有写权限），只向 Server 发送申请
            RequestDoorInteractRpc();
        }

        // ============================================================
        // 阶段 2：服务端权威裁决（仅在 Host/Server 端执行）
        // ============================================================
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestDoorInteractRpc(RpcParams rpcParams = default)
        {
            if (isAIInteract.Value) return;
            if (Time.time < serverBusyUntilTime) return; // 门正在旋转或抖动中，拒绝重复打断

            // 从底层通信参数拿到真实发送者 ID，去在线玩家表里找人
            ulong senderId = rpcParams.Receive.SenderClientId;
            if (!NetPlayerCore.OnlinePlayers.TryGetValue(senderId, out NetPlayerCore player) || player == null)
                return;

            // 防作弊校验：死人不能开门，隔着十米远也不能隔空开门
            if (player.IsDeath.Value) return;
            Vector3 doorPos = center != null ? center.position : transform.position;
            if (Vector3.Distance(player.transform.position, doorPos) > player.interactor.interactDistance +1f)
                return;

            // 情况 A：门上锁了 -> 广播一次性抖动演出
            if (isLock.Value)
            {
                serverBusyUntilTime = Time.time + (shakeTimes / Mathf.Max(frequency, 0.1f));
                PlayDoorShakeRpc(isAI: false);
                return;
            }

            // 情况 B：门没锁 -> 计算目标方向与是否疾跑撞开
            bool willOpen = !IsOpen;
            bool isRunning = player.CurrentState.Value == PlayerStateType.Run;
            bool isFast = willOpen && isRunning;

            int nextDir = 0;
            if (willOpen)
            {
                Transform nearestPoint = SelectKickPoint(player.transform);
                nextDir = nearestPoint == kickPointBack ? 1 : -1;
            }

            // 锁定服务端冷却时间，防止两名玩家 0.1 秒内一开一关打架
            serverBusyUntilTime = Time.time + (isFast ? doorBreakTime : doorInteractTime);

            // 1. 写入持久状态（保证后续中途加入的新客户端也能对齐到最新角度）
            openDir.Value = nextDir;

            // 2. 广播瞬时动画与音效给当前所有在场客户端（含 Host 自身）
            PlayDoorMoveRpc(nextDir, isFast);

            // 3. 如果是普通开关门，定向单播只通知“发起交互的那一个玩家”播抬手动画
            if (!isFast)
            {
                PlayInteractorOpenAnimRpc(RpcTarget.Single(senderId, RpcTargetUse.Temp));
            }
        }

        // ===== 预留给后续解密机关 & Host 端 AI 踢门调用的 Server 接口 =====

        public void ServerSetLocked(bool locked)
        {
            if (IsServer) isLock.Value = locked;
        }

        public void ServerForceOpenByAI(Transform aiTransform)
        {
            if (!IsServer) return;

            Transform nearestPoint = SelectKickPoint(aiTransform);
            int nextDir = nearestPoint == kickPointBack ? 1 : -1;
            openDir.Value = nextDir;
            PlayDoorMoveRpc(nextDir, isFast: true);
        }

        // ============================================================
        // 阶段 3：全端本地演出（旋转、抖动、音效、定向手部动画）
        // ============================================================

        [Rpc(SendTo.Everyone)]
        private void PlayDoorMoveRpc(int targetDir, bool isFast)
        {
            if (moveCoroutine != null) StopCoroutine(moveCoroutine);
            moveCoroutine = StartCoroutine(RotateDoorRoutine(targetDir, isFast));
        }

        private IEnumerator RotateDoorRoutine(int targetDir, bool isFast)
        {
            // 3D 空间音效在每个客户端本地门位置触发，Wwise 自动计算距离衰减
            if (SoundManager.Instance != null)
            {
                if (isFast)
                    SoundManager.Instance.doorBreak?.Post(gameObject);
                else
                    (targetDir != 0 ? SoundManager.Instance.doorOpen : SoundManager.Instance.doorClose)?.Post(gameObject);
            }

            float duration = isFast ? doorBreakTime : doorInteractTime;
            Quaternion startRot = transform.localRotation;
            Quaternion endRot = CalculateTargetRotation(targetDir);

            float timer = 0f;
            while (timer < duration)
            {
                timer += Time.deltaTime;
                transform.localRotation = Quaternion.Lerp(startRot, endRot, Mathf.Clamp01(timer / duration));
                yield return null;
            }

            transform.localRotation = endRot;
            moveCoroutine = null;
        }

        private Quaternion CalculateTargetRotation(int dir)
        {
            if (dir == 0) return initLocalRot;
            // 与单机 Door.cs 保持一致，绕局部 Z 轴旋转
            return initLocalRot * Quaternion.Euler(0f, 0f, dir * openAngle);
        }

        public Transform SelectKickPoint(Transform subject)
        {
            if (kickPointFront == null || kickPointBack == null || subject == null)
                return kickPointFront;

            return Vector3.Distance(subject.position, kickPointFront.position) <
                   Vector3.Distance(subject.position, kickPointBack.position)
                ? kickPointFront
                : kickPointBack;
        }

        [Rpc(SendTo.Everyone)]
        public void PlayDoorShakeRpc(bool isAI)
        {
            if (shakeCoroutine != null) StopCoroutine(shakeCoroutine);
            shakeCoroutine = StartCoroutine(ShakeRoutine(isAI));
        }

        private IEnumerator ShakeRoutine(bool isAI)
        {
            if (SoundManager.Instance != null)
            {
                (isAI ? SoundManager.Instance.doorBreak : SoundManager.Instance.doorLock)?.Post(gameObject);
            }

            float period = 1f / Mathf.Max(frequency, 0.1f);
            float totalTime = shakeTimes * period;
            float timer = 0f;

            while (timer < totalTime)
            {
                timer += Time.deltaTime;
                float phase = timer * frequency * 2f * Mathf.PI;
                float angle = Mathf.Sin(phase) * amplitude;
                transform.localRotation = initLocalRot * Quaternion.Euler(0f, 0f, angle);
                yield return null;
            }

            transform.localRotation = initLocalRot;
            shakeCoroutine = null;
        }

        /// <summary>
        /// 【定向单播 RPC】SendTo.SpecifiedInParams 配合调用方的 RpcTarget.Single
        /// 只有被点名的那一个客户端才会执行这里，通过自己的 Owner 权威 NetworkAnimator 广播抬手动作
        /// </summary>
        [Rpc(SendTo.SpecifiedInParams)]
        private void PlayInteractorOpenAnimRpc(RpcParams rpcParams = default)
        {
            if (NetPlayerCore.Local == null || NetPlayerCore.Local.netAnim == null) return;

            string trigger = NetPlayerCore.Local.animPara.openDoorAnim;
            if (!string.IsNullOrEmpty(trigger))
                NetPlayerCore.Local.netAnim.SetTrigger(trigger);
        }


        private void OnTriggerEnter(Collider other) => TryRegisterAIBlockedDoor(other);

        // 兜底：若 AI 先进入触发区再转身正对关闭的门，OnTriggerStay 可补捕获（已写入黑板时 O(1) 早退）
        private void OnTriggerStay(Collider other) => TryRegisterAIBlockedDoor(other);

        private void TryRegisterAIBlockedDoor(Collider other)
        {
            if (!IsServer || IsOpen || isLock.Value || isAIInteract.Value) return;

            NetEnemyCore enemy = other.GetComponentInParent<NetEnemyCore>();
            if (enemy == null || !enemy.IsSpawned || !enemy.IsActiveInWorld.Value) return;
            if (enemy.Blackboard.Has<NetDoor>()) return;

            Vector3 aiPos = enemy.transform.position;
            Vector3 aiForward = enemy.transform.forward;
            aiForward.y = 0f;
            if (aiForward.sqrMagnitude < 0.0001f) return;
            aiForward.Normalize();

            Vector3 doorPos = center != null ? center.position : transform.position;
            Vector3 toDoor = doorPos - aiPos;
            toDoor.y = 0f;
            float distToDoor = toDoor.magnitude;
            if (distToDoor < 0.001f) return;
            toDoor /= distToDoor;

            // 铁律 1 & 2：追击中若直接看见目标、或目标不在门后（在身侧/身后/比门更近），转身蹭门不触发踢门
            if (enemy.Blackboard.TryGet(out EnemyTargetFact target) && target.IsChasing && target.IsTargetValid)
            {
                if (target.IsInSight) return;

                Vector3 toPlayer = target.Target.transform.position - aiPos;
                toPlayer.y = 0f;
                float distToPlayer = toPlayer.magnitude;
                if (distToPlayer < distToDoor || (distToPlayer > 0.001f && Vector3.Dot(toDoor, toPlayer / distToPlayer) < 0.3f))
                    return;
            }

            float threshold = Mathf.Cos(aiDetectHalfAngle * Mathf.Deg2Rad);
            if (Vector3.Dot(aiForward, toDoor) >= threshold)
            {
                // 只写入事实，不在此处锁 isAIInteract（由 NetKickDoor 真正开始踢门时上锁）
                enemy.Blackboard.Set(this);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!IsServer || isAIInteract.Value) return;

            NetEnemyCore enemy = other.GetComponentInParent<NetEnemyCore>();
            if (enemy != null)
                enemy.Blackboard.RemoveIfMatch(this);
        }

    }
}