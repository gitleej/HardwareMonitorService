# HardwareMonitorService

Windows 工业设备健康监控服务，面向工业视觉场景，用于周期性采集并记录设备健康状态，包括 CPU 占用率、CPU 温度、物理内存、虚拟内存、主板温度、NVIDIA 显卡温度与显存占用、磁盘读写速率、网络可达性、指定进程资源占用等信息。采集结果可写入 SQLite 数据库，也可按配置输出到日志。

## 特点

- 运行在 Windows 系统上，适合长期驻留为服务。
- 支持通过 JSON 配置文件控制采样周期和各项监控开关。
- 支持 CPU 占用率、物理内存、虚拟内存监控。
- 支持 Intel CPU 温度监控。
- 支持主板温度监控（优先读取 ACPI 热区）。
- 支持 NVIDIA 显卡温度和显存占用监控。
- 支持磁盘读写速率监控，并按 JSON 形式保存多块硬盘数据。
- 支持 Ping 方式监控多个 IP 的网络可达性，并按 JSON 形式保存。
- 支持指定进程的 CPU / 内存占用监控，并按 JSON 形式保存。
- 支持将监控数据写入 SQLite，便于后续查询和可视化。
- 支持 SQLite 历史数据自动保留最近 N 天，并按计划自动清理与压缩数据库。
- 支持自恢复与看门狗机制，服务异常时可由 Windows Service Recovery 自动拉起。
- 支持 GitHub CI 自动构建安装包并发布 Release 资产。

## 运行环境

- Windows 10 / Windows 11
- .NET Framework 4.8
- Visual Studio 2022
- x64 平台

## 项目结构

```text
HardwareMonitorService/
├─ HardwareMonitorService.sln
├─ HardwareMonitorService/
├─ ├─ HardwareMonitorService.csproj
├─ ├─ Program.cs
├─ ├─ Service.cs
├─ ├─ Core/
├─ ├─ Providers/
├─ ├─ conf/
├─ ├─ Scripts/
├─ installer/
└─ .github/
```

## 依赖

### NuGet 包

- Newtonsoft.Json
- SQLite 相关包（例如 System.Data.SQLite.Core）
- LibreHardwareMonitorLib（用于 NVIDIA 相关硬件信息）

### 外部组件

- WinRing0 / OpenLibSys 运行库（用于 Intel CPU MSR 读取）
- TkLog 自定义日志库

> 注意：外部 DLL / SYS 文件需放置在可执行文件同目录或系统可加载路径中。

## 安装方式

### 方式一：直接使用 Release 安装包

1. 从 GitHub Release 下载 `setup.exe`。
2. 双击运行安装包。
3. 按向导完成安装。
4. 安装程序会自动创建 Windows 服务并启动。

### 方式二：从源码构建

1. 使用 Visual Studio 2022 打开解决方案。
2. 恢复 NuGet 包。
3. 选择 `Release | Any CPU` 配置。
4. 编译生成可执行文件。
5. 使用 Inno Setup 或脚本打包安装程序。

## 服务安装与卸载

### 安装

如果你使用手动构建的可执行文件，可以通过脚本安装：

```bat
Scripts\install_service.bat
```

### 卸载

```bat
Scripts\uninstall_service.bat
```

## 运行方式

程序既支持服务模式，也支持交互调试模式。

- 当以服务方式启动时，自动进入后台运行。
- 当在控制台或调试环境中运行时，进入交互模式，便于排查问题。

## 配置文件

主配置文件位于：

```text
conf\HMS.config.json
```

### 配置示例

```json
{
  "interval_ms": 5000,
  "enable_cpu_usage": true,
  "enable_physical_memory": true,
  "enable_virtual_memory": true,
  "enable_cpu_temperature": true,
  "enable_motherboard_temperature": true,
  "enable_nvidia_temperature": true,
  "enable_nvidia_vram": true,
  "enable_disk_io_speed": true,
  "enable_network_reachability_monitor": true,
  "enable_process_monitor": true,
  "enable_sqlite_output": true,
  "enable_monitor_log_output": true,
  "sqlite_output": {
    "db_path": "data\\monitor.db",
    "retention_days": 30,
    "cleanup_on_startup": true,
    "cleanup_hour": 3,
    "cleanup_minute": 0,
    "cleanup_batch_size": 1000,
    "vacuum_after_cleanup": true,
    "vacuum_pages_per_cycle": 0
  },
  "network_reachability": {
    "ping_timeout_ms": 1000,
    "targets": [
      "192.168.1.1",
      "192.168.1.2"
    ]
  },
  "process_monitor": {
    "targets": [
      {
        "process_name": "TcSysUI",
        "display_name": "TcSysUI"
      }
    ]
  },
  "watchdog": {
    "enabled": true,
    "check_interval_ms": 10000,
    "stale_threshold_ms": 20000,
    "consecutive_failure_threshold": 5,
    "strike_threshold": 2
  },
  "motherboard_temperature": {
    "preferred_thermal_zone_names": ["TZ01"],
    "dump_all_zones_on_start": true
  }
}
```

