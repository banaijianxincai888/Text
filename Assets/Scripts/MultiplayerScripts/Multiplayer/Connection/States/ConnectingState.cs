
using UnityEngine;

namespace ns
{
    public class ConnectingState : NetworkConnectionStateBase
    {
        public ConnectingState(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
            : base(manager, stateMachine)
        {
        }

        public override NetworkConnectionState StateId =>
            NetworkConnectionState.Connecting;

        public override void Enter()
        {
            Debug.Log($"正在连接 Host：{stateMachine.TargetHostIP}");

            if (!manager.TryStartClient(stateMachine.TargetHostIP))
            {
                Debug.LogError("Client 启动失败！");
                ChangeState(stateMachine.OfflineState);
            }
        }

        /// <summary>
        /// Client 成功连接 Host
        /// </summary>
        public override void OnClientConnected(ulong clientId)
        {
            // 仅处理本机 Client 的连接成功事件
            if (NetworkManager.IsServer ||
                clientId != NetworkManager.LocalClientId)
                return;

            Debug.Log("成功加入 Host 房间！");

            ChangeState(stateMachine.ConnectedState);
        }

        /// <summary>
        /// 连接失败或连接过程中断开
        /// </summary>
        public override void OnClientDisconnected(ulong clientId)
        {
            if (NetworkManager.IsServer ||
                clientId != NetworkManager.LocalClientId)
                return;

            Debug.LogError(
                $"连接 Host 失败：{NetworkManager.DisconnectReason}");

            ChangeState(stateMachine.OfflineState);
        }

        /// <summary>
        /// Client 网络生命周期结束
        /// </summary>
        public override void OnClientStopped(bool isHost)
        {
            if (!isHost)
                ChangeState(stateMachine.OfflineState);
        }

        public override void Shutdown()
        {
            ChangeState(stateMachine.DisconnectingState);
        }
    }
}
