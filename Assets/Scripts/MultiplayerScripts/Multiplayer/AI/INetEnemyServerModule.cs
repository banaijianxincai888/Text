using ns.Net;

/// <summary>
/// 服务端专属 AI 模块协议（视觉、听觉、巡逻点配置等仅在 Server 运行的脚本实现此接口）
/// 非 Server 客户端在 OnNetworkSpawn 时会自动禁用该组件且不触发 OnEnemySpawned
/// </summary>
public interface INetEnemyServerModule : INetEnemyModule { }
