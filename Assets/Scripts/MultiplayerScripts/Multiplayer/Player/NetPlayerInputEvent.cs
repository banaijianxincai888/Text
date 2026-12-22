using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ns.Net
{
    /// <summary>
    /// 联机玩家离散按键分发器（对标单机 PlayerInputEvent）
    /// 只负责按 IsOwner 绑定/解绑按键，并将输入意图分发给对应的业务模块
    /// </summary>
    public class NetPlayerInputEvent : NetworkBehaviour
    {
        public NetPlayerCore core;

        private void Awake()
        {
            if (core == null) core = GetComponent<NetPlayerCore>();
        }

        public override void OnNetworkSpawn()
        {
            if (!IsOwner)
            {
                // 【重要】远程代理禁止订阅任何本地输入事件，防止队友角色响应本机键盘按键
                enabled = false;
                return;
            }

            // NetPlayerCore.Awake() 已创建 InputActions，OnNetworkSpawn 时可安全订阅
            // 【重要生命周期说明】Unity 保证同预制体上所有脚本的 Awake() 全部执行完后，NGO 才会调用 OnNetworkSpawn()
            // 且 New Input System 允许在 InputActions.Player.Enable() 之前或之后订阅事件，因此不受两个脚本的 OnNetworkSpawn 先后顺序影响
            if (core == null || core.InputActions == null) return;

            var playerMap = core.InputActions.Player;
            playerMap.Interact.performed += OnInteractPerformed;
            playerMap.Drop.performed += OnDropBoxPerformed;
            playerMap.ExitTrap.performed += OnExitTrapPerformed;

            // 后续扩展只需在这里按职责继续挂钩，无需改动其他业务类：
            // playerMap.NightVision.performed += OnNightVisionPerformed;
            // playerMap.ChangeBattery.performed += OnChangeBatteryPerformed;
        }

        public override void OnNetworkDespawn()
        {
            // 【重要】必须与 OnNetworkSpawn 成对解绑事件，避免角色销毁或断线重连后引发幽灵回调与内存泄漏
            if (!IsOwner || core?.InputActions == null) return;

            var playerMap = core.InputActions.Player;
            playerMap.Interact.performed -= OnInteractPerformed;
            playerMap.Drop.performed -= OnDropBoxPerformed;
            playerMap.ExitTrap.performed -= OnExitTrapPerformed;
        }

        /// <summary>
        /// 公共输入前置拦截
        /// 【改动点】新增 IsAnyModalOpen 校验：打开暂停菜单、死亡界面或解谜界面时，禁止按键穿透触发底层交互/丢箱子
        /// </summary>
        private bool CanProcessInput()
        {
            bool isModalOpen = NetUIManager.Instance != null && NetUIManager.Instance.IsAnyModalOpen;
            return core != null && !core.isAniming && !core.IsDeath.Value && !isModalOpen;
        }

        // ===== 按键职责各自独立（彻底面向 INetOccupiable 接口多态分发，零具体物品耦合） =====

        private void OnInteractPerformed(InputAction.CallbackContext ctx)
        {
            if (!CanProcessInput()) return;

            // 1. 优先询问当前占用物是否消费交互键（例如躲藏中按 E 直接向柜子申请退出，无需准星射线）
            if (core.CurrentOccupiable != null && core.CurrentOccupiable.TryHandleInteractInput(core))
                return;

            // 2. 若当前占用物锁定了世界交互（如躲藏或中陷阱），禁止向其他物体发射射线
            if (core.IsWorldInteractBlocked) return;

            core.interactor?.TryInteractTarget();
        }

        private void OnDropBoxPerformed(InputAction.CallbackContext ctx)
        {
            if (!CanProcessInput()) return;

            // 【架构定稿】通过接口多态分发丢弃意图：
            // NetBox 重写此方法执行丢箱子，其他占用物走接口默认实现自动忽略，输入层完全不认识具体物品类
            core.CurrentOccupiable?.TryHandleDropInput(core);
        }


        private void OnExitTrapPerformed(InputAction.CallbackContext ctx)
        {
            if(!CanProcessInput()) return;
            
            if(core.CurrentOccupiable is INetTrapOccupiable trapOccupiable)
            {
                trapOccupiable.TryHandleExitTrap(core);
            }
        }
    }
}