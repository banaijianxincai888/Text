
using Unity.Netcode;
using UnityEngine;

namespace ns
{
    /// <summary>
    /// 网络连接状态机调试面板
    /// 只用于开发测试，不属于正式游戏 UI。
    /// </summary>
    public class NetworkConnectionDebugUI : MonoBehaviour
    {
        [SerializeField]
        private NetworkConnectionManager connectionManager;

        private string hostIP = "127.0.0.1";

        private string lastEvent = "Waiting...";

        private void Awake()
        {
            if (connectionManager == null)
                connectionManager = GetComponent<NetworkConnectionManager>();
        }

        private void OnEnable()
        {
            if (connectionManager == null) return;

            connectionManager.OnStateChanged += HandleStateChanged;

            connectionManager.OnRemoteClientConnected += HandleClientConnected;

            connectionManager.OnRemoteClientDisconnected += HandleClientDisconnected;
        }

        private void OnDisable()
        {
            if (connectionManager == null) return;

            connectionManager.OnStateChanged -= HandleStateChanged;

            connectionManager.OnRemoteClientConnected -= HandleClientConnected;

            connectionManager.OnRemoteClientDisconnected -= HandleClientDisconnected;
        }

        private void HandleStateChanged(NetworkConnectionState state)
        {
            lastEvent = $"State Changed: {state}";
        }

        private void HandleClientConnected(ulong clientId)
        {
            lastEvent = $"Remote Client Connected: {clientId}";
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            lastEvent = $"Remote Client Disconnected: {clientId}";
        }

        private void OnGUI()
        {
            if (connectionManager == null) return;

            NetworkManager nm = NetworkManager.Singleton;

            GUILayout.BeginArea(
                new Rect(20, 20, 340, 380),
                GUI.skin.box
            );

            GUILayout.Label("=== Victim Network Debug ===");

            GUILayout.Space(10);

            // 显示当前 FSM 状态
            GUILayout.Label($"FSM State: {connectionManager.CurrentState}");

            if (nm != null)
            {
                string role = nm.IsHost ? "Host"
                    : nm.IsServer ? "Server"
                    : nm.IsClient ? "Client"
                    : "Offline";

                GUILayout.Label($"Network Role: {role}");

                GUILayout.Label($"IsListening: {nm.IsListening}");

                if (nm.IsServer)
                {
                    GUILayout.Label(
                        $"Connected Players: {nm.ConnectedClientsIds.Count} / 2"
                    );
                }
                else if (nm.IsClient)
                {
                    GUILayout.Label($"Local Client ID: {nm.LocalClientId}");
                }
            }

            GUILayout.Space(10);

            GUILayout.Label("Host IP:");

            hostIP = GUILayout.TextField(hostIP);

            GUILayout.Space(5);

            // 仅在离线状态提供创建和加入操作
            if (connectionManager.CurrentState ==
                NetworkConnectionState.Offline)
            {
                if (GUILayout.Button("Create Host", GUILayout.Height(35)))
                {
                    connectionManager.CreateRoom();
                }

                if (GUILayout.Button("Join Room", GUILayout.Height(35)))
                {
                    connectionManager.JoinRoom(hostIP);
                }
            }

            // 连接过程中或已经连接时允许主动退出
            if (connectionManager.CurrentState !=
                    NetworkConnectionState.Offline &&
                connectionManager.CurrentState !=
                    NetworkConnectionState.Disconnecting)
            {
                if (GUILayout.Button("Shutdown", GUILayout.Height(35)))
                {
                    connectionManager.ShutdownConnection();
                }
            }

            GUILayout.Space(10);

            GUILayout.Label("Latest Event:");

            GUILayout.Label(lastEvent);

            GUILayout.EndArea();
        }
    }
}
