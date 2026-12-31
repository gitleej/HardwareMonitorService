// using System;
// using System.Collections.Generic;
// using System.Data.SQLite;
// using System.Globalization;
// using System.IO;
// using System.Linq;
//
// namespace HardwareMonitorService.Core
// {
//     public sealed class SnapshotSqliteStore : IDisposable
//     {
//         private readonly string _dbPath;
//         private readonly string _connectionString;
//         private readonly object _sync = new object();
//         private bool _initialized;
//
//         public SnapshotSqliteStore(string dbPath)
//         {
//             if (string.IsNullOrWhiteSpace(dbPath))
//                 throw new ArgumentException("dbPath is null or empty.", nameof(dbPath));
//
//             _dbPath = dbPath;
//             // _connectionString =
//             //     $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=True;Busy Timeout=5000;";
//             // _connectionString =
//             //     $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=True;Busy Timeout=1000;";
//             _connectionString =
//                 $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=False;Busy Timeout=1000;";
//         }
//
//         public string DatabasePath => _dbPath;
//
//         public void Initialize()
//         {
//             lock (_sync)
//             {
//                 if (_initialized)
//                     return;
//
//                 var dir = Path.GetDirectoryName(_dbPath);
//                 if (!string.IsNullOrEmpty(dir))
//                     Directory.CreateDirectory(dir);
//
//                 var isNewDatabase = !File.Exists(_dbPath);
//                 if (isNewDatabase)
//                     SQLiteConnection.CreateFile(_dbPath);
//
//                 using (var con = new SQLiteConnection(_connectionString))
//                 {
//                     con.Open();
//
//                     ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
//                     ExecuteNonQuery(con, "PRAGMA journal_mode = WAL;");
//                     ExecuteNonQuery(con, "PRAGMA synchronous = NORMAL;");
//                     ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");
//
//                     // 新库创建时开启 incremental auto vacuum
//                     // 旧库若不是 incremental，后续清理仍可做，只是文件压缩能力可能受限
//                     ExecuteNonQuery(con, "PRAGMA auto_vacuum = INCREMENTAL;");
//
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS metric (
//     id INTEGER PRIMARY KEY AUTOINCREMENT,
//     snapshot_utc TEXT NOT NULL,
//     snapshot_local TEXT NOT NULL,
//     interval_ms INTEGER NOT NULL,
//
//     cpu_usage_percent REAL,
//
//     physical_memory_usage_percent REAL,
//     physical_memory_used_gb REAL,
//     physical_memory_total_gb REAL,
//
//     virtual_memory_usage_percent REAL,
//     virtual_memory_used_gb REAL,
//     virtual_memory_total_gb REAL,
//
//     cpu_selected_temp_c REAL,
//     cpu_package_temp_c REAL,
//     cpu_core_max_temp_c REAL,
//
//     motherboard_temp_c REAL,
//     nvidia_temp_c REAL,
//
//     nvidia_vram_usage_percent REAL,
//     nvidia_vram_used_gb REAL,
//     nvidia_vram_total_gb REAL,
//
//     disk_json TEXT,
//
//     has_missing_values INTEGER NOT NULL DEFAULT 0,
//     missing_text TEXT,
//
//     metric_text TEXT
// );");
//
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS ping (
//     id INTEGER PRIMARY KEY AUTOINCREMENT,
//     snapshot_utc TEXT NOT NULL,
//     snapshot_local TEXT NOT NULL,
//     ping_json TEXT
// );");
//
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS process (
//     id INTEGER PRIMARY KEY AUTOINCREMENT,
//     snapshot_utc TEXT NOT NULL,
//     snapshot_local TEXT NOT NULL,
//     process_json TEXT
// );");
//
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_metric_snapshot_utc ON metric(snapshot_utc);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_ping_snapshot_utc ON ping(snapshot_utc);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_process_snapshot_utc ON process(snapshot_utc);");
//                 }
//
//                 _initialized = true;
//             }
//         }
//
//         public void InsertSnapshot(
//             DateTime snapshotLocalTime,
//             int intervalMs,
//             MonitorSnapshot s,
//             string metricText,
//             string diskJson,
//             string pingJson,
//             string processJson,
//             bool hasMissingValues,
//             string missingText)
//         {
//             EnsureInitialized();
//
//             using (var con = new SQLiteConnection(_connectionString))
//             {
//                 con.Open();
//
//                 ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
//                 ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");
//
//                 using (var tx = con.BeginTransaction())
//                 {
//                     InsertMetricRow(con, tx, snapshotLocalTime, intervalMs, s, metricText, diskJson, hasMissingValues, missingText);
//                     InsertPingRow(con, tx, snapshotLocalTime, pingJson);
//                     InsertProcessRow(con, tx, snapshotLocalTime, processJson);
//                     tx.Commit();
//                 }
//             }
//         }
//
//         public RetentionCleanupResult CleanupRetention(DateTime cutoffUtc, int batchSize, bool vacuumAfterCleanup, int vacuumPagesPerCycle)
//         {
//             EnsureInitialized();
//
//             var result = new RetentionCleanupResult();
//
//             using (var con = new SQLiteConnection(_connectionString))
//             {
//                 con.Open();
//
//                 ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
//                 ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");
//
//                 result.MetricDeletedRows = DeleteOlderRowsInBatches(con, "metric", cutoffUtc, batchSize);
//                 result.PingDeletedRows = DeleteOlderRowsInBatches(con, "ping", cutoffUtc, batchSize);
//                 result.ProcessDeletedRows = DeleteOlderRowsInBatches(con, "process", cutoffUtc, batchSize);
//
//                 if (result.TotalDeletedRows > 0)
//                 {
//                     ExecuteNonQuery(con, "PRAGMA wal_checkpoint(TRUNCATE);");
//
//                     if (vacuumAfterCleanup)
//                     {
//                         if (vacuumPagesPerCycle > 0)
//                             ExecuteNonQuery(con, $"PRAGMA incremental_vacuum({vacuumPagesPerCycle});");
//                         else
//                             ExecuteNonQuery(con, "PRAGMA incremental_vacuum;");
//                     }
//
//                     result.VacuumExecuted = vacuumAfterCleanup;
//                 }
//             }
//
//             return result;
//         }
//
//         private static int DeleteOlderRowsInBatches(SQLiteConnection con, string tableName, DateTime cutoffUtc, int batchSize)
//         {
//             if (batchSize < 100)
//                 batchSize = 100;
//
//             var totalDeleted = 0;
//             var cutoffText = cutoffUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
//
//             while (true)
//             {
//                 int deletedThisRound;
//
//                 using (var tx = con.BeginTransaction())
//                 {
//                     using (var cmd = con.CreateCommand())
//                     {
//                         cmd.Transaction = tx;
//                         cmd.CommandText = $@"
// DELETE FROM {tableName}
// WHERE rowid IN (
//     SELECT rowid
//     FROM {tableName}
//     WHERE snapshot_utc < @cutoff_utc
//     LIMIT @batch_size
// );";
//
//                         cmd.Parameters.AddWithValue("@cutoff_utc", cutoffText);
//                         cmd.Parameters.AddWithValue("@batch_size", batchSize);
//
//                         deletedThisRound = cmd.ExecuteNonQuery();
//                     }
//
//                     tx.Commit();
//                 }
//
//                 totalDeleted += deletedThisRound;
//
//                 if (deletedThisRound <= 0)
//                     break;
//             }
//
//             return totalDeleted;
//         }
//
//         private static void InsertMetricRow(
//             SQLiteConnection con,
//             SQLiteTransaction tx,
//             DateTime snapshotLocalTime,
//             int intervalMs,
//             MonitorSnapshot s,
//             string metricText,
//             string diskJson,
//             bool hasMissingValues,
//             string missingText)
//         {
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.Transaction = tx;
//                 cmd.CommandText = @"
// INSERT INTO metric (
//     snapshot_utc,
//     snapshot_local,
//     interval_ms,
//     cpu_usage_percent,
//     physical_memory_usage_percent,
//     physical_memory_used_gb,
//     physical_memory_total_gb,
//     virtual_memory_usage_percent,
//     virtual_memory_used_gb,
//     virtual_memory_total_gb,
//     cpu_selected_temp_c,
//     cpu_package_temp_c,
//     cpu_core_max_temp_c,
//     motherboard_temp_c,
//     nvidia_temp_c,
//     nvidia_vram_usage_percent,
//     nvidia_vram_used_gb,
//     nvidia_vram_total_gb,
//     disk_json,
//     has_missing_values,
//     missing_text,
//     metric_text
// ) VALUES (
//     @snapshot_utc,
//     @snapshot_local,
//     @interval_ms,
//     @cpu_usage_percent,
//     @physical_memory_usage_percent,
//     @physical_memory_used_gb,
//     @physical_memory_total_gb,
//     @virtual_memory_usage_percent,
//     @virtual_memory_used_gb,
//     @virtual_memory_total_gb,
//     @cpu_selected_temp_c,
//     @cpu_package_temp_c,
//     @cpu_core_max_temp_c,
//     @motherboard_temp_c,
//     @nvidia_temp_c,
//     @nvidia_vram_usage_percent,
//     @nvidia_vram_used_gb,
//     @nvidia_vram_total_gb,
//     @disk_json,
//     @has_missing_values,
//     @missing_text,
//     @metric_text
// );";
//
//                 cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
//                 cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
//                 cmd.Parameters.AddWithValue("@interval_ms", intervalMs);
//
//                 cmd.Parameters.AddWithValue("@cpu_usage_percent", DbValue(s.CpuUsagePercent));
//                 cmd.Parameters.AddWithValue("@physical_memory_usage_percent", DbValue(s.PhysicalMemoryUsagePercent));
//                 cmd.Parameters.AddWithValue("@physical_memory_used_gb", DbValue(s.PhysicalMemoryUsedGB));
//                 cmd.Parameters.AddWithValue("@physical_memory_total_gb", DbValue(s.PhysicalMemoryTotalGB));
//                 cmd.Parameters.AddWithValue("@virtual_memory_usage_percent", DbValue(s.VirtualMemoryUsagePercent));
//                 cmd.Parameters.AddWithValue("@virtual_memory_used_gb", DbValue(s.VirtualMemoryUsedGB));
//                 cmd.Parameters.AddWithValue("@virtual_memory_total_gb", DbValue(s.VirtualMemoryTotalGB));
//                 cmd.Parameters.AddWithValue("@cpu_selected_temp_c", DbValue(s.SelectedCpuTemperatureC));
//                 cmd.Parameters.AddWithValue("@cpu_package_temp_c", DbValue(s.CpuPackageTemperatureC));
//                 cmd.Parameters.AddWithValue("@cpu_core_max_temp_c", DbValue(s.CpuCoreMaxTemperatureC));
//                 cmd.Parameters.AddWithValue("@motherboard_temp_c", DbValue(s.MotherboardTemperatureC));
//                 cmd.Parameters.AddWithValue("@nvidia_temp_c", DbValue(s.NvidiaTemperatureC));
//                 cmd.Parameters.AddWithValue("@nvidia_vram_usage_percent", DbValue(s.NvidiaVramUsagePercent));
//                 cmd.Parameters.AddWithValue("@nvidia_vram_used_gb", DbValue(s.NvidiaVramUsedGB));
//                 cmd.Parameters.AddWithValue("@nvidia_vram_total_gb", DbValue(s.NvidiaVramTotalGB));
//                 cmd.Parameters.AddWithValue("@disk_json", DbValue(diskJson));
//                 cmd.Parameters.AddWithValue("@has_missing_values", hasMissingValues ? 1 : 0);
//                 cmd.Parameters.AddWithValue("@missing_text", DbValue(missingText));
//                 cmd.Parameters.AddWithValue("@metric_text", DbValue(metricText));
//
//                 cmd.ExecuteNonQuery();
//             }
//         }
//
//         private static void InsertPingRow(SQLiteConnection con, SQLiteTransaction tx, DateTime snapshotLocalTime, string pingJson)
//         {
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.Transaction = tx;
//                 cmd.CommandText = @"
// INSERT INTO ping (
//     snapshot_utc,
//     snapshot_local,
//     ping_json
// ) VALUES (
//     @snapshot_utc,
//     @snapshot_local,
//     @ping_json
// );";
//
//                 cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
//                 cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
//                 cmd.Parameters.AddWithValue("@ping_json", DbValue(pingJson));
//                 cmd.ExecuteNonQuery();
//             }
//         }
//
//         private static void InsertProcessRow(SQLiteConnection con, SQLiteTransaction tx, DateTime snapshotLocalTime, string processJson)
//         {
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.Transaction = tx;
//                 cmd.CommandText = @"
// INSERT INTO process (
//     snapshot_utc,
//     snapshot_local,
//     process_json
// ) VALUES (
//     @snapshot_utc,
//     @snapshot_local,
//     @process_json
// );";
//
//                 cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
//                 cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
//                 cmd.Parameters.AddWithValue("@process_json", DbValue(processJson));
//                 cmd.ExecuteNonQuery();
//             }
//         }
//
//         private void EnsureInitialized()
//         {
//             if (!_initialized)
//                 Initialize();
//         }
//
//         private static void ExecuteNonQuery(SQLiteConnection con, string sql)
//         {
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.CommandText = sql;
//                 cmd.ExecuteNonQuery();
//             }
//         }
//
//         private static object DbValue(string value)
//         {
//             return string.IsNullOrWhiteSpace(value) ? (object)DBNull.Value : value;
//         }
//
//         private static object DbValue(double? value)
//         {
//             return value.HasValue ? (object)value.Value : DBNull.Value;
//         }
//
//         public void Dispose()
//         {
//             lock (_sync)
//             {
//                 _initialized = false;
//             }
//         }
//     }
// }

using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace HardwareMonitorService.Core
{
    /// <summary>
    /// SQLite 快照写入存储。
    /// 仅负责写入，不负责历史清理。
    ///历史清理由 SqliteRetentionMaintenance 独立处理。
    /// </summary>
    public sealed class SnapshotSqliteStore : IDisposable
    {
        private readonly object _sync = new object();
        private readonly string _dbPath;
        private readonly string _connectionString;

        private SQLiteConnection _connection;
        private bool _initialized;
        private bool _disposed;

        /// <summary>指定用于保存监控快照的 SQLite 数据库。</summary>
        /// <param name="dbPath">数据库文件路径。</param>
        public SnapshotSqliteStore(string dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath))
                throw new ArgumentException("dbPath is null or empty.", nameof(dbPath));

            _dbPath = dbPath;

            // 稳态写入连接：关闭 pooling，降低长期驻留与内存增长概率
            _connectionString =
                $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=False;Busy Timeout=1000;";
        }

        /// <summary>快照写入所使用的数据库文件路径。</summary>
        public string DatabasePath
        {
            get { return _dbPath; }
        }

        /// <summary>创建数据目录，打开写入连接并准备快照表和索引。</summary>
        public void Initialize()
        {
            lock (_sync)
            {
                ThrowIfDisposed();

                if (_initialized && _connection != null && _connection.State == ConnectionState.Open)
                    return;

                EnsureDatabaseDirectory();

                OpenConnectionLocked();
                ApplyPragmasLocked();
                EnsureSchemaLocked();

                _initialized = true;
            }
        }

        /// <summary>在同一事务中写入本轮指标、网络探测和进程快照。</summary>
        /// <param name="snapshotLocalTime">采样时的本地时间，写入时转换为 UTC。</param>
        /// <param name="intervalMs">本轮配置的采样间隔（毫秒）。</param>
        /// <param name="s">包含硬件读数的监控快照。</param>
        /// <param name="metricText">本轮指标的文本摘要。</param>
        /// <param name="diskJson">各磁盘读写速率的 JSON 数据。</param>
        /// <param name="nvidiaJson">各 NVIDIA 显卡读数的 JSON 数据。</param>
        /// <param name="pingJson">网络探测结果的 JSON 数据。</param>
        /// <param name="processJson">进程资源用量的 JSON 数据。</param>
        /// <param name="hasMissingValues">本次采样是否缺少预期的指标。</param>
        /// <param name="missingText">缺失指标的说明。</param>
        public void InsertSnapshot(
            DateTime snapshotLocalTime,
            int intervalMs,
            MonitorSnapshot s,
            string metricText,
            string diskJson,
            string nvidiaJson, // 💡 同步新增：多卡显卡状态的 JSON 字符串
            string pingJson,
            string processJson,
            bool hasMissingValues,
            string missingText)
        {
            if (s == null)
                throw new ArgumentNullException(nameof(s));

            // 轻量重试一次：遇到瞬时连接异常时可恢复
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    lock (_sync)
                    {
                        ThrowIfDisposed();
                        EnsureInitializedLocked();

                        using (var tx = _connection.BeginTransaction())
                        {
                            InsertMetricRowLocked(
                                tx,
                                snapshotLocalTime,
                                intervalMs,
                                s,
                                metricText,
                                diskJson,
                                nvidiaJson, // 💡 传入底层写入
                                hasMissingValues,
                                missingText);

                            InsertPingRowLocked(tx, snapshotLocalTime, pingJson);
                            InsertProcessRowLocked(tx, snapshotLocalTime, processJson);

                            tx.Commit();
                        }
                    }

                    return;
                }
                catch
                {
                    if (attempt == 0)
                    {
                        // 重建一次连接后再试
                        lock (_sync)
                        {
                            if (!_disposed)
                            {
                                ReopenConnectionLocked();
                            }
                        }

                        continue;
                    }

                    throw;
                }
            }
        }

        /// <summary>关闭并释放快照写入连接。</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                    return;

                _disposed = true;
                _initialized = false;

                if (_connection != null)
                {
                    try
                    {
                        if (_connection.State != ConnectionState.Closed)
                            _connection.Close();
                    }
                    catch
                    {
                    }

                    try
                    {
                        _connection.Dispose();
                    }
                    catch
                    {
                    }

                    _connection = null;
                }
            }
        }

        // 与 InsertSnapshot 共用同一把锁。关闭所有写入句柄后才允许切换数据库。
        internal void RecoverRetention(SqliteRetentionMaintenance maintenance, DateTime cutoffUtc)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                if (!string.Equals(_dbPath, maintenance.DatabasePath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("采集数据库路径已变更，取消本次重建。");

                _initialized = false;
                _connection?.Close();
                try
                {
                    maintenance.RebuildRetainedData(cutoffUtc);
                }
                finally
                {
                    EnsureInitializedLocked();
                }
            }
        }

        private void EnsureInitializedLocked()
        {
            if (_initialized && _connection != null && _connection.State == ConnectionState.Open)
                return;

            EnsureDatabaseDirectory();
            OpenConnectionLocked();
            ApplyPragmasLocked();
            EnsureSchemaLocked();

            _initialized = true;
        }

        private void EnsureDatabaseDirectory()
        {
            var dir = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private void OpenConnectionLocked()
        {
            if (_connection != null)
            {
                try
                {
                    if (_connection.State != ConnectionState.Closed)
                        _connection.Close();
                }
                catch
                {
                }

                try
                {
                    _connection.Dispose();
                }
                catch
                {
                }

                _connection = null;
            }

            if (!File.Exists(_dbPath))
            {
                // 让 SQLite 负责建文件也可以，这里显式创建更直观
                SQLiteConnection.CreateFile(_dbPath);
            }

            _connection = new SQLiteConnection(_connectionString);
            _connection.Open();
        }

        private void ReopenConnectionLocked()
        {
            _initialized = false;
            OpenConnectionLocked();
            ApplyPragmasLocked();
            EnsureSchemaLocked();
            _initialized = true;
        }

        private void ApplyPragmasLocked()
        {
            ExecuteNonQueryLocked("PRAGMA foreign_keys = ON;");
            ExecuteNonQueryLocked("PRAGMA journal_mode = WAL;");
            ExecuteNonQueryLocked("PRAGMA synchronous = NORMAL;");
            ExecuteNonQueryLocked("PRAGMA temp_store = MEMORY;");
            ExecuteNonQueryLocked("PRAGMA busy_timeout = 1000;");
        }

        private void EnsureSchemaLocked()
        {
            // 新库建表
            ExecuteNonQueryLocked(@"
CREATE TABLE IF NOT EXISTS metric (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    snapshot_utc TEXT NOT NULL,
    snapshot_local TEXT NOT NULL,
    interval_ms INTEGER NOT NULL,

    cpu_usage_percent REAL,

    physical_memory_usage_percent REAL,
    physical_memory_used_gb REAL,
    physical_memory_total_gb REAL,

    virtual_memory_usage_percent REAL,
    virtual_memory_used_gb REAL,
    virtual_memory_total_gb REAL,

    cpu_selected_temp_c REAL,
    cpu_package_temp_c REAL,
    cpu_core_max_temp_c REAL,

    motherboard_temp_c REAL,
    
    -- 保留原单体字段以向下兼容旧数据或主卡快照
    nvidia_temp_c REAL,
    nvidia_vram_usage_percent REAL,
    nvidia_vram_used_gb REAL,
    nvidia_vram_total_gb REAL,

    disk_json TEXT,
    nvidia_json TEXT, -- 💡 新库：增加多显卡全量 JSON 槽位

    has_missing_values INTEGER NOT NULL DEFAULT 0,
    missing_text TEXT,

    metric_text TEXT
);");

            ExecuteNonQueryLocked(@"
CREATE TABLE IF NOT EXISTS ping (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    snapshot_utc TEXT NOT NULL,
    snapshot_local TEXT NOT NULL,
    ping_json TEXT
);");

            ExecuteNonQueryLocked(@"
CREATE TABLE IF NOT EXISTS process (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    snapshot_utc TEXT NOT NULL,
    snapshot_local TEXT NOT NULL,
    process_json TEXT
);");

            // 旧库迁移：缺列则自动补列（生产环境无缝升级）
            EnsureColumnExistsLocked("metric", "disk_json", "TEXT");
            EnsureColumnExistsLocked("metric", "nvidia_json", "TEXT"); // 💡 旧库迁移：如果没有该列则自动追加
            EnsureColumnExistsLocked("metric", "has_missing_values", "INTEGER NOT NULL DEFAULT 0");
            EnsureColumnExistsLocked("metric", "missing_text", "TEXT");
            EnsureColumnExistsLocked("metric", "metric_text", "TEXT");

            EnsureColumnExistsLocked("ping", "ping_json", "TEXT");
            EnsureColumnExistsLocked("process", "process_json", "TEXT");

            // 索引只建一次
            ExecuteNonQueryLocked(@"CREATE INDEX IF NOT EXISTS idx_metric_snapshot_utc ON metric(snapshot_utc);");
            ExecuteNonQueryLocked(@"CREATE INDEX IF NOT EXISTS idx_ping_snapshot_utc ON ping(snapshot_utc);");
            ExecuteNonQueryLocked(@"CREATE INDEX IF NOT EXISTS idx_process_snapshot_utc ON process(snapshot_utc);");
        }

        private void EnsureColumnExistsLocked(string tableName, string columnName, string columnDefinition)
        {
            using (var cmd = _connection.CreateCommand())
            {
                cmd.CommandText = $"PRAGMA table_info({tableName});";

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var name = Convert.ToString(reader["name"], CultureInfo.InvariantCulture);
                        if (string.Equals(name, columnName, StringComparison.OrdinalIgnoreCase))
                            return;
                    }
                }
            }

            ExecuteNonQueryLocked($"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};");
        }

        private void InsertMetricRowLocked(
            SQLiteTransaction tx,
            DateTime snapshotLocalTime,
            int intervalMs,
            MonitorSnapshot s,
            string metricText,
            string diskJson,
            string nvidiaJson, // 💡 接收参数
            bool hasMissingValues,
            string missingText)
        {
            using (var cmd = _connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO metric (
    snapshot_utc,
    snapshot_local,
    interval_ms,
    cpu_usage_percent,
    physical_memory_usage_percent,
    physical_memory_used_gb,
    physical_memory_total_gb,
    virtual_memory_usage_percent,
    virtual_memory_used_gb,
    virtual_memory_total_gb,
    cpu_selected_temp_c,
    cpu_package_temp_c,
    cpu_core_max_temp_c,
    motherboard_temp_c,
    nvidia_temp_c,
    nvidia_vram_usage_percent,
    nvidia_vram_used_gb,
    nvidia_vram_total_gb,
    disk_json,
    nvidia_json, -- 💡 映射入库
    has_missing_values,
    missing_text,
    metric_text
) VALUES (
    @snapshot_utc,
    @snapshot_local,
    @interval_ms,
    @cpu_usage_percent,
    @physical_memory_usage_percent,
    @physical_memory_used_gb,
    @physical_memory_total_gb,
    @virtual_memory_usage_percent,
    @virtual_memory_used_gb,
    @virtual_memory_total_gb,
    @cpu_selected_temp_c,
    @cpu_package_temp_c,
    @cpu_core_max_temp_c,
    @motherboard_temp_c,
    @nvidia_temp_c,
    @nvidia_vram_usage_percent,
    @nvidia_vram_used_gb,
    @nvidia_vram_total_gb,
    @disk_json,
    @nvidia_json, -- 💡 绑定参数
    @has_missing_values,
    @missing_text,
    @metric_text
);";

                cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@interval_ms", intervalMs);

                cmd.Parameters.AddWithValue("@cpu_usage_percent", DbValue(s.CpuUsagePercent));
                cmd.Parameters.AddWithValue("@physical_memory_usage_percent", DbValue(s.PhysicalMemoryUsagePercent));
                cmd.Parameters.AddWithValue("@physical_memory_used_gb", DbValue(s.PhysicalMemoryUsedGB));
                cmd.Parameters.AddWithValue("@physical_memory_total_gb", DbValue(s.PhysicalMemoryTotalGB));
                cmd.Parameters.AddWithValue("@virtual_memory_usage_percent", DbValue(s.VirtualMemoryUsagePercent));
                cmd.Parameters.AddWithValue("@virtual_memory_used_gb", DbValue(s.VirtualMemoryUsedGB));
                cmd.Parameters.AddWithValue("@virtual_memory_total_gb", DbValue(s.VirtualMemoryTotalGB));
                cmd.Parameters.AddWithValue("@cpu_selected_temp_c", DbValue(s.SelectedCpuTemperatureC));
                cmd.Parameters.AddWithValue("@cpu_package_temp_c", DbValue(s.CpuPackageTemperatureC));
                cmd.Parameters.AddWithValue("@cpu_core_max_temp_c", DbValue(s.CpuCoreMaxTemperatureC));
                cmd.Parameters.AddWithValue("@motherboard_temp_c", DbValue(s.MotherboardTemperatureC));

                // 此时 s.NvidiaTemperatureC 等单体字段存储的是前述步骤生成的兼容聚合数据（如最高温和主卡显存）
                cmd.Parameters.AddWithValue("@nvidia_temp_c", DbValue(s.NvidiaTemperatureC));
                cmd.Parameters.AddWithValue("@nvidia_vram_usage_percent", DbValue(s.NvidiaVramUsagePercent));
                cmd.Parameters.AddWithValue("@nvidia_vram_used_gb", DbValue(s.NvidiaVramUsedGB));
                cmd.Parameters.AddWithValue("@nvidia_vram_total_gb", DbValue(s.NvidiaVramTotalGB));

                cmd.Parameters.AddWithValue("@disk_json", DbValue(diskJson));
                cmd.Parameters.AddWithValue("@nvidia_json", DbValue(nvidiaJson)); // 💡 赋值
                cmd.Parameters.AddWithValue("@has_missing_values", hasMissingValues ? 1 : 0);
                cmd.Parameters.AddWithValue("@missing_text", DbValue(missingText));
                cmd.Parameters.AddWithValue("@metric_text", DbValue(metricText));

                cmd.ExecuteNonQuery();
            }
        }

        private void InsertPingRowLocked(SQLiteTransaction tx, DateTime snapshotLocalTime, string pingJson)
        {
            using (var cmd = _connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO ping (
    snapshot_utc,
    snapshot_local,
    ping_json
) VALUES (
    @snapshot_utc,
    @snapshot_local,
    @ping_json
);";

                cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@ping_json", DbValue(pingJson));

                cmd.ExecuteNonQuery();
            }
        }

        private void InsertProcessRowLocked(SQLiteTransaction tx, DateTime snapshotLocalTime, string processJson)
        {
            using (var cmd = _connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO process (
    snapshot_utc,
    snapshot_local,
    process_json
) VALUES (
    @snapshot_utc,
    @snapshot_local,
    @process_json
);";

                cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("@process_json", DbValue(processJson));

                cmd.ExecuteNonQuery();
            }
        }

        private void ExecuteNonQueryLocked(string sql)
        {
            using (var cmd = _connection.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }
        }

        private static object DbValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? (object)DBNull.Value : value;
        }

        private static object DbValue(double? value)
        {
            return value.HasValue ? (object)value.Value : DBNull.Value;
        }

        private static object DbValue(long? value)
        {
            return value.HasValue ? (object)value.Value : DBNull.Value;
        }

        private static object DbValue(int? value)
        {
            return value.HasValue ? (object)value.Value : DBNull.Value;
        }

        private static object DbValue(bool value)
        {
            return value ? 1 : 0;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SnapshotSqliteStore));
        }
    }
}