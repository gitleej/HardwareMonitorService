# TkLog

> **TkLog** — 工业视觉检测场景下的轻量级本地日志客户端库（基于 Windows Named Pipe）。

> 目标：在工业视觉 / 机器视觉系统中提供低侵入、高吞吐、可监控的日志上报客户端，便于将日志发送到集中式本地日志服务（例如 Windows Service）。

------

## 目录

- 概述
- 库特点与优势
- 行为约定与设计决策（重要）
- 快速开始（安装与集成）
- API 接口说明
- 配置参数详解（`TkLogConfig`）
- 运行时指标与监控（`MetricsSnapshot` / `BenchmarkSnapshot`）
- 常见使用场景与示例代码
- 验证工具（Demo）简介
- 故障排查与常见问题
- 贡献、测试与打包说明
- 许可证

------

## 概述

TkLog 是一个面向 **工业视觉检测** 场景的本地日志客户端库。它以**命名管道（Named Pipe）\**为传输通道，将应用内日志高效地传送到本地日志服务（通常运行为 Windows Service）进行聚合和持久化。该库强调\**低延迟、线程安全、稳定性**与**可观测性**，并提供队列策略、级别过滤、监控事件与基准（benchmark）支持。

------

## 库特点与优势

- **无阻塞优先**：写 API 为非阻塞（入队）设计，避免阻塞业务线程。
- **线程安全**：内部使用并发队列与原子操作，适合大量并发日志的场景。
- **有界队列 + 丢弃策略**：支持内存有界队列，提供 `DropNewest` / `DropOldest` 策略，防止 OOM 在后端不可用时无限增长。
- **级别过滤（MinLevel）**：在客户端就能过滤低于某级别的日志降低流量。
- **短连接检测 + 自动重连**：初始化短连检测管道可用性；发送线程支持重连和指数回退。
- **可观测指标**：提供 `GetMetricsSnapshot()` / `GetBenchmarkSnapshot()`，并触发事件（`OnPipeUnavailable` / `OnLogDropped`）。
- **可配置化**：所有关键行为通过 `TkLogConfig` 暴露，可从 JSON 文件加载或以代码配置。
- **易集成**：作为单个进程的共享库（一个进程初始化一次即可），适用于桌面应用、服务和嵌入式视觉主控程序。

------

## 行为约定与设计决策（重要）

1. **单进程单实例**：库通过内部单例 `TkLogClient` 管理资源。只需在进程中调用一次 `Configure` / `ConfigureFromFile`，不同程序集引用同一 TkLogLib 时，**不需要在每个引用项目中重复初始化**，实际是按进程单例初始化。
2. **非阻塞 API**：所有 `Trace/Debug/Info/...` 接口会尽快返回（将消息入队），**不会阻塞调用线程**（除非在极端场景下队列满且策略为阻塞 —— 当前实现为丢弃策略，默认不阻塞）。
3. **线程安全保证**：入队、计数与发送均使用原子操作、并发队列与锁（写入时短锁），保证多线程环境下行为可预测。
4. **队列与丢弃策略**：当队列达到 `MaxQueueLength` 时，根据 `QueueFullStrategy` 决定丢弃新日志或最旧日志；发生丢弃会触发 `OnLogDropped` 事件。
5. **初始化探测与事件**：如果 `WarnIfPipeUnavailable` 为 `true`，库在创建 client 后会短连检测管道可用性；不可用时会触发 `OnPipeUnavailable`，并根据 `ThrowIfPipeUnavailable` 决定是否抛异常阻止宿主继续启动。
6. **AppStart/AppStop**：提供 `TkLog.AppStart()` 与 `TkLog.AppStop()` 便于宿主统一打印启动/停止装饰性日志，`AppStop` 会做 `Flush` 和 `Shutdown`。

------

## 快速开始（安装与集成）

### 1) 安装

- 如果通过 NuGet 发布包，直接 `Install-Package Com.Tk.TkLog`。
- 或在解决方案中引用 `TkLogLib` 项目。

