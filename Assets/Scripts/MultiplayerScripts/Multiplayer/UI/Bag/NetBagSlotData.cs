using System;
using Unity.Netcode;

namespace ns.Net
{
    /// <summary>
    /// 单个背包槽位网络同步快照
    /// 【网络知识】NetworkList<T> 底层基于 NativeList 非托管内存实现 0 GC 增量同步，
    ///   因此元素 T 必须是纯 unmanaged 值类型 struct（不能含 string / class），且实现 IEquatable 与 INetworkSerializable。
    /// </summary>
    public struct NetBagSlotData : INetworkSerializable, IEquatable<NetBagSlotData>
    {
        public short ItemId; // -1 表示空格子（2 字节）
        public int Quantity; // 堆叠数量（4 字节）

        public bool IsEmpty => ItemId == NetItemDatabaseSO.EmptyItemId || Quantity <= 0;

        public static NetBagSlotData Empty => new()
        {
            ItemId = NetItemDatabaseSO.EmptyItemId,
            Quantity = 0
        };

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ItemId);
            serializer.SerializeValue(ref Quantity);
        }

        public bool Equals(NetBagSlotData other)
        {
            if (IsEmpty && other.IsEmpty) return true;
            return ItemId == other.ItemId && Quantity == other.Quantity;
        }

        public override bool Equals(object obj) => obj is NetBagSlotData other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(ItemId, Quantity);
    }
}