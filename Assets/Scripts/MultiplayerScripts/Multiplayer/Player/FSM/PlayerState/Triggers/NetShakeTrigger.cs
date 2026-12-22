using ns; // 复用单机 PlayerStateType

namespace ns.Net
{
    /// <summary>
    /// 踩中陷阱挣脱状态触发器（由 NetPlayerFSM 反射自动注册）
    /// </summary>
    public class NetShakeTrigger : NetPlayerStateTriggerBase
    {
        public NetShakeTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        // 统一查询 Server 权威单槽位 Occupation，零专属布尔字段
        public override bool Trigger() => Core != null && Core.IsOccupiedBy(PlayerStateType.Shake);
    }
}