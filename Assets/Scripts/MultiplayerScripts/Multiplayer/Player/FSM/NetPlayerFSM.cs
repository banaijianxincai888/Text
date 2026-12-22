using System;
using System.Collections.Generic;
using System.Reflection;
using ns;

namespace ns.Net
{
    /// <summary>
    /// 联机玩家有限状态机调度器（纯 C# 类，不继承 MonoBehaviour，玩家预制体零新增脚本）
    ///
    /// 【网络架构说明：Owner 权威状态机 + NetworkVariable 状态广播】
    ///   - 本状态机只在拥有角色控制权的 IsOwner 客户端 Tick 运行，远程代理(Proxy)完全不跑状态机。
    ///   - 每次状态切换时，通过 onStateChanged 回调把新状态写入 Owner 可写的 core.CurrentState（NetworkVariable），
    ///     自动同步给 Host/Server（供后续服务端 AI 行为树判断玩家姿态）及其他客户端。
    ///   - 动画参数则由 Owner 端状态类写入 Animator，通过 Owner 权威的 NetworkAnimator 自动同步给全员。
    /// </summary>
    public class NetPlayerFSM
    {
        /// <summary>
        /// 扁平化状态注册条目（readonly struct：连续内存存储、不可变、遍历 0 GC）
        /// 替代旧版嵌套 Dictionary<Trigger, Dictionary<Type, State>>，彻底消除冗余字典分配
        /// </summary>
        private readonly struct StateEntry
        {
            public readonly PlayerStateType Type;
            public readonly NetPlayerStateTriggerBase Trigger;
            public readonly NetPlayerStateBase State;

            public StateEntry(PlayerStateType type, NetPlayerStateTriggerBase trigger, NetPlayerStateBase state)
            {
                Type = type;
                Trigger = trigger;
                State = state;
            }
        }

        private readonly List<StateEntry> entries = new(8);
        private readonly Action<PlayerStateType> onStateChanged;

        public PlayerStateType CurrentType { get; private set; }
        public NetPlayerStateBase CurrentState { get; private set; }
        public bool HasActiveState => CurrentState != null;

        public NetPlayerFSM(NetPlayerMovement movement, Action<PlayerStateType> onStateChangedCallback = null)
        {
            onStateChanged = onStateChangedCallback;
            RegisterStatesByReflection(movement);
        }

        /// <summary>
        /// 利用 C# 反射按约定命名自动注册状态（保留你原有的开闭原则亮点）
        /// 【优先级规则】严格按照 PlayerStateType 枚举的定义顺序排列（排在越前面优先级越高，例如 Death > Shake > Lift > Hide > Crouch > Run > Walk）
        /// 【IL2CPP 提示】打包 WebGL 或 IL2CPP 时，确保 link.xml 保留 ns.Net 命名空间下的状态与触发器类以防代码裁剪
        /// </summary>
        private void RegisterStatesByReflection(NetPlayerMovement movement)
        {
            entries.Clear();
            Assembly assembly = Assembly.GetExecutingAssembly();
            object[] constructorArgs = { movement };

            foreach (PlayerStateType type in Enum.GetValues(typeof(PlayerStateType)))
            {
                Type stateType = assembly.GetType($"ns.Net.NetPlayer{type}State");
                Type triggerType = assembly.GetType($"ns.Net.Net{type}Trigger");

                if (stateType == null || triggerType == null) continue;

                var stateInstance = (NetPlayerStateBase)Activator.CreateInstance(stateType, constructorArgs);
                var triggerInstance = (NetPlayerStateTriggerBase)Activator.CreateInstance(triggerType, constructorArgs);

                entries.Add(new StateEntry(type, triggerInstance, stateInstance));
            }
        }

        /// <summary>
        /// 每帧驱动入口（仅在 IsOwner 的 NetPlayerMovement.Update 中调用）
        /// </summary>
        public void Tick()
        {
            // 1. 按枚举优先级从高到低轮询触发条件（普通 for 循环，严格 0 GC）
            for (int i = 0; i < entries.Count; i++)
            {
                if (!entries[i].Trigger.Trigger()) continue;

                SwitchState(entries[i].Type, entries[i].State);
                break;
            }

            // 2. 执行当前激活状态的每帧逻辑
            CurrentState?.UpdateState();
        }

        /// <summary>
        /// 切换至目标状态（同状态自动幂等忽略）
        /// </summary>
        public void SwitchState(PlayerStateType nextType, NetPlayerStateBase nextState)
        {
            if (CurrentState != null && CurrentType == nextType) return;

            CurrentState?.ExitState();

            CurrentType = nextType;
            CurrentState = nextState;

            // 先广播网络状态变量，再执行 EnterState，确保 EnterState 内部逻辑读到最新的 CurrentType
            onStateChanged?.Invoke(nextType);
            CurrentState?.EnterState();
        }

        /// <summary>
        /// 强制切换至指定枚举状态（预留给后续联机复活/重生复位使用）
        /// </summary>
        public bool ForceSwitchState(PlayerStateType targetType)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Type != targetType) continue;

                CurrentState?.ExitState();
                CurrentType = entries[i].Type;
                CurrentState = entries[i].State;

                onStateChanged?.Invoke(targetType);
                CurrentState?.EnterState();
                return true;
            }
            return false;
        }

        /// <summary>
        /// 停机清理（角色 OnNetworkDespawn 销毁时调用，确保当前状态的 ExitState 善后被执行）
        /// </summary>
        public void Shutdown()
        {
            CurrentState?.ExitState();
            CurrentState = null;
        }
    }
}