> 注意：包包含 `contentFiles` 中的 `conf/TkLog.config.json`（或通过 `build/Com.Tk.TkLog.targets` 将 conf 拷贝到目标输出路径），以便在安装后自动复制到宿主项目的输出目录 `conf` 下。

### 2) 最小示例

```csharp
// 只在进程中初始化一次
var cfg = new TkLogConfig { PipeName = "TkLogPipe", ClientFolderName = "MyVisionApp" };
TkLog.Configure(cfg);

// 记录日志（非阻塞）
TkLog.Info("启动完成");
TkLog.Debug("一些调试信息");

// 应用退出前优雅停止
TkLog.AppStop(TimeSpan.FromSeconds(2));
```

------

## API 接口说明

> 所有示例均为 C#（.NET Framework 4.8 兼容）。

### 配置与生命周期

- `void Configure(TkLogConfig config)`
  - 以对象初始化库（线程安全、幂等：若已创建 client 则不会重新创建）。
  - 如果 `WarnIfPipeUnavailable==true` 会在创建时短连检测管道可用性并触发 `OnPipeUnavailable`（若不可用）。
- `void ConfigureFromFile(string path)`
  - 从 JSON 配置文件加载（支持以 `//` 开头的注释行）并 `Configure`。
- `void Shutdown(TimeSpan timeout)`
  - 尝试 flush 队列并关闭后台发送线程，超时后强制释放资源。
- `void AppStart()` / `void AppStop(TimeSpan? shutdownTimeout = null)`
  - 打印装饰性启动/停止日志；`AppStop` 会执行 `Shutdown`。

### 日志写入（线程安全、非阻塞）

- `Trace(string msg, string displayName = null)`
- `Debug(string msg, string displayName = null)`
- `Info(string msg, string displayName = null)`
- `Warn(string msg, string displayName = null)`
- `Error(string msg, string displayName = null)`
- `Fatal(string msg, string displayName = null)`
- 每个 API 都有重载 `(..., Exception ex, string displayName = null)`，会把异常附加到消息末尾。

> 这些方法内部会将消息格式化为：`ClientFolder|DisplayName|LEVEL|ThreadId|Message` 并入队。

### 状态检查与指标

- `bool CheckPipeAvailable(int timeoutMs = 500)`
  - 快速短连检查命名管道是否可达（用于 UI/初始化提示）。
- `MetricsSnapshot GetMetricsSnapshot(bool resetAfterRead = false)`
  - 获取运行时指标：`QueueLength, FailedSendCount, ReconnectCount, DroppedCount, FilteredCount, LastPipeCheckTimeUtc, LastPipeCheckOk`。
- `BenchmarkSnapshot GetBenchmarkSnapshot(bool resetAfterRead = false)`
  - 若 `EnableBenchmark==true`，返回入队 / 写入的平均耗时统计。

### 事件

- `public static event Action<string> OnPipeUnavailable;`
  - 初始化或显式检查期间管道不可用时触发，参数为 `pipeName`。
- `public static event Action<string> OnLogDropped;`
  - 当消息被丢弃（队列满或按 MinLevel 过滤）时触发，参数为简短摘要字符串（示例：`Dropped:level=Info;len=123;reason=QueueFull`）。

------

## 配置参数详解（`TkLogConfig`）

下面列出所有配置项并说明含义与推荐值：

