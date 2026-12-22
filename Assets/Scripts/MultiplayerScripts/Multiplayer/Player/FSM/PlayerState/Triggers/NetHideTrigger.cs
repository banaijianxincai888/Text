using UnityEngine;

namespace ns.Net
{
    ///summary
    ///
    ///summary 
    public class NetHideTrigger : NetPlayerStateTriggerBase
    {
        public NetHideTrigger(NetPlayerMovement _playerMovement) : base(_playerMovement)
        {
           
        }

        public override bool Trigger()
        {
            return Core.IsOccupiedBy(PlayerStateType.Hide);
        }
    }
}

