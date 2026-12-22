
using UnityEngine;

namespace ns
{
    public class ConnectedState : NetworkConnectionStateBase
    {
        public ConnectedState(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
            : base(manager, stateMachine)
        {
        }

        public override NetworkConnectionState StateId =>
            NetworkConnectionState.Connected;

        public override void Enter()
        {
            Debug.Log("Client 已连接，可以进入多人游戏。");
        }

        /// <summary>
        /// 已连接 Client 与 Host 断开
        /// </summary>
        public override void OnClientDisconnected(ulong clientId)
        {
            if (NetworkManager.IsServer ||
                clientId != NetworkManager.LocalClientId)
                return;

            Debug.LogWarning("与 Host 的连接已断开。");

            ChangeState(stateMachine.OfflineState);
        }

        /// <summary>
        /// Client 停止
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
