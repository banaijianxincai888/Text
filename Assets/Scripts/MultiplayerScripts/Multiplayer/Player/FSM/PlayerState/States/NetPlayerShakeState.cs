using UnityEngine;

namespace ns.Net
{
    public class NetPlayerShakeState : NetPlayerStateBase
    {
        private NetExitTrapUI exitTrapUI;

        public NetPlayerShakeState(NetPlayerMovement movement) : base(movement) { }

        public override void EnterState()
        {
            var core = playerMovement.core;
            if (core.anim != null)
            {
                core.anim.applyRootMotion = false;
                core.anim.SetFloat(NetPlayerMovement.HashHor, 0f);
                core.anim.SetFloat(NetPlayerMovement.HashVer, 0f);
                core.anim.SetFloat(NetPlayerMovement.HashTurn, 0f);
                core.anim.SetBool(core.animPara.shakeAnim, true);
            }

            core.playerCamera?.ControlShakeCamera(true);

            exitTrapUI = NetUIManager.Instance?.GetHUD<NetExitTrapUI>();
            exitTrapUI?.Show();
        }

        public override void UpdateState()
        {
            if (playerMovement.core?.CurrentOccupiable is not INetTrapOccupiable trap) return;

            trap.TickEscapeDecay(Time.deltaTime);
            exitTrapUI?.SetProgress(trap.EscapeProgress);
        }

        public override void ExitState()
        {
            exitTrapUI?.Hide();
            exitTrapUI = null;

            var core = playerMovement.core;
            core?.playerCamera?.ControlShakeCamera(false);
            core?.anim?.SetBool(core.animPara.shakeAnim, false);
        }
    }
}