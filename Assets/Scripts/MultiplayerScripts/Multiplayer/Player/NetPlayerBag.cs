using System;
using Unity.Netcode;
using UnityEngine;
using ns; // 复用单机 ItemSO

namespace ns.Net
{
    /// <summary>
    /// 服务端权威个人背包数据层（挂在 NetPlayer 预制体根节点）
    /// 职责：替代单机 BagManager 中“数据存储与增删查”的职责，支持多人独立背包与服务端权威校验
    /// </summary>
    public class NetPlayerBag : NetworkBehaviour
    {
        [Header("Bag Config")]
        public NetItemDatabaseSO itemDatabase;
        [Tooltip("请与场景中 NetBagUI.slots 数组长度保持一致")]
        public int slotCount = 4;

        public event Action OnLocalBagChanged;

        private NetworkList<NetBagSlotData> slots;

        public int SlotCount => slots != null ? slots.Count : 0;

        // 【改动点 1】在 OnLocalBagChanged 下方新增满包事件
        public event Action OnLocalBagFull;

      

        private void Awake()
        {
            // ReadPermission.Owner：仅同步给 Server 与该玩家本人，省带宽且防他人窥探背包
            slots = new NetworkList<NetBagSlotData>(
                null,
                NetworkVariableReadPermission.Owner,
                NetworkVariableWritePermission.Server
            );
        }

        public override void OnNetworkSpawn()
        {
            // Server 初始化固定数量的空槽位，保证槽位下标与 BagSlot[] 一一对齐
            if (IsServer && slots.Count == 0)
            {
                for (int i = 0; i < slotCount; i++)
                {
                    slots.Add(NetBagSlotData.Empty);
                }
            }

            if (IsOwner)
            {
                slots.OnListChanged += HandleListChanged;
                OnLocalBagChanged?.Invoke();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsOwner && slots != null)
            {
                slots.OnListChanged -= HandleListChanged;
            }
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            slots?.Dispose();
        }

        /// <summary>
        /// 供客户端本地快速预检失败时调用（0 网络延迟，不发无意义 RPC）
        /// </summary>
        public void NotifyLocalBagFull()
        {
            if (IsOwner)
            {
                OnLocalBagFull?.Invoke();
            }
        }

        /// <summary>
        /// 【网络知识】NetPlayerBag 挂在玩家预制体上，天然拥有该玩家的 OwnerClientId，
        /// 直接用 [Rpc(SendTo.Owner)] 即可精准单播给背包主人，连 RpcTarget.Single 都省了
        /// </summary>
        [Rpc(SendTo.Owner)]
        private void NotifyBagFullOwnerRpc()
        {
            OnLocalBagFull?.Invoke();
        }

        private void HandleListChanged(NetworkListEvent<NetBagSlotData> changeEvent)
        {
            OnLocalBagChanged?.Invoke();
        }

        // ============================================================
        // 只读查询接口（Owner 本地 UI 与 Server 交互校验共用）
        // ============================================================

        public NetBagSlotData GetSlot(int index)
        {
            if (slots == null || index < 0 || index >= slots.Count)
                return NetBagSlotData.Empty;
            return slots[index];
        }

        public ItemSO GetItemAt(int index)
        {
            if (itemDatabase == null) return null;
            NetBagSlotData slot = GetSlot(index);
            return slot.IsEmpty ? null : itemDatabase.GetItemById(slot.ItemId);
        }

        /// <summary>
        /// 对应单机 BagManager.CheckitemSOCount：统计当前背包内指定道具总数
        /// </summary>
        public int GetItemCount(ItemSO item)
        {
            if (item == null || itemDatabase == null || slots == null) return 0;
            short targetId = itemDatabase.GetItemId(item);
            if (targetId == NetItemDatabaseSO.EmptyItemId) return 0;

            int total = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].ItemId == targetId)
                    total += slots[i].Quantity;
            }
            return total;
        }

        public bool HasItem(ItemSO item, int requiredAmount = 1)
        {
            return requiredAmount > 0 && GetItemCount(item) >= requiredAmount;
        }

        /// <summary>
        /// 严格按 ItemSO.maxCount 校验背包剩余总容量（对应单机 IsBagFull 的反逻辑）
        /// </summary>
        public bool CanAddItem(ItemSO item, int amount = 1)
        {
            if (item == null || amount <= 0 || itemDatabase == null || slots == null) return false;

            short targetId = itemDatabase.GetItemId(item);
            if (targetId == NetItemDatabaseSO.EmptyItemId) return false;

            int maxStack = Mathf.Max(1, item.maxCount);
            int availableSpace = 0;

            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].IsEmpty)
                {
                    availableSpace += maxStack;
                }
                else if (slots[i].ItemId == targetId && slots[i].Quantity < maxStack)
                {
                    availableSpace += (maxStack - slots[i].Quantity);
                }

                if (availableSpace >= amount) return true;
            }

            return false;
        }

        // ============================================================
        // Server 权威增删接口（供 NetLoot / NetDecryption / 换电池调用）
        // ============================================================

        /// <summary>
        /// 对应单机 BagManager.AddItem：优先堆叠未满槽位，再写入空槽；装不下则整体拒绝
        /// </summary>
        public bool ServerAddItem(ItemSO item, int amount = 1, bool notifyIfFull = true)
        {
            if (!IsServer || item == null || amount <= 0 || itemDatabase == null || slots == null)
                return false;

            short targetId = itemDatabase.GetItemId(item);
            if (targetId == NetItemDatabaseSO.EmptyItemId)
            {
                Debug.LogWarning($"[NetPlayerBag] ItemSO '{item.name}' 未注册到 NetItemDatabaseSO！");
                return false;
            }

            if (!CanAddItem(item, amount))
            {
                if (notifyIfFull)
                {
                    NotifyBagFullOwnerRpc();
                }
                return false;
            }

            int maxStack = Mathf.Max(1, item.maxCount);
            int remaining = amount;



            // 1. 优先填满同款未满槽位
            if (maxStack > 1)
            {
                for (int i = 0; i < slots.Count && remaining > 0; i++)
                {
                    if (slots[i].ItemId == targetId && slots[i].Quantity < maxStack)
                    {
                        int add = Mathf.Min(maxStack - slots[i].Quantity, remaining);
                        NetBagSlotData updated = slots[i];
                        updated.Quantity += add;
                        slots[i] = updated;
                        remaining -= add;
                    }
                }
            }

            // 2. 剩余数量写入空槽位
            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (slots[i].IsEmpty)
                {
                    int add = Mathf.Min(maxStack, remaining);
                    slots[i] = new NetBagSlotData
                    {
                        ItemId = targetId,
                        Quantity = add
                    };
                    remaining -= add;
                }
            }

            return true;
        }

        /// <summary>
        /// 对应单机 BagManager.UseItem：跨槽位原子扣除指定数量道具
        /// </summary>
        public bool ServerConsumeItem(ItemSO item, int amount = 1)
        {
            if (!IsServer || item == null || amount <= 0 || !HasItem(item, amount)) return false;

            short targetId = itemDatabase.GetItemId(item);
            int remaining = amount;

            for (int i = 0; i < slots.Count && remaining > 0; i++)
            {
                if (slots[i].ItemId != targetId) continue;

                NetBagSlotData slot = slots[i];
                int take = Mathf.Min(slot.Quantity, remaining);
                slot.Quantity -= take;
                remaining -= take;

                slots[i] = slot.Quantity <= 0 ? NetBagSlotData.Empty : slot;
            }

            return true;
        }
    }
}