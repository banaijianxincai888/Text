namespace ns.Net
{
    /// <summary>
    /// 联机奔跑状态触发器（由 NetPlayerFSM 反射自动注册）
    /// </summary>
    public class NetRunTrigger : NetPlayerStateTriggerBase
    {
        public NetRunTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override bool Trigger()
        {
            if (Core == null || playerMovement == null || playerMovement.autoGenerate == null)
                return false;

            // 【改动点】统一走滞回门槛校验：没到 minRunThreshold 禁止起跑，跑空瞬间自动踢出跑步态
            if (!playerMovement.CanRun)
                return false;

            // 【需核对按键名】确认 Run 与你 InputSystemAutoGenerate 里的奔跑 Action 名字一致（例如 Sprint / Run）
            bool isRunPressed = playerMovement.autoGenerate.Player.Run.IsPressed();
            bool isMovingForward = playerMovement.vertical > 0.1f;

            return isRunPressed && isMovingForward;
        }
    }
}