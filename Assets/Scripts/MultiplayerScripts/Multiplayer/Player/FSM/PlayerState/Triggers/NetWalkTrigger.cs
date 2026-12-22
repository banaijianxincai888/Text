namespace ns.Net
{
    public class NetWalkTrigger : NetPlayerStateTriggerBase
    {
        public NetWalkTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        // 作为最低优先级默认兜底状态始终返回 true，避免角色刚生成或踩下台阶瞬间 isGrounded == false 时状态机悬空
        public override bool Trigger() => true;
    }
}