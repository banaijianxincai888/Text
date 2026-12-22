namespace ns.Net
{
    /// <summary>
    /// 陷阱类独占互动体专属协议（ISP 接口隔离，与 INetHideoutOccupiable 对称）
    /// 输入层调用 TryHandleExitTrap，状态机驱动 TickEscapeDecay 并只读 EscapeProgress 渲染 UI
    /// </summary>
    public interface INetTrapOccupiable : INetOccupiable
    {
        /// <summary>当前本机挣脱进度（0~1，纯只读数据，供 ShakeState 单向推给 HUD）</summary>
        float EscapeProgress { get; }

        /// <summary>由 NetPlayerInputEvent 在 Owner 端按下挣脱键时直接分发调用</summary>
        void TryHandleExitTrap(NetPlayerCore player);

        /// <summary>由 NetPlayerShakeState.UpdateState 每帧驱动进度回落衰减</summary>
        void TickEscapeDecay(float deltaTime);
    }
}