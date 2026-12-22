namespace ns.Net
{
    /// <summary>
    /// 联机玩家状态基类（纯 C# 类，仅在 Owner 端由 NetPlayerFSM 驱动）
    /// </summary>
    public abstract class NetPlayerStateBase
    {
        protected readonly NetPlayerMovement playerMovement;
        protected NetPlayerCore Core => playerMovement.core;

        protected NetPlayerStateBase(NetPlayerMovement _playerMovement)
        {
            playerMovement = _playerMovement;
        }

        public abstract void EnterState();
        public abstract void UpdateState();
        public abstract void ExitState();
    }
}