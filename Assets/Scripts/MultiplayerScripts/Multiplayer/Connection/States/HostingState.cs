using System;
using Unity.Netcode;
using UnityEngine;

namespace ns
{
    public class HostingState : NetworkConnectionStateBase
    {
        public HostingState(
            NetworkConnectionManager manager,
            NetworkConnectionStateMachine stateMachine)
            : base(manager, stateMachine)
        {
        }

        public override NetworkConnectionState StateId =>
            NetworkConnectionState.Hosting;

        public override void Enter()
        {
            Debug.Log("Host 已进入运行状态，等待玩家加入。");
            // 只需要在这里为 Host 自己生成玩家
            SpawnPlayer(NetworkManager.LocalClientId);

            // 删除了 NetworkManager.OnClientConnectedCallback += HandleClientConnected;
        }

        public override void Exit()
        {
            // 删除了 NetworkManager.OnClientConnectedCallback -= HandleClientConnected;
        }

        /// <summary>
        /// 核心生成逻辑
        /// </summary>
        private void SpawnPlayer(ulong clientId)
        {
            if (manager.PlayerPrefab == null)
            {
                Debug.LogError("未配置 PlayerPrefab，无法生成玩家！");
                return;
            }

            // 获取生成位置
            Vector3 spawnPos = Vector3.zero;
            Quaternion spawnRot = Quaternion.identity;
            if (manager.ClientPlayerSpawnTransform != null)
            {
                spawnPos = manager.ClientPlayerSpawnTransform.position;
                spawnRot = manager.ClientPlayerSpawnTransform.rotation;
            }

            // 实例化并生成到网络中
            GameObject playerInstance = GameObject.Instantiate(manager.PlayerPrefab, spawnPos, spawnRot);
            NetworkObject networkObject = playerInstance.GetComponent<NetworkObject>();

            if (networkObject != null)
            {
                // 将其绑定为对应客户端的玩家对象
                networkObject.SpawnAsPlayerObject(clientId);
                Debug.Log($"已为客户端 {clientId} 在 {spawnPos} 生成玩家。");
            }
            else
            {
                Debug.LogError("PlayerPrefab 上没有挂载 NetworkObject 组件！");
            }
        }

        /// <summary>
        /// Host 收到玩家连接事件（由 Manager 统一转发而来）
        /// </summary>
        public override void OnClientConnected(ulong clientId)
        {
            // 排除 Host 自己
            if (clientId == NetworkManager.LocalClientId)
                return;

            Debug.Log($"远程玩家加入，ClientId：{clientId}");

            // 在这里执行远程玩家的生成
            SpawnPlayer(clientId);

            // 通知其他模块
            manager.NotifyRemoteClientConnected(clientId);
        }

        /// <summary>
        /// Host 收到玩家断开事件
        /// </summary>
        public override void OnClientDisconnected(ulong clientId)
        {
            if (clientId == NetworkManager.LocalClientId)
                return;

            Debug.Log($"远程玩家离开，ClientId：{clientId}");

            manager.NotifyRemoteClientDisconnected(clientId);
        }

        /// <summary>
        /// Host 服务器停止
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