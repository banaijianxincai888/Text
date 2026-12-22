namespace ns.Net
{
    public class NetCrouchTrigger : NetPlayerStateTriggerBase
    {
        public NetCrouchTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override bool Trigger()
        {
            return Core != null
                && !Core.isAniming
                && playerMovement.autoGenerate != null
                && playerMovement.autoGenerate.Player.Crouch.IsPressed()
                && Core.controller != null
                && Core.controller.isGrounded;
        }
    }
}