using System;
using System.Collections.Generic;

namespace ns.Net
{
    /// <summary>
    /// 联机 AI 纯 C# 泛型黑板（不继承 MonoBehaviour，0 业务耦合，严格满足 OCP）
    /// 感知模块/外部物体写入事实对象，行为树节点按类型读取，彻底消灭散落布尔值与魔法字符串
    /// </summary>
    public sealed class NetEnemyBlackboard
    {
        private readonly Dictionary<Type, object> facts = new(8);

        public void Set<T>(T fact) where T : class
        {
            if (fact == null) facts.Remove(typeof(T));
            else facts[typeof(T)] = fact;
        }

        public bool TryGet<T>(out T fact) where T : class
        {
            if (facts.TryGetValue(typeof(T), out object raw) && raw is T typed)
            {
                fact = typed;
                return true;
            }
            fact = null;
            return false;
        }

        /// <summary>获取或创建可原地复用的事实对象（高频感知刷新严格 0 GC）</summary>
        public T GetOrCreate<T>() where T : class, new()
        {
            if (!TryGet(out T fact))
            {
                fact = new T();
                facts[typeof(T)] = fact;
            }
            return fact;
        }

        public bool Has<T>() where T : class => facts.ContainsKey(typeof(T));

        public void Remove<T>() where T : class => facts.Remove(typeof(T));

        /// <summary>引用比对安全移除：防止 A 门的 OnTriggerExit 误删 B 门刚写入的阻挡事实</summary>
        public void RemoveIfMatch<T>(T expected) where T : class
        {
            if (TryGet(out T current) && ReferenceEquals(current, expected))
                facts.Remove(typeof(T));
        }

        public void Clear() => facts.Clear();
    }
}