## 参数说明

### 采样与输出

| 参数                        | 类型 | 默认值 | 说明                                    |
| --------------------------- | ---- | ------ | --------------------------------------- |
| `interval_ms`               | int  | 5000   | 监控采样间隔，单位毫秒，建议不少于 1000 |
| `enable_monitor_log_output` | bool | true   | 是否将监控结果输出到日志                |
| `enable_sqlite_output`      | bool | true   | 是否将监控结果写入 SQLite               |

### 系统级指标开关

| 参数                                  | 类型 | 默认值 | 说明                      |
| ------------------------------------- | ---- | ------ | ------------------------- |
| `enable_cpu_usage`                    | bool | true   | CPU 占用率                |
| `enable_physical_memory`              | bool | true   | 物理内存占用率与已用/总量 |
| `enable_virtual_memory`               | bool | true   | 虚拟内存占用率与已用/总量 |
| `enable_cpu_temperature`              | bool | true   | Intel CPU 温度            |
| `enable_motherboard_temperature`      | bool | true   | 主板温度                  |
| `enable_nvidia_temperature`           | bool | true   | NVIDIA 显卡温度           |
| `enable_nvidia_vram`                  | bool | true   | NVIDIA 显存占用           |
| `enable_disk_io_speed`                | bool | true   | 磁盘读写速率              |
| `enable_network_reachability_monitor` | bool | false  | Ping 网络可达性           |
| `enable_process_monitor`              | bool | false  | 指定进程监控              |

### SQLite 配置

| 参数                                   | 类型   | 默认值             | 说明                                 |
| -------------------------------------- | ------ | ------------------ | ------------------------------------ |
| `sqlite_output.db_path`                | string | `data\\monitor.db` | SQLite 数据库路径                    |
| `sqlite_output.retention_days`         | int    | 30                 | 仅保留最近 N 天的数据，0 表示不清理  |
| `sqlite_output.cleanup_on_startup`     | bool   | true               | 服务启动时是否后台触发一次清理       |
| `sqlite_output.cleanup_hour`           | int    | 3                  | 每天执行清理的小时（0-23）           |
| `sqlite_output.cleanup_minute`         | int    | 0                  | 每天执行清理的分钟（0-59）           |
| `sqlite_output.cleanup_batch_size`     | int    | 1000               | 每次清理批量删除行数                 |
| `sqlite_output.vacuum_after_cleanup`   | bool   | true               | 清理后是否执行增量压缩               |
| `sqlite_output.vacuum_pages_per_cycle` | int    | 0                  | 增量压缩页数，0 表示交由 SQLite 处理 |

### 网络可达性配置

| 参数                                   | 类型 | 默认值 | 说明                    |
| -------------------------------------- | ---- | ------ | ----------------------- |
| `network_reachability.ping_timeout_ms` | int  | 1000   | Ping 超时时间，单位毫秒 |
| `network_reachability.targets`         | list | 空     | 需要检测的 IP 列表      |

### 进程监控配置

| 参数                      | 类型   | 默认值 | 说明                                        |
| ------------------------- | ------ | ------ | ------------------------------------------- |
| `process_monitor.targets` | list   | 空     | 需要监控的进程列表                          |
| `process_name`            | string | 无     | 进程名，可写 `xxx` 或 `xxx.exe`             |
| `display_name`            | string | 可选   | 日志显示名，未填写时默认使用 `process_name` |

### 看门狗配置

| 参数                                     | 类型 | 默认值 | 说明                   |
| ---------------------------------------- | ---- | ------ | ---------------------- |
| `watchdog.enabled`                       | bool | true   | 是否启用看门狗         |
| `watchdog.check_interval_ms`             | int  | 10000  | 看门狗检查间隔         |
| `watchdog.stale_threshold_ms`            | int  | 20000  | 心跳或成功采集超时阈值 |
| `watchdog.consecutive_failure_threshold` | int  | 5      | 连续失败触发阈值       |
| `watchdog.strike_threshold`              | int  | 2      | 连续异常判定次数       |

