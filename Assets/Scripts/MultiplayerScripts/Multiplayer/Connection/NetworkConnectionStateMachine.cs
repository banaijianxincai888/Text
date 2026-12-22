using UnityEngine;

namespace ns
{
    /// <summary>
    /// 网络连接状态机
    /// 负责状态实例管理和状态转换
    /// </summary>
    public sealed class NetworkConnectionStateMachine
    {
        // ===== 状态实例 =====

        public OfflineState OfflineState { get; }

        public StartingHostState StartingHostState { get; }

        public HostingState HostingState { get; }

        public ConnectingState ConnectingState { get; }

        public ConnectedState ConnectedState { get; }

        public DisconnectingState DisconnectingState { get; }

        // 当前状态
        public NetworkConnectionStateBase CurrentState { get; private set; }

        // Client 加入房间时需要连接的目标 IP
        public string TargetHostIP { get; set; }

        private readonly NetworkConnectionManager manager;

        public NetworkConnectionStateMachine(NetworkConnectionManager manager)
        {
            this.manager = manager;

            // 显式注册状态
            OfflineState = new OfflineState(manager, this);
            StartingHostState = new StartingHostState(manager, this);
            HostingState = new HostingState(manager, this);
            ConnectingState = new ConnectingState(manager, this);
            ConnectedState = new ConnectedState(manager, this);
            DisconnectingState = new DisconnectingState(manager, this);

            // 初始化进入 Offline
            ChangeState(OfflineState);
        }

        /// <summary>
        /// 状态切换
        /// </summary>
        public void ChangeState(NetworkConnectionStateBase nextState)
        {
            if (nextState == null)
            {
                Debug.LogError("不能切换到空状态！");
                return;
            }

            // 防止重复进入同一个状态
            if (ReferenceEquals(CurrentState, nextState))
                return;

            // 退出原状态
            CurrentState?.Exit();

            // 保存新状态
            CurrentState = nextState;

            Debug.Log($"网络状态切换：{CurrentState.StateId}");

            // 进入新状态
            CurrentState.Enter();

            // 通知外部 UI 等模块
            manager.NotifyStateChanged(CurrentState.StateId);
        }
    }
}

