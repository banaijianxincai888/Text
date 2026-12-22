
using Unity.Netcode;
using UnityEngine;

namespace ns
{
    /// <summary>
    /// 网络连接状态枚举
    /// </summary>
    public enum NetworkConnectionState
    {
        Offline,
        StartingHost,
        Hosting,
        Connecting,
        Connected,
        Disconnecting
    }

    /// <summary>
    /// 网络连接状态抽象基类
    /// 所有具体连接状态都继承此类
    /// </summary>
    public abstract class NetworkConnectionStateBase
    {
        protected readonly NetworkConnectionManager manager;
        protected readonly NetworkConnectionStateMachine stateMachine;

        protected NetworkManager NetworkManager => manager.NetManager;

        protected NetworkConnectionStateBase(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
        {
            this.manager = manager;
            this.stateMachine = stateMachine;
        }

        /// <summary>
        /// 当前状态对应的枚举
        /// </summary>
        public abstract NetworkConnectionState StateId { get; }

        // ===== 状态生命周期 =====

        public virtual void Enter() { }

        public virtual void Exit() { }

        // ===== 外部操作请求 =====

        public virtual void CreateRoom()
        {
            Debug.LogWarning($"当前状态 {StateId} 不允许创建房间。");
        }

        public virtual void JoinRoom(string hostIP)
        {
            Debug.LogWarning($"当前状态 {StateId} 不允许加入房间。");
        }

        public virtual void Shutdown()
        {
            Debug.LogWarning($"当前状态 {StateId} 不允许执行退出操作。");
        }

        // ===== NGO 生命周期事件 =====

        public virtual void OnServerStarted() { }

        public virtual void OnServerStopped(bool isHost) { }

        public virtual void OnClientStopped(bool isHost) { }

        public virtual void OnClientConnected(ulong clientId) { }

        public virtual void OnClientDisconnected(ulong clientId) { }

        public virtual void OnTransportFailure()
        {
            Debug.LogError($"网络传输发生故障，当前状态：{StateId}");
        }

        /// <summary>
        /// 统一的状态转换入口
        /// </summary>
        protected void ChangeState(NetworkConnectionStateBase nextState)
        {
            stateMachine.ChangeState(nextState);
        }
    }
}
