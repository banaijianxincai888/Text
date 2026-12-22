namespace ns.Net
{
    /// <summary>
    /// 联机可交互物体统一接口（门、柜子、箱子、战利品、解谜机关均实现此接口）
    /// </summary>
    public interface INetInteractable
    {
       
        /// <summary>
        /// 客户端本地发起交互请求（内部通常校验前置条件后发送 ServerRpc）
        /// </summary>
        void TryInteract(NetPlayerCore interactor);
    }
}