```csharp
public class TkLogConfig
{
    public string PipeName { get; set; } = "TkLogPipe"; // 命名管道名
    public int ConnectTimeoutMs { get; set; } = 3000; // Connect 超时（ms）
    public int ReconnectDelayMs { get; set; } = 2000; // 初始重连间隔（ms），指数退避
    public int MaxReconnectDelayMs { get; set; } = 60000; // 最大重连延迟（ms）
    public int SenderIdleMs { get; set; } = 50; // 发送线程空转等待
    public bool EnableFileQueue { get; set; } = false; // 是否启用持久化文件队列（暂未实现）
    public string ClientFolderName { get; set; } = null; // 客户端标识（若为空使用进程名）
    public int MaxMessageBytes { get; set; } = 64 * 1024; // 单条消息最大字节数（UTF-8）
    public bool EnableBenchmark { get; set; } = false; // 是否启用内部 benchmark
    public bool WarnIfPipeUnavailable { get; set; } = true; // 初始化时短连检测管道
    public bool ThrowIfPipeUnavailable { get; set; } = false; // 初始化时管道不可用是否抛异常
    public int PipeCheckTimeoutMs { get; set; } = 500; // 初始化时候 WaitNamedPipe 等检测超时

    // 有界队列与丢弃策略
    public int MaxQueueLength { get; set; } = 10000; // 最大队列长度（条）
    public QueueFullStrategy QueueFullStrategy { get; set; } = QueueFullStrategy.DropNewest;

    // 客户端预过滤级别
    public LogLevel MinLevel { get; set; } = LogLevel.Info;
}
```

### 设计建议

- 在高并发与资源受限的工业设备上应设置合理的 `MaxQueueLength`（例如 5k~50k 之间）并使用 `DropOldest` 或 `DropNewest` 根据业务优先级选择。
- 若希望启动时强制要求服务端存在（不允许降级运行），将 `ThrowIfPipeUnavailable=true`。
- `EnableBenchmark` 用于调试与压测，生产可默认关闭。

------

## 运行时指标与监控

### `MetricsSnapshot`

包含：

- `QueueLength`：当前排队未发送消息数
- `FailedSendCount`：累计发送失败次数
- `ReconnectCount`：累计重连次数（发送线程触发的）
- `DroppedCount`：因队列满被丢弃的消息数
- `FilteredCount`：因 `MinLevel` 过滤被丢弃的消息数
- `LastPipeCheckTimeUtc` / `LastPipeCheckOk`：最近一次短连检测时间与结果

### `BenchmarkSnapshot`（当启用 Benchmark）

包含：

- `EnqueueCount` / `EnqueueAvgMicroseconds`
- `WriteCount` / `WriteAvgMicroseconds`

这些数据便于在宿主进程中展示并设置阈值告警。

------

## 常见使用案例（示例代码）

### 1) 最小集成

```csharp
// 在 Program.Main 或 Service.OnStart 中初始化一次
var cfg = new TkLogConfig
{
    PipeName = "TkLogPipe",
    ClientFolderName = "VisionStation-01",
    EnableBenchmark = false
};
TkLog.Configure(cfg);

TkLog.Info("Service initialized");

// 程序退出或 Service.OnStop:
TkLog.AppStop(TimeSpan.FromSeconds(2));
```

### 2) 从配置文件加载

`conf/TkLog.config.json`（示例）：

```json
{
  "PipeName": "TkLogPipe",
  "ConnectTimeoutMs": 3000,
  "MaxQueueLength": 20000,
  "QueueFullStrategy": 0,
  "EnableBenchmark": false,
  "WarnIfPipeUnavailable": true
}
```

加载并配置：

```csharp
TkLog.ConfigureFromFile(@"./conf/TkLog.config.json");
```

### 3) 订阅事件（在宿主进程中）

```csharp
TkLog.OnPipeUnavailable += (pipeName) => {
    // 在 UI 中弹窗或写 EventLog
    Console.WriteLine($"Pipe {pipeName} unavailable");
};

TkLog.OnLogDropped += (summary) => {
    // 记录或显示被丢弃日志摘要
    Console.WriteLine("Log dropped: " + summary);
};
```

### 4) 运行时监控（示例）

```csharp
var snap = TkLog.GetMetricsSnapshot(resetAfterRead: false);
Console.WriteLine($"Queue: {snap.QueueLength}, Failed: {snap.FailedSendCount}");

var bench = TkLog.GetBenchmarkSnapshot(resetAfterRead: true);
if (bench != null)
  Console.WriteLine($"Enq avg: {bench.EnqueueAvgMicroseconds}us, Write avg: {bench.WriteAvgMicroseconds}us");
```

------

## 验证工具（Demo）简介

