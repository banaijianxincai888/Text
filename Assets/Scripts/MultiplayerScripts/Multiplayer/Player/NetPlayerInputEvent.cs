using UnityEngine.InputSystem;

namespace ns.Net
{
    /// <summary>
    /// 联机玩家离散按键分发器（纯 C# 类，不挂载预制体，镜像 NetPlayerFSM）
    /// 由 NetPlayerCore 持有并在 IsOwner 的 OnNetworkSpawn / OnNetworkDespawn 中配对调用 Bind / Unbind
    /// </summary>
    public sealed class NetPlayerInputEvent
    {
        private readonly NetPlayerCore core;
        private bool isBound;

        public NetPlayerInputEvent(NetPlayerCore core)
        {
            this.core = core;
        }

        /// <summary>仅由 Owner 在 OnNetworkSpawn 中调用</summary>
        public void Bind()
        {
            if (isBound || core == null || core.InputActions == null) return;

            var playerMap = core.InputActions.Player;
            playerMap.Interact.performed += OnInteractPerformed;
            playerMap.Drop.performed += OnDropBoxPerformed;
            playerMap.ExitTrap.performed += OnExitTrapPerformed;

            // 后续扩展按键继续在此挂钩：
            // playerMap.NightVision.performed += OnNightVisionPerformed;
            // playerMap.ChangeBattery.performed += OnChangeBatteryPerformed;

            isBound = true;
        }

        /// <summary>在 OnNetworkDespawn / OnDestroy 中调用，确保成对解绑防幽灵回调</summary>
        public void Unbind()
        {
            if (!isBound) return;
            isBound = false;

            if (core == null || core.InputActions == null) return;

            var playerMap = core.InputActions.Player;
            playerMap.Interact.performed -= OnInteractPerformed;
            playerMap.Drop.performed -= OnDropBoxPerformed;
            playerMap.ExitTrap.performed -= OnExitTrapPerformed;
        }

        /// <summary>
        /// 公共输入前置拦截：动画锁、死亡或任意模态弹窗开启时阻止按键穿透
        /// </summary>
        private bool CanProcessInput()
        {
            bool isModalOpen = NetUIManager.Instance != null && NetUIManager.Instance.IsAnyModalOpen;
            return core != null && !core.isAniming && !core.IsDeath.Value && !isModalOpen;
        }

        // ===== 按键职责各自独立（面向 INetOccupiable / 子接口多态分发）=====

        private void OnInteractPerformed(InputAction.CallbackContext ctx)
        {
            if (!CanProcessInput()) return;

            // 1. 优先询问当前占用物是否消费交互键（如躲藏中按 E 申请出柜）
            if (core.CurrentOccupiable != null && core.CurrentOccupiable.TryHandleInteractInput(core))
                return;

            // 2. 若当前占用物锁定了世界交互，禁止向其他物体发射射线
            if (core.IsWorldInteractBlocked) return;

            core.interactor?.TryInteractTarget();
        }

        private void OnDropBoxPerformed(InputAction.CallbackContext ctx)
        {
            if (!CanProcessInput()) return;
            core.CurrentOccupiable?.TryHandleDropInput(core);
        }

        private void OnExitTrapPerformed(InputAction.CallbackContext ctx)
        {
            if (!CanProcessInput()) return;

            if (core.CurrentOccupiable is INetTrapOccupiable trapOccupiable)
            {
                trapOccupiable.TryHandleExitTrap(core);
            }
        }
    }
}