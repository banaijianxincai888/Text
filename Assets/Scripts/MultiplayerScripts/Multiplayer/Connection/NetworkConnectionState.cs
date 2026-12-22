/// <summary>
/// 网络连接状态
/// </summary>
public enum NetworkConnectionState
{
    //未连接状态
    Offline,
    //正在创建房间
    StartingHost,
    //房间已经创建成功
    Hosting,
    //正在加入房间
    Connecting,
    //已经加入房间
    Connected,
    //退出房间
    Disconnecting
}