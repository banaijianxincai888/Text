namespace ns.Net
{
    /// <summary>
    /// 联机本地 HUD 子面板统一生命周期协议
    /// 所有与本机玩家强绑定的纯表现层 UI（背包、准星、体力、挣脱条、死亡面板）均实现本接口，
    /// 由 NetUIManager 自动扫描并驱动绑定/解绑，消灭各面板里的 NetPlayerCore.Local 轮询判空。
    /// </summary>
    public interface INetPlayerHUD
    {
        /// <summary>本机玩家 Spawn 就绪时调用：订阅该玩家身上的数据/事件并初始化画面</summary>
        void BindLocalPlayer(NetPlayerCore localPlayer);

        /// <summary>本机玩家退房/断线销毁时调用：严格成对解绑事件、注销弹窗并重置 UI</summary>
        void UnbindLocalPlayer(NetPlayerCore localPlayer);
    }
}