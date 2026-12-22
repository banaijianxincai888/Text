
using UnityEngine;

namespace ns
{
    public class OfflineState : NetworkConnectionStateBase
    {
        public OfflineState(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
            : base(manager, stateMachine)
        {
        }

        public override NetworkConnectionState StateId =>
            NetworkConnectionState.Offline;

        /// <summary>
        /// 接收到创建房间请求
        /// </summary>
        public override void CreateRoom()
        {
            ChangeState(stateMachine.StartingHostState);
        }

        /// <summary>
        /// 接收到加入房间请求
        /// </summary>
        public override void JoinRoom(string hostIP)
        {
            if (string.IsNullOrWhiteSpace(hostIP))
            {
                Debug.LogError("Host IP 不能为空！");
                return;
            }

            // 保存 Client 的连接目标
            stateMachine.TargetHostIP = hostIP.Trim();

            ChangeState(stateMachine.ConnectingState);
        }
    }
}
