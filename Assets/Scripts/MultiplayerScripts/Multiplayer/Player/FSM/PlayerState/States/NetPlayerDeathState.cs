using UnityEngine;

namespace ns.Net
{
    public class NetPlayerDeathState : NetPlayerStateBase
    {
        public NetPlayerDeathState(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override void EnterState()
        {
            // 死亡时切至跟随相机（纯本地表现，仅本机生效）
            Core.playerCamera?.ControlFollowCamera(true);

            // 【网络知识：Trigger 参数必须走 NetworkAnimator.SetTrigger！】
            // Animator 的 Float/Bool 是持续状态，NetworkAnimator 会每帧对比自动同步；
            // 但 Trigger 是一帧内就会被状态机消耗掉的瞬时脉冲，直接调 Core.anim.SetTrigger(...) 远程队友往往收不到！
            // 必须调用 Core.netAnim.SetTrigger(...)，NGO 会将其打包成可靠网络消息同步给全房间。
            string[] deathParas = Core.animPara.deathParas;
            if (deathParas != null && deathParas.Length > 0 && Core.netAnim != null)
            {
                int index = Random.Range(0, deathParas.Length);
                Core.netAnim.SetTrigger(deathParas[index]);
            }
        }

        public override void UpdateState() { }

        public override void ExitState()
        {
            // 预留给后续联机复活逻辑：退出死亡态时还原主相机
            Core.playerCamera?.ControlFollowCamera(false);
        }
    }
}