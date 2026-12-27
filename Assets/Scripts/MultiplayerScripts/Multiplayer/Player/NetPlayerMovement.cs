using ns; // 复用单机版 PlayerStateType
using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ns.Net
{
    // 【联机改动点 1】继承 NetworkBehaviour，因为 Update 里需要通过 IsOwner 判断权限
    public class NetPlayerMovement : NetworkBehaviour
    {
        public static readonly int HashHor = Animator.StringToHash("Horizontal");
        public static readonly int HashVer = Animator.StringToHash("Vertical");
        public static readonly int HashTurn = Animator.StringToHash("Turn");

        [Header("References")]
        // 【联机改动点 2】持有自身挂载的 NetPlayerCore 引用，取代单机代码里到处写的 PlayerCore.Instance
        public NetPlayerCore core;

        // 【重要改动：消灭重复输入实例】
        // 不再在 Movement 里单独 new 一份 InputSystemAutoGenerate，而是通过只读属性直接转发 NetPlayerCore.InputActions
        // 好处：全角色只维护唯一一份输入表（省内存且生命周期统一），同时完全兼容现有 NetRunTrigger / NetCrouchTrigger 的旧写法
        public InputSystemAutoGenerate autoGenerate => core != null ? core.InputActions : null;

        [Header("Move & Rotate")]
        [Range(1f, 15f)] public float rotateSpeed = 6f;
        public float mouseTurnSensitivity = 0.05f;
        public float animDampTime = 0.08f;
        public float gravity = 20f;

        [Header("Stamina")]
        // 【联机改动点 3 + 改动点 2】体力纯数据与协程控制，彻底解除对 UI 单例的依赖
        public float staminaCostTime = 5f;
        public float staminaRecoverTime = 3f;
        public float staminaCoolTime = 1f;

        [Range(0.05f, 1f)]
        [Tooltip("起跑门槛：未处于跑步态时，体力至少恢复到该比例才允许起跑（对齐单机规则）")]
        public float minRunThreshold = 0.25f;

        public float StaminaNormalized { get; private set; } = 1f;
        public bool IsExhausted { get; private set; }

        /// <summary>
        /// 【改动点 3】滞回起跑准入判定（供 NetRunTrigger 查询）：
        ///   - 已经在跑：允许一直跑到 0 才强制停止
        ///   - 未在跑步（跑空或中途松开 Shift）：必须恢复到 >= minRunThreshold 才能再次起跑
        /// </summary>
        public bool CanRun => currentState == PlayerStateType.Run
            ? StaminaNormalized > 0f
            : StaminaNormalized >= minRunThreshold;

        /// <summary>
        /// 【改动点 4】事件驱动通知本地体力 UI（参数：当前归一化体力 0~1，是否处于力竭锁定）
        /// </summary>
        public event Action<float, bool> OnStaminaChanged;

        private Coroutine staminaCoroutine;

        [Header("FSM Debug (Inspector 实时观测用)")]
        public PlayerStateType currentState;

        // 【架构重构】纯 C# 状态机引擎，对外公开只读属性方便后续复活重置调用 ForceSwitchState
        public NetPlayerFSM FSM { get; private set; }

        [HideInInspector] public float horizontal;
        [HideInInspector] public float vertical;
        [HideInInspector] public Vector2 mouse;

        private float currentMouseX;
        private Vector3 velocity;

        private Coroutine forcedMoveCoroutine;
        public bool IsForcedMoving => forcedMoveCoroutine != null;

        private void Awake()
        {
            if (core == null) core = GetComponent<NetPlayerCore>();
            // 【重要】输入表的实例化与释放(Dispose)已统一上收至 NetPlayerCore；此处仅完成状态机装配（不提前触发状态）
            FSM = new NetPlayerFSM(this, OnFSMStateChanged);
        }

        // 【联机改动点 4】单机版在 OnEnable() 中开启输入表 autoGenerate.Player.Enable()
        // 联机版必须移到 OnNetworkSpawn() 并判断 IsOwner！否则场景里每生成一个远程队友，就会多监听一份你的键盘输入
        // 【重要】输入表的 Enable / Disable 现由 NetPlayerCore.OnNetworkSpawn / OnNetworkDespawn 统一托管，这里只做本机移动启用与光标锁定
        // 【改动点 1】OnNetworkSpawn() 中，若场景存在 NetUIManager，光标锁定交由总控统一仲裁；仅无总控时兜底自锁
        public override void OnNetworkSpawn()
        {
            if (!IsOwner)
            {
                enabled = false;
                return;
            }

            if (NetUIManager.Instance == null)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            // 【重要】本机角色退房/断开连接被销毁时，停机清理状态机并自动解锁显示鼠标，防止光标卡死无法点击 UI
            if (IsOwner)
            {
                FSM?.Shutdown();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void Update()
        {
            // 【联机改动点 5：权限守卫】只有拥有该角色控制权的 Owner 客户端才执行输入采集、状态机和物理位移
            // 计算出的 Transform 坐标会由挂在根节点上的 NetworkTransform（设为 Owner 权威）自动同步给 Host 和其他客户端
            if (!IsOwner) return;

            // 先读取本帧输入，再驱动状态机（确保 NetRunTrigger 读取到的是当前帧最新的 vertical，消除 1 帧滞后）
            ReadMovementInput();
            FSM.Tick();

            UpdateRotation();
            ApplyGravity();
        }

        /// <summary>
        /// 状态机切换回调：同步 Inspector 调试字段，并写入 Owner 权威的 NetworkVariable 广播给全房间
        /// </summary>
        private void OnFSMStateChanged(PlayerStateType nextType)
        {
            currentState = nextType;

            // 【联机改动点 7】本地状态切换时，同步写入 NetworkVariable，让服务器和其他玩家知道你当前的姿态
            if (IsOwner && core != null)
                core.CurrentState.Value = nextType;
        }

        private void ReadMovementInput()
        {
            // 【联机改动点 6 + 架构重构】统一查询 core.IsMovementBlocked（涵盖动画锁、死亡、躲藏、未来陷阱等）
            bool isModalOpen = NetUIManager.Instance != null && NetUIManager.Instance.IsAnyModalOpen;
            if (core == null || core.InputActions == null || core.IsMovementBlocked || isModalOpen)
            {
                horizontal = 0f;
                vertical = 0f;
                return;
            }

            horizontal = core.InputActions.Player.Horizontal.ReadValue<float>();
            vertical = core.InputActions.Player.Vertical.ReadValue<float>();
        }

        private void UpdateRotation()
        {
            // 【架构重构】统一由 core.IsMovementBlocked 决定是否允许转动身体
            if (core == null || core.InputActions == null || core.IsMovementBlocked || Cursor.lockState != CursorLockMode.Locked)
                return;

            // 【重要】统一从 NetPlayerCore.InputActions 读取视角偏移
            mouse = core.InputActions.Player.Look.ReadValue<Vector2>();
            float mouseX = mouse.x * rotateSpeed * Time.deltaTime;

            currentMouseX = Mathf.Clamp(Mathf.Lerp(currentMouseX, mouse.x, mouseTurnSensitivity), -1f, 1f);

            // SetFloat 修改的参数会被挂在根节点上的 NetworkAnimator（设为 Owner 权威）自动同步给其他客户端
            core.anim.SetFloat(HashTurn, currentMouseX);
            transform.Rotate(Vector3.up * mouseX);
        }

        private void ApplyGravity()
        {
            if (core.IsDeath.Value || core.controller == null || !core.controller.enabled) return;

            if (core.controller.isGrounded && velocity.y < 0f)
                velocity.y = -2f;

            velocity.y -= gravity * Time.deltaTime;
            core.controller.Move(velocity * Time.deltaTime);
        }

        public void UpdateMoveAnimAndRootMotion(bool allowIdleRootMotion = false)
        {
            if (IsForcedMoving)
            {
                core.anim.applyRootMotion = false;
                return;
            }


            // 使用 Animator 内置阻尼插值，替代单机版复杂的 ChangeAnimFloat 协程
            core.anim.SetFloat(HashHor, horizontal, animDampTime, Time.deltaTime);
            core.anim.SetFloat(HashVer, vertical, animDampTime, Time.deltaTime);

            // 注意：此方法仅在 IsOwner 的 Update 中调用，不会影响远程镜像（Proxy 的 applyRootMotion 始终为 false）
            // 【重要保护】播放退出躲藏等根运动过渡动画（core.isAniming）期间，禁止被 WalkState 提前关掉 applyRootMotion
            if (allowIdleRootMotion || core.isAniming)
            {
                core.anim.applyRootMotion = true;
            }
            else
            {
                float curH = core.anim.GetFloat(HashHor);
                float curV = core.anim.GetFloat(HashVer);
                core.anim.applyRootMotion = Mathf.Abs(curH) > 0.1f || Mathf.Abs(curV) > 0.1f;
            }
        }

        // ============================================================
        // 【改动点 8】体力协程驱动区（取代旧的 CostStamina / RecoverStamina 每帧轮询）
        // ============================================================

        /// <summary>
        /// 由 NetPlayerRunState.EnterState() 调用：开始持续消耗体力
        /// </summary>
        public void StartCostStamina()
        {
            if (!IsOwner || !isActiveAndEnabled) return;
            StopStaminaCoroutine();
            staminaCoroutine = StartCoroutine(CostStaminaRoutine());
        }

        /// <summary>
        /// 由 NetPlayerRunState.ExitState() 调用：停止消耗，冷却后自动恢复体力直至回满停机
        /// </summary>
        public void StartRecoverStamina()
        {
            if (!IsOwner || !isActiveAndEnabled || !IsSpawned) return;
            StopStaminaCoroutine();
            if (StaminaNormalized < 1f)
            {
                staminaCoroutine = StartCoroutine(RecoverStaminaRoutine());
            }
        }

        private void StopStaminaCoroutine()
        {
            if (staminaCoroutine != null)
            {
                StopCoroutine(staminaCoroutine);
                staminaCoroutine = null;
            }
        }

        private IEnumerator CostStaminaRoutine()
        {
            while (StaminaNormalized > 0f)
            {
                float next = staminaCostTime > 0f
                    ? StaminaNormalized - (1f / staminaCostTime) * Time.deltaTime
                    : 0f;

                bool nextExhausted = next <= 0f;
                SetStaminaState(next, nextExhausted);
                yield return null;
            }

            staminaCoroutine = null;
        }

        private IEnumerator RecoverStaminaRoutine()
        {
            if (staminaCoolTime > 0f)
                yield return new WaitForSeconds(staminaCoolTime);

            while (StaminaNormalized < 1f)
            {
                float next = staminaRecoverTime > 0f
                    ? StaminaNormalized + (1f / staminaRecoverTime) * Time.deltaTime
                    : 1f;

                // 力竭变红状态（用于 UI 视觉提示）：跑空变红，恢复过 minRunThreshold 自动变回正常色
                bool nextExhausted = IsExhausted && next < minRunThreshold;
                SetStaminaState(next, nextExhausted);
                yield return null;
            }

            staminaCoroutine = null;
        }

        private void SetStaminaState(float nextStamina, bool nextExhausted)
        {
            nextStamina = Mathf.Clamp01(nextStamina);
            if (Mathf.Approximately(StaminaNormalized, nextStamina) && IsExhausted == nextExhausted)
                return;

            StaminaNormalized = nextStamina;
            IsExhausted = nextExhausted;
            OnStaminaChanged?.Invoke(StaminaNormalized, IsExhausted);
        }

        public void PlayForcedMove(Vector3 worldOffset, float duration, string endAnimTrigger = null)
        {
            if (!IsOwner || core == null || !isActiveAndEnabled) return;

            if (forcedMoveCoroutine != null)
                StopCoroutine(forcedMoveCoroutine);

            forcedMoveCoroutine = StartCoroutine(ForcedMoveRoutine(worldOffset, duration, endAnimTrigger));
        }

        private IEnumerator ForcedMoveRoutine(Vector3 worldOffset, float duration, string endAnimTrigger)
        {
            core.isAniming = true;
            if (core.controller != null) core.controller.enabled = false;
            if (core.anim != null) core.anim.applyRootMotion = false;

            Vector3 start = transform.position;
            Vector3 end = start + worldOffset;

            if (duration > 0f)
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    if (core == null || !core.IsSpawned)
                    {
                        forcedMoveCoroutine = null;
                        yield break;
                    }

                    elapsed += Time.deltaTime;
                    transform.position = Vector3.Lerp(start, end, Mathf.Clamp01(elapsed / duration));
                    yield return null;
                }
            }

            if (core == null || !core.IsSpawned)
            {
                forcedMoveCoroutine = null;
                yield break;
            }

            transform.position = end;

            if (!string.IsNullOrEmpty(endAnimTrigger) && core.netAnim != null)
                core.netAnim.SetTrigger(endAnimTrigger);

            if (core.controller != null) core.controller.enabled = true;
            core.isAniming = false;
            forcedMoveCoroutine = null;
        }
    }
}