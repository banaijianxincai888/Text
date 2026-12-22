namespace ns.Net
{
    /// <summary>
    /// 联机玩家状态触发条件基类（纯 C# 类，仅在 Owner 端轮询）
    /// </summary>
    public abstract class NetPlayerStateTriggerBase
    {
        protected readonly NetPlayerMovement playerMovement;
        protected NetPlayerCore Core => playerMovement.core;

        protected NetPlayerStateTriggerBase(NetPlayerMovement _playerMovement)
        {
            playerMovement = _playerMovement;
        }

        public abstract bool Trigger();
    }
}