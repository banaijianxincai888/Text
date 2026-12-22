using System.Collections.Generic;
using UnityEngine;
using ns; // 复用单机 ItemSO

namespace ns.Net
{
    /// <summary>
    /// 联机物品静态配置表（Project 窗口右键 Create -> Net -> Item Database 创建）
    /// 【网络知识】ScriptableObject 是本机资产引用，无法直接走网络序列化。
    ///   Host 与所有客户端共用同一份配置表，网络层只传 2 字节的 short 下标 (ItemId)，
    ///   客户端收到下标后本地 O(1) 查回 ItemSO 读取图标、名字、音效。
    /// </summary>
    [CreateAssetMenu(fileName = "NetItemDatabase", menuName = "Net/Item Database")]
    public class NetItemDatabaseSO : ScriptableObject
    {
        public const short EmptyItemId = -1;

        [Tooltip("依次拖入所有可拾取的 ItemSO；联机打包后切勿调整已有物品的顺序")]
        public List<ItemSO> items = new();

        private Dictionary<ItemSO, short> reverseLookup;

        private void OnEnable()
        {
            RebuildLookup();
        }

        public void RebuildLookup()
        {
            reverseLookup = new Dictionary<ItemSO, short>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && !reverseLookup.ContainsKey(items[i]))
                {
                    reverseLookup[items[i]] = (short)i;
                }
            }
        }

        public short GetItemId(ItemSO item)
        {
            if (item == null) return EmptyItemId;
            if (reverseLookup == null || reverseLookup.Count != items.Count) RebuildLookup();

            return reverseLookup.TryGetValue(item, out short id) ? id : EmptyItemId;
        }

        public ItemSO GetItemById(short itemId)
        {
            if (itemId < 0 || itemId >= items.Count) return null;
            return items[itemId];
        }
    }
}