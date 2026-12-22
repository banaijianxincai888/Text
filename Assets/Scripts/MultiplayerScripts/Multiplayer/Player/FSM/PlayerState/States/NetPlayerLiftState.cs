namespace ns.Net
{
    public class NetPlayerLiftState : NetPlayerStateBase
    {
        public NetPlayerLiftState(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override void EnterState()
        {
            Core.playerCamera?.SetCommonView(false);
            Core.anim.SetBool(Core.animPara.liftAnim, true);
        }

        public override void UpdateState()
        {
            Core.playerCamera?.SetCommonCameraPosition();
            playerMovement.UpdateMoveAnimAndRootMotion(allowIdleRootMotion: false);
            
        }

        public override void ExitState()
        {
            Core.anim.SetBool(Core.animPara.liftAnim, false);
        }
    }
}