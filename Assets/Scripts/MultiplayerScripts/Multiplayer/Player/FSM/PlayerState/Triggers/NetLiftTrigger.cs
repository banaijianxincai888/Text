using ns;

namespace ns.Net
{
    public class NetLiftTrigger : NetPlayerStateTriggerBase
    {
        public NetLiftTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        // 统一查询 Server 权威单槽位 Occupation，零专属布尔字段
        public override bool Trigger() => Core != null && Core.IsOccupiedBy(PlayerStateType.Lift);
    }
}