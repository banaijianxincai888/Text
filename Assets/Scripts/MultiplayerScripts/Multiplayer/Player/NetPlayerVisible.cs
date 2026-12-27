using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ns.Net
{
    /// <summary>
    /// 玩家携带挂载点枚举（不同物品各自对应不同的挂载位置与模型）
    /// 后续新增携带物时，在此追加枚举并在 NetPlayer 的 Visuals 节点下摆好对应子物体即可
    /// </summary>
    public enum PlayerMountType : byte
    {
        CarryBox = 0, // 双手抱箱子（对应原 carryBoxVisual）
        // CarryBarrel = 1,
        // RightHand   = 2,
    }

    /// <summary>
    /// 联机玩家视觉与挂点管理器（纯本地组件，无需继承 NetworkBehaviour）
    /// 共用 1 个丢弃点 + 按枚举区分各自预先摆好的挂载点（直接 SetActive，无额外 Prefab 与 Instantiate 开销）
    /// </summary>
    public class NetPlayerVisible : MonoBehaviour
    {
        [Serializable]
        public struct MountBinding
        {
            public PlayerMountType type;
            public GameObject visualNode; // 直接拖入 NetPlayer 下摆好位置与模型的子物体
        }

        [Header("First-Person Head Visibility")]
        [SerializeField] private Renderer[] headRenderers;

        [Header("Shared Drop Point (所有可丢物品共用)")]
        [SerializeField] private Transform dropPoint;

        [Header("Per-Item Mount Points (不同物品各自独立挂载点)")]
        [SerializeField] private MountBinding[] mounts;

        private readonly Dictionary<PlayerMountType, GameObject> mountMap = new();
        private readonly HashSet<PlayerMountType> warnedMissingMounts = new();

        /// <summary>所有物品共用的丢弃点（未配置时安全回退到角色节点）</summary>
        public Transform DropPoint => dropPoint != null ? dropPoint : transform;

        private void Awake()
        {
            mountMap.Clear();
            if (mounts == null) return;

            for (int i = 0; i < mounts.Length; i++)
            {
                MountBinding binding = mounts[i];
                if (binding.visualNode == null) continue;

                if (!mountMap.TryAdd(binding.type, binding.visualNode))
                {
                    Debug.LogWarning($"[NetPlayerVisuals] 挂载点 {binding.type} 重复配置，已忽略多余项。", this);
                    continue;
                }

                // 防御性初始化：确保开局全部隐藏
                binding.visualNode.SetActive(false);
            }
        }

        public void SetLocalHeadShadowsOnly(bool shadowsOnly)
        {
            if (headRenderers == null) return;

            ShadowCastingMode mode = shadowsOnly
                ? ShadowCastingMode.ShadowsOnly
                : ShadowCastingMode.On;

            for (int i = 0; i < headRenderers.Length; i++)
            {
                if (headRenderers[i] != null)
                    headRenderers[i].shadowCastingMode = mode;
            }
        }

        /// <summary>
        /// 开关指定挂载点（由物品的 OnClientBound / OnClientUnbound 在全端驱动）
        /// </summary>
        public void SetMountActive(PlayerMountType type, bool active)
        {
            if (mountMap.TryGetValue(type, out GameObject node) && node != null)
            {
                node.SetActive(active);
                return;
            }

            if (active && warnedMissingMounts.Add(type))
            {
                Debug.LogWarning($"[NetPlayerVisuals] 未配置挂载点 {type}，请在 NetPlayerVisuals 面板绑定。", this);
            }
        }

        /// <summary>角色销毁或重置时一键隐藏所有挂载点</summary>
        public void ClearAllVisuals()
        {
            foreach (GameObject node in mountMap.Values)
            {
                if (node != null) node.SetActive(false);
            }
        }
    }
}