### 主板温度配置

| 参数                                                   | 类型 | 默认值     | 说明                       |
| ------------------------------------------------------ | ---- | ---------- | -------------------------- |
| `motherboard_temperature.preferred_thermal_zone_names` | list | `["TZ01"]` | 优先匹配的热区名           |
| `motherboard_temperature.dump_all_zones_on_start`      | bool | false      | 启动时是否输出所有热区信息 |

## SQLite 数据结构

数据库包含 3 张表：

### `metric`

系统级指标表，一条快照一行。

字段包含：

- 时间戳：`snapshot_utc`、`snapshot_local`
- CPU 占用率
- 物理内存占用率 / 已用 / 总量
- 虚拟内存占用率 / 已用 / 总量
- CPU 温度
- 主板温度
- NVIDIA 温度
- NVIDIA 显存占用
- 磁盘 `disk_json`
- `metric_text`
- 缺失项信息

### `ping`

网络可达性表，一条快照一行，保存多个目标 IP 的 JSON。

### `process`

进程监控表，一条快照一行，保存多个目标进程的 JSON。

## 日志输出

如果启用 `enable_monitor_log_output`，服务会输出类似如下的监控快照：

```text
[2026-05-21 14:22:45.136] [HardwareMonitorService] [metric] [34] [info] CPU=14.34% | CPU_T=85C | PMEM=42.62% (27.14/63.67GB) | VMEM=50.71% (37.36/73.67GB) | MB_T=79.05C | NVIDIA_T=55C | NVIDIA_VRAM=44.46% (1.78/4GB) | DISK=[1 D: F::R=0MB/s W=0.01MB/s; 0 C: E::R=0.01MB/s W=0.17MB/s]
[2026-05-21 14:22:45.136] [HardwareMonitorService] [ping] [34] [info] PING=[172.16.151.5:OK:5ms]
[2026-05-21 14:22:45.136] [HardwareMonitorService] [process] [34] [info] PROC=[HardwareMonitorService(RUN,x1):CPU=1.09% MEM=63.25MB PID=24648]
```

网络和进程信息会分别写入 `ping` / `process` 记录，也可以按配置输出到日志。

## 自动清理与数据库压缩

SQLite 支持按配置自动保留最近 N 天的数据，并按每天固定时间执行清理。

清理行为：

- 到达配置的 `cleanup_hour` / `cleanup_minute` 后执行一次。
- 删除 `snapshot_utc` 早于保留截止时间的数据。
- 采用小批次删除，尽量降低对采集写入的影响。
- 清理后执行 WAL 截断与增量压缩，使数据库文件尽量缩小。

## 调试运行

在 Visual Studio 2022 中直接运行项目，可进入交互模式：

- 适合检查配置
- 适合验证硬件采集结果
- 适合检查 SQLite 是否正常写入
- 适合排查看门狗和清理任务

## 常见问题

### CPU 温度或主板温度为空怎么办？

这通常不是程序错误，而是硬件 / BIOS / EC 未暴露对应传感器。程序不会伪造温度值。

### 记录太多导致数据库膨胀怎么办？

调整 `sqlite_output.retention_days`，让服务自动清理旧数据，并开启压缩。

### 想关闭日志输出，只保留 SQLite 记录怎么办？

将 `enable_monitor_log_output` 设为 `false`。

### 想只监控某几项怎么办？

把不需要的监控开关设为 `false` 即可。

## 发布流程

项目支持 GitHub Actions 自动构建 Release 安装包：

- 自动从 tag 注入版本号
- 自动生成 Release Notes
- 自动生成 SHA256 校验文件
- 自动将 setup 文件作为 Release assets 上传

用户只需下载 setup 文件并双击，即可完成服务安装和启动。

## 许可证与注意事项

- 请确认外部依赖的分发许可。
- WinRing0 / OpenLibSys 相关驱动属于低层访问组件，部署时应确保符合目标环境的安全策略。
- SQLite 文件建议定期备份。

## 维护建议

- 生产环境建议固定 `interval_ms` 不小于 3000。
- 监控项建议按实际需求开启，避免无谓开销。
- 数据保留天数应与产线排障周期匹配。
- 若长期运行，请保留日志与数据库备份策略。