仓库中提供了一个 WinForms 压力测试 Demo（`TkLogClientDemo`）：

- 支持并发突发日志发送（短/长消息混合）用于压测服务端写入能力。
- 集成 benchmark、管道可用性检测、运行时指标展示、以及基于 `SEQ:{n}` 的日志验证功能（可自动扫描按 `yyyy-MM-dd` 组织目录中的 `ALL*.log` 文件并校验写入是否完整）。
- 提供告警阈值与本地事件订阅示例，方便集成到实际监控系统中。

------

## 故障排查与常见问题

### Q: 客户端在服务端重启后无法自动重连？

**排查要点**：

1. 检查 `SenderLoop` 是否被阻塞在 `NamedPipeClientStream.Connect` 调用上（在调试器 Thread Call Stack 查看）。
2. 确保 `TkLogConfig.ConnectTimeoutMs` 与 `PipeCheckTimeoutMs` 在调试时设置为较小值以便更快重试（例如 200~500ms）。
3. 查看 `MetricsSnapshot` 中的 `ReconnectCount` 是否有变化；若没有，说明 `EnsureConnected` 没被重新触发。
4. 检查服务端在创建 pipe 之后是否马上 Accept/准备好接收连接；若服务端初始化慢，客户端短重试可能失败，需要在服务端尽早创建并接受连接。

### Q: 日志发送明显丢失？

**原因**：队列满导致丢弃（`DroppedCount` 增加）或 `MinLevel` 过滤。检查 `GetMetricsSnapshot()` 与 `OnLogDropped` 订阅。调整 `MaxQueueLength` 与 `QueueFullStrategy`。

### Q: 我是否需要在每个项目中都调用 `Configure`？

不需要。TkLog 在进程内使用单例 `TkLogClient`，**一个进程初始化一次即可**。如果不同项目编译为同一进程（插件/模块式），只需在进程入口处（例如 `Main` 或宿主 Service）调用一次 `Configure`。

------

## 贡献、测试与打包

- **单元测试**：建议使用 .NET Framework `Unit Test Project`（不是 xUnit），因项目以 .NET Framework 4.8 为目标。关键模块：队列策略、Enqueue/Dequeue 行为、EnsureConnected 重连逻辑、MetricsSnapshot 准确性等必须自动化测试。
- **CI / GitHub Actions**：建议在 CI 中做 `msbuild /p:Configuration=Release` 构建、运行单元测试、用 `nuget.exe pack` 或 `dotnet pack`（根据项目 SDK）打包，最后上传构建产物。
- **打包注意**：若使用 `.nuspec` 指定 `contentFiles` 或 `build` targets，请确保将 `lib/net48` 下的 DLL 及 `contentFiles/any/any/conf/TkLog.config.json` 一并包含，并提供 `build/Com.Tk.TkLog.targets` 用于拷贝 conf 到消费项目输出目录。

------

## 许可证

建议采用企业友好的开源许可证（例如 MIT / Apache-2.0）。在决定开源前，请与法务确认包含的示例和 EventLog 权限创建行为是否需额外说明。

------

## 附录：示例 `TkLog.config.json`（带注释示例，实际文件内注释以 `//` 开头会被解析器忽略）

```json
// TkLog.config.json - 示例配置
{
  "PipeName": "TkLogPipe",
  "ConnectTimeoutMs": 3000,
  "ReconnectDelayMs": 2000,
  "MaxReconnectDelayMs": 60000,
  "SenderIdleMs": 50,
  "EnableBenchmark": false,
  "WarnIfPipeUnavailable": true,
  "ThrowIfPipeUnavailable": false,
  "PipeCheckTimeoutMs": 500,
  "MaxQueueLength": 10000,
  "QueueFullStrategy": 0,
  "MinLevel": 2,
  "ClientFolderName": "VisionStation-01"
}
```

> 备注：`QueueFullStrategy` 使用枚举数值：`0` = DropNewest, `1` = DropOldest。`MinLevel` 使用枚举数值：Trace=0, Debug=1, Info=2, ...
