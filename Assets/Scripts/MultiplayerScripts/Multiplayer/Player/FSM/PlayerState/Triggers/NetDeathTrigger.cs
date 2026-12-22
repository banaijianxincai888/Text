namespace ns.Net
{
    public class NetDeathTrigger : NetPlayerStateTriggerBase
    {
        public NetDeathTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        // 监听由 Server 权威下发的死亡网络变量（防客户端篡改存活状态）
        public override bool Trigger() => Core != null && Core.IsDeath.Value;
    }
}