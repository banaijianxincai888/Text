using ns; // 复用单机 HideoutType

namespace ns.Net
{
    /// <summary>
    /// 联机玩家躲藏状态（仅在 IsOwner 客户端由 NetPlayerFSM 驱动）
    ///
    /// 【与相机、动画事件的协同时序说明】
    ///   - 本状态只负责开关 CharacterController、启用 Owner 端 Root Motion、以及切换 hideDeskAnim / hideCabinetAnim 布尔参数。
    ///   - 跟随相机切换（ControlFollowCamera）和输入锁（isAniming）不写在 EnterState / ExitState 里，
    ///     而是交给动画剪辑上的帧事件 NetPlayerAnimEvent.ActiveHide() / CancelHide() 驱动：
    ///     这样在按下 E 退出躲藏时，FSM 虽然会立刻切回 WalkState，但跟随相机和 Root Motion 会一直保持到“出柜动画”最后一帧才还原，避免镜头提前穿模。
    /// </summary>
    public class NetPlayerHideState : NetPlayerStateBase
    {
        private string animBoolName;

        public NetPlayerHideState(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override void EnterState()
        {
            // 1. 对齐单机逻辑：关闭 CharacterController，防止进柜/钻桌底时胶囊体碰撞器被家具模型卡住
            if (Core.controller != null) Core.controller.enabled = false;

            // 2. 仅在 Owner 端开启 Root Motion，由进柜动画驱动角色平滑移入藏身点
            //    位移会通过 Owner 权威的 NetworkTransform 自动同步给全房间（远程镜像 Proxy 的 applyRootMotion 始终为 false）
            if (Core.anim != null) Core.anim.applyRootMotion = true;

            // 3. 清零移动混合树参数，防止入柜过渡期间残留脚步混合权重
            Core.anim.SetFloat(NetPlayerMovement.HashHor, 0f);
            Core.anim.SetFloat(NetPlayerMovement.HashVer, 0f);
            Core.anim.SetFloat(NetPlayerMovement.HashTurn, 0f);

            // 4. 面向 INetHideoutOccupiable 子接口查询藏身点类型，完全不耦合具体的 NetHideout 类
            HideoutType type = Core.CurrentOccupiable is INetHideoutOccupiable hideout
                ? hideout.HideoutType
                : HideoutType.Cabinet;

            animBoolName = type switch
            {
                HideoutType.Desk => Core.animPara.hideDeskAnim,
                HideoutType.Cabinet => Core.animPara.hideCabinetAnim,
                _ => string.Empty
            };

            if (!string.IsNullOrEmpty(animBoolName))
                Core.anim.SetBool(animBoolName, true);
        }

        public override void UpdateState()
        {
            // 持续锁定 Root Motion 开启（避免其他逻辑意外覆盖），同时允许躲藏期间自然恢复体力
            if (Core.anim != null) Core.anim.applyRootMotion = true;
        }

        public override void ExitState()
        {
            // 1. 恢复 CharacterController（对齐单机版 PlayerHideState.ExitState）
            // 【联机调试提示】如果实测出柜动画被柜子自身的碰撞体挡住走不出来，可以把这一行删掉，
            //   改放到 NetPlayerAnimEvent.CancelHide() 末尾（出柜动画播完再开碰撞；ApplyGravity 已有 controller.enabled 判空保护）
            if (Core.controller != null) Core.controller.enabled = true;

            // 2. 关闭躲藏动画参数，触发 Animator 过渡到出柜动画（出柜动画首帧会触发 ActiveHide() 保持跟随镜头与 isAniming）
            if (!string.IsNullOrEmpty(animBoolName))
                Core.anim.SetBool(animBoolName, false);

            animBoolName = string.Empty;
        }
    }
}