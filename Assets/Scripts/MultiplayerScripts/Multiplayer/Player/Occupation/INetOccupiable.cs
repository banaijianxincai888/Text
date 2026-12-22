using ns;

namespace ns.Net
{
    /// <summary>
    /// 场景独占互动体统一协议（NetBox / NetHideout / 未来的 NetBearTrap 均实现此接口）
    ///
    /// 【架构要点：依赖倒置原则 (DIP) + 开闭原则 (OCP)】
    ///   NetPlayerCore、InputEvent、Movement 只依赖本抽象接口，完全不认识具体物品类。
    ///   新增任意新玩法时，玩家核心层 0 行代码改动，彻底杜绝上帝类膨胀。
    /// </summary>
    public interface INetOccupiable
    {
        /// <summary>绑定后驱动状态机进入的目标状态（供反射 FSM 的 Trigger 查询）</summary>
        PlayerStateType OccupyStateType { get; }

        /// <summary>绑定期间是否锁死移动、身体转向和主相机俯仰（搬箱子 false；躲柜子、踩陷阱 true）</summary>
        bool BlocksMovement { get; }

        /// <summary>绑定期间是否禁止对场景其他物体发射交互射线（躲柜子、踩陷阱 true）</summary>
        bool BlocksWorldInteract { get; }

        /// <summary>
        /// 【网络边界：全端本地表现钩子（Owner + 远程镜像 Proxy + 中途加入客户端都会触发）】
        /// 由 NetPlayerCore.Occupation.OnValueChanged 与 OnNetworkSpawn 驱动。
        /// 严禁在此方法内修改 Server 权威的 NetworkVariable，只做纯本地视觉表现（如显示手部箱子模型）。
        /// </summary>
        void OnClientBound(NetPlayerCore player);

        /// <summary>
        /// 【网络边界：全端本地表现钩子】解除绑定时在所有客户端触发（如隐藏手部箱子模型）。
        /// </summary>
        void OnClientUnbound(NetPlayerCore player);

        /// <summary>
        /// 【网络边界：纯 Server 权威兜底钩子（仅 Host/Server 执行）】
        /// 触发时机：玩家突然断线（OnNetworkDespawn）、被击杀（ServerKill）、或被高优先级状态顶替（如抱箱子踩捕熊夹）。
        /// 【防递归契约】实现类在此只负责重置“物品自身”的权威数据（如原地掉箱子、释放柜子占坑锁），
        ///               不要反向调用 player.ServerSetOccupation(null)，玩家槽位由 NetPlayerCore 统一清空。
        /// </summary>
        void ServerForceRelease(NetPlayerCore player);

        /// <summary>
        /// 【网络边界：纯 Owner 客户端输入钩子】玩家按交互键(E)时，询问当前占用物是否优先消费掉该输入。
        /// 使用 C# 8.0 接口默认实现（默认不拦截）；注意：默认实现方法只能通过 INetOccupiable 接口引用调用。
        /// </summary>
        bool TryHandleInteractInput(NetPlayerCore player) => false;

        /// <summary>
        /// 【网络边界：纯 Owner 客户端输入钩子】玩家按丢弃键(DropBox)时，询问当前占用物是否响应丢弃。
        /// </summary>
        bool TryHandleDropInput(NetPlayerCore player) => false;
    }
}