
using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace ns
{
    /// <summary>
    /// Victim 网络连接管理器
    /// 负责连接请求入口、NGO 事件转发和 Transport 操作
    /// </summary>
    public class NetworkConnectionManager : MonoBehaviour
    {
        [Header("Network Components")]

        [SerializeField]
        private NetworkManager networkManager;

        [SerializeField]
        private UnityTransport transport;

        [Header("Connection Settings")]

        [SerializeField, Range(1, 65535)]
        private int port = 7777;

        [SerializeField]
        private  Transform clientPlayerSpawnTransform;

        public Transform ClientPlayerSpawnTransform => clientPlayerSpawnTransform;

        public GameObject PlayerPrefab;



        private NetworkConnectionStateMachine stateMachine;



        // 当前状态，供 UI / Inspector 读取
        public NetworkConnectionState CurrentState = NetworkConnectionState.Offline;

        internal NetworkManager NetManager => networkManager;

        // ===== 对外事件 =====

        public event Action<NetworkConnectionState> OnStateChanged;

        public event Action<ulong> OnRemoteClientConnected;

        public event Action<ulong> OnRemoteClientDisconnected;

        private void Awake()
        {
            // 获取组件
            if (networkManager == null)
                networkManager = GetComponent<NetworkManager>();

            if (transport == null)
                transport = GetComponent<UnityTransport>();

            // 检查依赖
            if (networkManager == null || transport == null)
            {
                Debug.LogError("NetworkManager 或 UnityTransport 未配置！");
                enabled = false;
                return;
            }

            if (networkManager.NetworkConfig.NetworkTransport != transport)
            {
                Debug.LogError("NetworkManager 没有正确引用 UnityTransport！");
                enabled = false;
                return;
            }

            // 创建状态机
            stateMachine = new NetworkConnectionStateMachine(this);
        }

        private void OnEnable()
        {
            if (networkManager == null) return;

            // 统一连接事件
            networkManager.OnConnectionEvent += HandleConnectionEvent;

            // 服务器生命周期
            networkManager.OnServerStarted += HandleServerStarted;
            networkManager.OnServerStopped += HandleServerStopped;

            // 客户端生命周期
            networkManager.OnClientStopped += HandleClientStopped;

            // 网络传输故障
            networkManager.OnTransportFailure += HandleTransportFailure;
        }

        private void OnDisable()
        {
            if (networkManager == null) return;

            networkManager.OnConnectionEvent -= HandleConnectionEvent;

            networkManager.OnServerStarted -= HandleServerStarted;
            networkManager.OnServerStopped -= HandleServerStopped;

            networkManager.OnClientStopped -= HandleClientStopped;

            networkManager.OnTransportFailure -= HandleTransportFailure;
        }

        // ==================================================
        // 对外接口：连接请求
        // ==================================================

        /// <summary>
        /// 创建房间
        /// </summary>
        public void CreateRoom()
        {
            stateMachine?.CurrentState.CreateRoom();
        }

        /// <summary>
        /// 加入指定 IP 的房间
        /// </summary>
        public void JoinRoom(string hostIP)
        {
            stateMachine?.CurrentState.JoinRoom(hostIP);
        }

        /// <summary>
        /// 退出当前房间
        /// </summary>
        public void ShutdownConnection()
        {
            stateMachine?.CurrentState.Shutdown();
        }

        // ==================================================
        // Transport 操作：仅供具体状态调用
        // ==================================================

        /// <summary>
        /// 配置 Transport 并启动 Host
        /// </summary>
        internal bool TryStartHost()
        {
            if (!CanStartNetwork())
                return false;

            try
            {
                // 本机监听所有网络接口
                transport.SetConnectionData(
                    "127.0.0.1",
                    (ushort)port,
                    "0.0.0.0"
                );

                return networkManager.StartHost();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
        }

        /// <summary>
        /// 配置目标 IP 并启动 Client
        /// </summary>
        internal bool TryStartClient(string hostIP)
        {
            if (!CanStartNetwork())
                return false;

            if (string.IsNullOrWhiteSpace(hostIP))
                return false;

            try
            {
                transport.SetConnectionData(
                    hostIP,
                    (ushort)port
                );

                return networkManager.StartClient();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }
        }

        /// <summary>
        /// 请求 NGO 关闭网络会话
        /// </summary>
        internal void ShutdownTransport()
        {
            if (networkManager != null && networkManager.IsListening)
            {
                networkManager.Shutdown();
            }
        }

        private bool CanStartNetwork()
        {
            if (networkManager == null || transport == null)
                return false;

            if (networkManager.IsListening)
            {
                Debug.LogWarning("当前已经存在网络连接！");
                return false;
            }

            if (port < 1 || port > 65535)
                return false;

            return true;
        }

        // ==================================================
        // NGO 生命周期事件：转发给当前状态
        // ==================================================

        private void HandleConnectionEvent(
            NetworkManager manager,
            ConnectionEventData eventData)
        {
            if (stateMachine == null) return;

            switch (eventData.EventType)
            {
                case ConnectionEvent.ClientConnected:

                    stateMachine.CurrentState.OnClientConnected(
                        eventData.ClientId
                    );
                    break;

                case ConnectionEvent.ClientDisconnected:

                    stateMachine.CurrentState.OnClientDisconnected(
                        eventData.ClientId
                    );
                    break;
            }
        }

        private void HandleServerStarted()
        {
            stateMachine?.CurrentState.OnServerStarted();
        }

        private void HandleServerStopped(bool isHost)
        {
            stateMachine?.CurrentState.OnServerStopped(isHost);
        }

        private void HandleClientStopped(bool isHost)
        {
            stateMachine?.CurrentState.OnClientStopped(isHost);
        }

        private void HandleTransportFailure()
        {
            stateMachine?.CurrentState.OnTransportFailure();
        }

        // ==================================================
        // 通知其他模块
        // ==================================================

        internal void NotifyStateChanged(NetworkConnectionState state)
        {
            OnStateChanged?.Invoke(state);
        }

        internal void NotifyRemoteClientConnected(ulong clientId)
        {
            OnRemoteClientConnected?.Invoke(clientId);
        }

        internal void NotifyRemoteClientDisconnected(ulong clientId)
        {
            OnRemoteClientDisconnected?.Invoke(clientId);
        }
    }
}
