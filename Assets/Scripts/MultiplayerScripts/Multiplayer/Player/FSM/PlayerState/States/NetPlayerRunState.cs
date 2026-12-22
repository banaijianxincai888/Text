namespace ns.Net
{
    /// <summary>
    /// 联机玩家奔跑状态（进入时启动消耗协程，退出时自动切入恢复协程）
    /// </summary>
    public class NetPlayerRunState : NetPlayerStateBase
    {
        public NetPlayerRunState(NetPlayerMovement _playerMovement) : base(_playerMovement) { }

        public override void EnterState()
        {
            Core.anim.SetBool(Core.animPara.runAnim, true);
            Core.playerCamera?.SetRunView();

            // 【改动点】进入跑步态立刻开始消耗体力
            playerMovement.StartCostStamina();
        }

        public override void UpdateState()
        {
            // 【注意】旧版这里的 playerMovement.CostStamina(); 已被上面的协程取代，不再需要在 UpdateState 中调用
            playerMovement.UpdateMoveAnimAndRootMotion();
        }

        public override void ExitState()
        {
            Core.anim.SetBool(Core.animPara.runAnim, false);

            // 【改动点】无论因为松开按键、体力耗尽还是踩陷阱退出，都统一启动冷却恢复协程
            playerMovement.StartRecoverStamina();
        }
    }
}