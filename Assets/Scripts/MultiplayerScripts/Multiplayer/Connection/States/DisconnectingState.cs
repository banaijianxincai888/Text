
namespace ns
{
    public class DisconnectingState : NetworkConnectionStateBase
    {
        public DisconnectingState(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
            : base(manager, stateMachine)
        {
        }

        public override NetworkConnectionState StateId =>
            NetworkConnectionState.Disconnecting;

        public override void Enter()
        {
            // 如果网络已经停止，直接回到 Offline
            if (!NetworkManager.IsListening)
            {
                ChangeState(stateMachine.OfflineState);
                return;
            }

            // 请求 NGO 关闭网络会话
            manager.ShutdownTransport();
        }

        /// <summary>
        /// Host 服务器关闭完成
        /// </summary>
        public override void OnServerStopped(bool isHost)
        {
            ChangeState(stateMachine.OfflineState);
        }

        /// <summary>
        /// 普通 Client 关闭完成
        /// </summary>
        public override void OnClientStopped(bool isHost)
        {
            if (!isHost)
                ChangeState(stateMachine.OfflineState);
        }
    }
}
