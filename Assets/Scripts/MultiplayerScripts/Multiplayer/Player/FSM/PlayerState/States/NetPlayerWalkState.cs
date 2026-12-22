namespace ns.Net
{
    /// <summary>
    /// 联机玩家行走姿态（默认兜底状态）
    /// </summary>
    public class NetPlayerWalkState : NetPlayerStateBase
    {
        public NetPlayerWalkState(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override void EnterState()
        {
            Core.playerCamera?.SetCommonView(isCrouch: false);
        }

        public override void UpdateState()
        {
            // 沿用单机逻辑：静止时不启用 RootMotion 避免原地转身粘滞；移动时启用 RootMotion 驱动位移
            // 注意：远程代理（Proxy）的 applyRootMotion 已在 NetPlayerCore.OnNetworkSpawn 中强制设为 false，不会受此影响
            playerMovement.UpdateMoveAnimAndRootMotion(allowIdleRootMotion: false);
            Core.playerCamera?.SetCommonCameraPosition();

        }

        public override void ExitState()
        {
            Core.anim.applyRootMotion = true;
        }
    }
}