namespace ns.Net
{
    /// <summary>
    /// 联机玩家下蹲姿态
    /// </summary>
    public class NetPlayerCrouchState : NetPlayerStateBase
    {
        public NetPlayerCrouchState(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override void EnterState()
        {
            Core.playerCamera?.SetCommonView(isCrouch: true);

            // 【联机改动点】Bool 类型参数会被挂在根节点上的 NetworkAnimator 自动检测并同步给所有客户端
            // 因此在 Owner 端直接调用 anim.SetBool 即可，无需手动发 RPC
            Core.anim.SetBool(Core.animPara.crouchAnim, true);
        }

        public override void UpdateState()
        {
            // 【联机改动点】仅在 Owner 端运行（非 Owner 的 NetPlayerMovement 已在 OnNetworkSpawn 中禁用）
            // 内部通过 Animator dampTime 平滑参数并启用 RootMotion，坐标变化由 NetworkTransform 自动同步
            playerMovement.UpdateMoveAnimAndRootMotion(allowIdleRootMotion: true);
            Core.playerCamera?.SetCrouchCameraPosition();
        }

        public override void ExitState()
        {
            Core.anim.SetBool(Core.animPara.crouchAnim, false);
        }
    }
}