using System;
using Unity.Netcode;
using ns; // 复用单机 PlayerStateType，保持单机源码零修改

namespace ns.Net
{
    /// <summary>
    /// 玩家当前与场景物体的独占绑定快照（全角色共用这唯一 1 个网络数据结构）
    ///
    /// 【网络知识 1：为什么必须用 struct（值类型）而不是 class（引用类型）？】
    ///   1. 0 GC 与连续内存：NGO 的 NetworkVariable<T> 会将 struct 直接内联存放在变量内部，赋值更新在栈上完成，不产生托管堆垃圾回收。
    ///   2. 强值语义保证脏检查可靠：NetworkVariable 靠“对比新旧值”决定是否发包（脏检查）。如果用 class，
    ///      外部代码改了某个字段但对象地址没变，NGO 根本察觉不到数据变化（极易漏同步）；用 struct 必须整体赋新值，100% 触发同步。
    ///   3. 原子同步防状态撕裂：IsOccupied、StateType、TargetRef 被打包在同一个网络帧里同时抵达客户端，
    ///      从数据结构上彻底消灭“状态变了但物体引用还没到”的错帧 Bug。
    ///
    /// 【网络知识 2：为什么必须实现 IEquatable<T>？】
    ///   NetworkVariable 每次赋值时都会调用 EqualityComparer<T>.Default.Equals(oldValue, newValue) 做脏检查。
    ///   若未实现 IEquatable<T>，会退化到 System.ValueType.Equals(object)，引发两次装箱(Boxing -> 堆分配 GC)
    ///   并可能走反射逐字段比较；实现后编译器直接走强类型直连对比，0 装箱、0 反射、0 GC。
    ///
    /// 【网络知识 3：为什么必须实现 INetworkSerializable？】
    ///   NGO 默认只内置基础类型（int/float/bool/Vector3 等）的序列化器，自定义 struct 必须自己告诉 NGO 如何写入/读取二进制流。
    ///   BufferSerializer<T> 采用“单方法双向读写”设计：发包端(Writer)与收包端(Reader)跑同一套代码，天然杜绝读写顺序错位。
    /// </summary>
    public struct NetOccupationData : INetworkSerializable, IEquatable<NetOccupationData>
    {
        public bool IsOccupied;                  // 是否被占用（序列化占 1 字节）
        public PlayerStateType StateType;        // 绑定驱动的玩家状态（Lift / Hide / Shake）

        // 【网络知识 4：为什么不能直接同步 NetBox 或 Transform，而要用 NetworkObjectReference？】
        //   C# 的对象引用只是本机进程里的内存指针，发给另一台电脑毫无意义。
        //   NetworkObjectReference 是一个纯值类型结构体，网络传输时只发 8 字节的 ulong NetworkObjectId（全网唯一身份证）。
        //   客户端收到后调用 TryGet()，NGO 会在本地 SpawnManager 的全局哈希表里 O(1) 找回对应的本地 NetworkObject 实例。
        public NetworkObjectReference TargetRef;

        // default 会将结构体所有位清零（IsOccupied = false），语义清晰地表达“无占用”
        public static NetOccupationData None => default;

        /// <summary>
        /// NGO 网络二进制序列化入口
        /// 【注意】所有需要同步的字段必须全部写在这里；漏写的字段在远程客户端收到后永远是默认值(0/false)
        /// </summary>
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref IsOccupied);
            serializer.SerializeValue(ref StateType);
            serializer.SerializeValue(ref TargetRef);
        }

        /// <summary>
        /// 强类型值比较（专供 NetworkVariable 脏检查，0 装箱 0 GC）
        /// </summary>
        public bool Equals(NetOccupationData other)
        {
            // 短路优化：只要两边都处于空闲状态，无论残留字段是什么都视为相等，避免无效网络发包
            if (!IsOccupied && !other.IsOccupied) return true;

            return IsOccupied == other.IsOccupied
                && StateType == other.StateType
                && TargetRef.Equals(other.TargetRef);
        }

        // C# 规范：实现 IEquatable<T> 时一并重写 object.Equals 和 GetHashCode，保证集合/字典行为一致
        public override bool Equals(object obj) => obj is NetOccupationData other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(IsOccupied, StateType, TargetRef);
    }
}