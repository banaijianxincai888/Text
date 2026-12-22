
using UnityEngine;

namespace ns
{
    public class StartingHostState : NetworkConnectionStateBase
    {
        public StartingHostState(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
            : base(manager, stateMachine)
        {
        }

        public override NetworkConnectionState StateId =>
            NetworkConnectionState.StartingHost;

        public override void Enter()
        {
            Debug.Log("正在启动 Host...");

            // 连接启动失败时回到 Offline
            if (!manager.TryStartHost())
            {
                Debug.LogError("Host 启动失败！");
                ChangeState(stateMachine.OfflineState);
            }
        }

        /// <summary>
        /// NGO 确认服务器已经启动
        /// </summary>
        public override void OnServerStarted()
        {
            Debug.Log("Host 服务器启动成功！");

            ChangeState(stateMachine.HostingState);
        }

        /// <summary>
        /// Host 启动过程中被关闭
        /// </summary>
        public override void OnServerStopped(bool isHost)
        {
            ChangeState(stateMachine.OfflineState);
        }

        public override void Shutdown()
        {
            ChangeState(stateMachine.DisconnectingState);
        }
    }
}
