namespace ns.Net
{
    /// <summary>
    /// 联机 AI 子模块统一协议（镜像 INetPlayerHUD）
    /// 全端视听模块（音效、追击 BGM 监听、特效等）直接实现此接口
    /// </summary>
    public interface INetEnemyModule
    {
        /// <summary>敌人 NetworkSpawn 完成时由 NetEnemyCore 统一回调</summary>
        void OnEnemySpawned(NetEnemyCore core);

        /// <summary>敌人 NetworkDespawn 销毁时由 NetEnemyCore 成对回调，用于解绑事件</summary>
        void OnEnemyDespawned(NetEnemyCore core);
    }
}

