using ns;

namespace ns.Net
{
    /// <summary>
    /// 藏身点专属扩展协议（遵循接口隔离原则 ISP）
    ///
    /// 【为什么单独拆子接口而不塞进 INetOccupiable？】
    ///   只有藏身点有“柜门开关”和“藏身类型(柜子/桌子)”，箱子和捕熊夹没有。
    ///   拆分子接口后，NetPlayerHideState 和 NetPlayerAnimEvent 只需依赖本接口即可独立编译，
    ///   既不会污染通用协议，也不需要强耦合具体的 NetHideout 脚本。
    ///
    /// 【网络同步说明】
    ///   OpenDoor / CloseDoor 由 NetPlayerAnimEvent 在全房间随动画关键帧同步触发
    ///   （因为 NetworkAnimator 已经将玩家的躲藏动画同步给了所有客户端），无需再单独发柜门同步 RPC。
    /// </summary>
    public interface INetHideoutOccupiable : INetOccupiable
    {
        HideoutType HideoutType { get; }

        string GetHideAnimPara(AnimPara animPara);
        void OpenDoor();
        void CloseDoor();
    }
}