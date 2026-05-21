// using System;
// using System.Collections.Generic;
// using System.Data.SQLite;
// using System.Globalization;
// using System.IO;
// using System.Linq;
// using HardwareMonitorService.Providers;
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
//             _connectionString =
//                 $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=True;Busy Timeout=5000;";
//         }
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
//                 if (!File.Exists(_dbPath))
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
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS monitor_snapshot (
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
//     has_missing_values INTEGER NOT NULL DEFAULT 0,
//     missing_text TEXT,
//
//     metric_text TEXT,
//     ping_text TEXT,
//     process_text TEXT
// );");
//
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS snapshot_disk_io (
//     id INTEGER PRIMARY KEY AUTOINCREMENT,
//     snapshot_id INTEGER NOT NULL,
//     disk_name TEXT,
//     read_mbps REAL,
//     write_mbps REAL,
//     FOREIGN KEY(snapshot_id) REFERENCES monitor_snapshot(id) ON DELETE CASCADE
// );");
//
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS snapshot_network (
//     id INTEGER PRIMARY KEY AUTOINCREMENT,
//     snapshot_id INTEGER NOT NULL,
//     target TEXT NOT NULL,
//     is_reachable INTEGER NOT NULL,
//     roundtrip_ms INTEGER,
//     status TEXT,
//     FOREIGN KEY(snapshot_id) REFERENCES monitor_snapshot(id) ON DELETE CASCADE
// );");
//
//                     ExecuteNonQuery(con, @"
// CREATE TABLE IF NOT EXISTS snapshot_process (
//     id INTEGER PRIMARY KEY AUTOINCREMENT,
//     snapshot_id INTEGER NOT NULL,
//     process_name TEXT,
//     display_name TEXT,
//     is_running INTEGER NOT NULL,
//     instance_count INTEGER NOT NULL,
//     pids_csv TEXT,
//     cpu_usage_percent REAL,
//     working_set_mb REAL,
//     working_set_bytes INTEGER,
//     FOREIGN KEY(snapshot_id) REFERENCES monitor_snapshot(id) ON DELETE CASCADE
// );");
//
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_monitor_snapshot_utc ON monitor_snapshot(snapshot_utc);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_snapshot_disk_io_snapshot_id ON snapshot_disk_io(snapshot_id);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_snapshot_network_snapshot_id ON snapshot_network(snapshot_id);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_snapshot_process_snapshot_id ON snapshot_process(snapshot_id);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_snapshot_network_target ON snapshot_network(target);");
//                     ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_snapshot_process_name ON snapshot_process(process_name);");
//                 }
//
//                 _initialized = true;
//             }
//         }
//
//         public long InsertSnapshot(
//             DateTime snapshotLocalTime,
//             int intervalMs,
//             MonitorSnapshot s,
//             string metricText,
//             string pingText,
//             string processText,
//             bool hasMissingValues,
//             string missingText)
//         {
//             lock (_sync)
//             {
//                 EnsureInitialized();
//
//                 using (var con = new SQLiteConnection(_connectionString))
//                 {
//                     con.Open();
//
//                     ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
//                     ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");
//
//                     using (var tx = con.BeginTransaction())
//                     {
//                         long snapshotId;
//
//                         using (var cmd = con.CreateCommand())
//                         {
//                             cmd.Transaction = tx;
//                             cmd.CommandText = @"
// INSERT INTO monitor_snapshot (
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
//     has_missing_values,
//     missing_text,
//     metric_text,
//     ping_text,
//     process_text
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
//     @has_missing_values,
//     @missing_text,
//     @metric_text,
//     @ping_text,
//     @process_text
// );
// SELECT last_insert_rowid();";
//
//                             cmd.Parameters.AddWithValue("@snapshot_utc", snapshotLocalTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
//                             cmd.Parameters.AddWithValue("@snapshot_local", snapshotLocalTime.ToString("O", CultureInfo.InvariantCulture));
//                             cmd.Parameters.AddWithValue("@interval_ms", intervalMs);
//
//                             cmd.Parameters.AddWithValue("@cpu_usage_percent", DbValue(s.CpuUsagePercent));
//
//                             cmd.Parameters.AddWithValue("@physical_memory_usage_percent", DbValue(s.PhysicalMemoryUsagePercent));
//                             cmd.Parameters.AddWithValue("@physical_memory_used_gb", DbValue(s.PhysicalMemoryUsedGB));
//                             cmd.Parameters.AddWithValue("@physical_memory_total_gb", DbValue(s.PhysicalMemoryTotalGB));
//
//                             cmd.Parameters.AddWithValue("@virtual_memory_usage_percent", DbValue(s.VirtualMemoryUsagePercent));
//                             cmd.Parameters.AddWithValue("@virtual_memory_used_gb", DbValue(s.VirtualMemoryUsedGB));
//                             cmd.Parameters.AddWithValue("@virtual_memory_total_gb", DbValue(s.VirtualMemoryTotalGB));
//
//                             cmd.Parameters.AddWithValue("@cpu_selected_temp_c", DbValue(s.SelectedCpuTemperatureC));
//                             cmd.Parameters.AddWithValue("@cpu_package_temp_c", DbValue(s.CpuPackageTemperatureC));
//                             cmd.Parameters.AddWithValue("@cpu_core_max_temp_c", DbValue(s.CpuCoreMaxTemperatureC));
//
//                             cmd.Parameters.AddWithValue("@motherboard_temp_c", DbValue(s.MotherboardTemperatureC));
//                             cmd.Parameters.AddWithValue("@nvidia_temp_c", DbValue(s.NvidiaTemperatureC));
//
//                             cmd.Parameters.AddWithValue("@nvidia_vram_usage_percent", DbValue(s.NvidiaVramUsagePercent));
//                             cmd.Parameters.AddWithValue("@nvidia_vram_used_gb", DbValue(s.NvidiaVramUsedGB));
//                             cmd.Parameters.AddWithValue("@nvidia_vram_total_gb", DbValue(s.NvidiaVramTotalGB));
//
//                             cmd.Parameters.AddWithValue("@has_missing_values", hasMissingValues ? 1 : 0);
//                             cmd.Parameters.AddWithValue("@missing_text", DbValue(missingText));
//
//                             cmd.Parameters.AddWithValue("@metric_text", DbValue(metricText));
//                             cmd.Parameters.AddWithValue("@ping_text", DbValue(pingText));
//                             cmd.Parameters.AddWithValue("@process_text", DbValue(processText));
//
//                             snapshotId = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
//                         }
//
//                         InsertDiskRows(con, tx, snapshotId, s.DiskIoReadings);
//                         InsertNetworkRows(con, tx, snapshotId, s.NetworkReachabilityReadings);
//                         InsertProcessRows(con, tx, snapshotId, s.ProcessUsages);
//
//                         tx.Commit();
//                         return snapshotId;
//                     }
//                 }
//             }
//         }
//
//         private static void InsertDiskRows(
//             SQLiteConnection con,
//             SQLiteTransaction tx,
//             long snapshotId,
//             IReadOnlyList<DiskIoReading> rows)
//         {
//             if (rows == null || rows.Count == 0)
//                 return;
//
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.Transaction = tx;
//                 cmd.CommandText = @"
// INSERT INTO snapshot_disk_io (
//     snapshot_id,
//     disk_name,
//     read_mbps,
//     write_mbps
// ) VALUES (
//     @snapshot_id,
//     @disk_name,
//     @read_mbps,
//     @write_mbps
// );";
//
//                 cmd.Parameters.AddWithValue("@snapshot_id", snapshotId);
//                 var pDiskName = cmd.Parameters.AddWithValue("@disk_name", DBNull.Value);
//                 var pRead = cmd.Parameters.AddWithValue("@read_mbps", DBNull.Value);
//                 var pWrite = cmd.Parameters.AddWithValue("@write_mbps", DBNull.Value);
//
//                 foreach (var row in rows)
//                 {
//                     pDiskName.Value = DbValue(row.Name);
//                     pRead.Value = DbValue(row.ReadMBps);
//                     pWrite.Value = DbValue(row.WriteMBps);
//                     cmd.ExecuteNonQuery();
//                 }
//             }
//         }
//
//         private static void InsertNetworkRows(
//             SQLiteConnection con,
//             SQLiteTransaction tx,
//             long snapshotId,
//             IReadOnlyList<NetworkReachabilityReading> rows)
//         {
//             if (rows == null || rows.Count == 0)
//                 return;
//
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.Transaction = tx;
//                 cmd.CommandText = @"
// INSERT INTO snapshot_network (
//     snapshot_id,
//     target,
//     is_reachable,
//     roundtrip_ms,
//     status
// ) VALUES (
//     @snapshot_id,
//     @target,
//     @is_reachable,
//     @roundtrip_ms,
//     @status
// );";
//
//                 cmd.Parameters.AddWithValue("@snapshot_id", snapshotId);
//                 var pTarget = cmd.Parameters.AddWithValue("@target", DBNull.Value);
//                 var pReachable = cmd.Parameters.AddWithValue("@is_reachable", 0);
//                 var pRtt = cmd.Parameters.AddWithValue("@roundtrip_ms", DBNull.Value);
//                 var pStatus = cmd.Parameters.AddWithValue("@status", DBNull.Value);
//
//                 foreach (var row in rows)
//                 {
//                     pTarget.Value = DbValue(row.Target);
//                     pReachable.Value = row.IsReachable ? 1 : 0;
//                     pRtt.Value = DbValue(row.RoundTripTimeMs);
//                     pStatus.Value = DbValue(row.Status);
//                     cmd.ExecuteNonQuery();
//                 }
//             }
//         }
//
//         private static void InsertProcessRows(
//             SQLiteConnection con,
//             SQLiteTransaction tx,
//             long snapshotId,
//             IReadOnlyList<ProcessUsageReading> rows)
//         {
//             if (rows == null || rows.Count == 0)
//                 return;
//
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.Transaction = tx;
//                 cmd.CommandText = @"
// INSERT INTO snapshot_process (
//     snapshot_id,
//     process_name,
//     display_name,
//     is_running,
//     instance_count,
//     pids_csv,
//     cpu_usage_percent,
//     working_set_mb,
//     working_set_bytes
// ) VALUES (
//     @snapshot_id,
//     @process_name,
//     @display_name,
//     @is_running,
//     @instance_count,
//     @pids_csv,
//     @cpu_usage_percent,
//     @working_set_mb,
//     @working_set_bytes
// );";
//
//                 cmd.Parameters.AddWithValue("@snapshot_id", snapshotId);
//                 var pProcessName = cmd.Parameters.AddWithValue("@process_name", DBNull.Value);
//                 var pDisplayName = cmd.Parameters.AddWithValue("@display_name", DBNull.Value);
//                 var pIsRunning = cmd.Parameters.AddWithValue("@is_running", 0);
//                 var pInstanceCount = cmd.Parameters.AddWithValue("@instance_count", 0);
//                 var pPidsCsv = cmd.Parameters.AddWithValue("@pids_csv", DBNull.Value);
//                 var pCpu = cmd.Parameters.AddWithValue("@cpu_usage_percent", DBNull.Value);
//                 var pWorkingSetMb = cmd.Parameters.AddWithValue("@working_set_mb", DBNull.Value);
//                 var pWorkingSetBytes = cmd.Parameters.AddWithValue("@working_set_bytes", DBNull.Value);
//
//                 foreach (var row in rows)
//                 {
//                     pProcessName.Value = DbValue(row.ProcessName);
//                     pDisplayName.Value = DbValue(row.DisplayName);
//                     pIsRunning.Value = row.IsRunning ? 1 : 0;
//                     pInstanceCount.Value = row.InstanceCount;
//                     pPidsCsv.Value = DbValue(row.Pids == null || row.Pids.Count == 0 ? null : string.Join(",", row.Pids));
//                     pCpu.Value = DbValue(row.CpuUsagePercent);
//                     pWorkingSetMb.Value = DbValue(row.WorkingSetMB);
//                     pWorkingSetBytes.Value = DbValue(row.WorkingSetBytes);
//                     cmd.ExecuteNonQuery();
//                 }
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
//         private static object DbValue(long? value)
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
using System.Collections.Generic;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;

namespace HardwareMonitorService.Core
{
    public sealed class SnapshotSqliteStore : IDisposable
    {
        private readonly string _dbPath;
        private readonly string _connectionString;
        private readonly object _sync = new object();
        private bool _initialized;

        public SnapshotSqliteStore(string dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath))
                throw new ArgumentException("dbPath is null or empty.", nameof(dbPath));

            _dbPath = dbPath;
            // _connectionString =
            //     $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=True;Busy Timeout=5000;";
            _connectionString =
                $"Data Source={_dbPath};Version=3;Journal Mode=WAL;Synchronous=NORMAL;Pooling=True;Busy Timeout=1000;";
        }

        public string DatabasePath => _dbPath;

        public void Initialize()
        {
            lock (_sync)
            {
                if (_initialized)
                    return;

                var dir = Path.GetDirectoryName(_dbPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var isNewDatabase = !File.Exists(_dbPath);
                if (isNewDatabase)
                    SQLiteConnection.CreateFile(_dbPath);

                using (var con = new SQLiteConnection(_connectionString))
                {
                    con.Open();

                    ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
                    ExecuteNonQuery(con, "PRAGMA journal_mode = WAL;");
                    ExecuteNonQuery(con, "PRAGMA synchronous = NORMAL;");
                    ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");

                    // 新库创建时开启 incremental auto vacuum
                    // 旧库若不是 incremental，后续清理仍可做，只是文件压缩能力可能受限
                    ExecuteNonQuery(con, "PRAGMA auto_vacuum = INCREMENTAL;");

                    ExecuteNonQuery(con, @"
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
    nvidia_temp_c REAL,

    nvidia_vram_usage_percent REAL,
    nvidia_vram_used_gb REAL,
    nvidia_vram_total_gb REAL,

    disk_json TEXT,

    has_missing_values INTEGER NOT NULL DEFAULT 0,
    missing_text TEXT,

    metric_text TEXT
);");

                    ExecuteNonQuery(con, @"
CREATE TABLE IF NOT EXISTS ping (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    snapshot_utc TEXT NOT NULL,
    snapshot_local TEXT NOT NULL,
    ping_json TEXT
);");

                    ExecuteNonQuery(con, @"
CREATE TABLE IF NOT EXISTS process (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    snapshot_utc TEXT NOT NULL,
    snapshot_local TEXT NOT NULL,
    process_json TEXT
);");

                    ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_metric_snapshot_utc ON metric(snapshot_utc);");
                    ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_ping_snapshot_utc ON ping(snapshot_utc);");
                    ExecuteNonQuery(con, @"CREATE INDEX IF NOT EXISTS idx_process_snapshot_utc ON process(snapshot_utc);");
                }

                _initialized = true;
            }
        }

        public void InsertSnapshot(
            DateTime snapshotLocalTime,
            int intervalMs,
            MonitorSnapshot s,
            string metricText,
            string diskJson,
            string pingJson,
            string processJson,
            bool hasMissingValues,
            string missingText)
        {
            EnsureInitialized();

            using (var con = new SQLiteConnection(_connectionString))
            {
                con.Open();

                ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
                ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");

                using (var tx = con.BeginTransaction())
                {
                    InsertMetricRow(con, tx, snapshotLocalTime, intervalMs, s, metricText, diskJson, hasMissingValues, missingText);
                    InsertPingRow(con, tx, snapshotLocalTime, pingJson);
                    InsertProcessRow(con, tx, snapshotLocalTime, processJson);
                    tx.Commit();
                }
            }
        }

        public RetentionCleanupResult CleanupRetention(DateTime cutoffUtc, int batchSize, bool vacuumAfterCleanup, int vacuumPagesPerCycle)
        {
            EnsureInitialized();

            var result = new RetentionCleanupResult();

            using (var con = new SQLiteConnection(_connectionString))
            {
                con.Open();

                ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
                ExecuteNonQuery(con, "PRAGMA busy_timeout = 5000;");

                result.MetricDeletedRows = DeleteOlderRowsInBatches(con, "metric", cutoffUtc, batchSize);
                result.PingDeletedRows = DeleteOlderRowsInBatches(con, "ping", cutoffUtc, batchSize);
                result.ProcessDeletedRows = DeleteOlderRowsInBatches(con, "process", cutoffUtc, batchSize);

                if (result.TotalDeletedRows > 0)
                {
                    ExecuteNonQuery(con, "PRAGMA wal_checkpoint(TRUNCATE);");

                    if (vacuumAfterCleanup)
                    {
                        if (vacuumPagesPerCycle > 0)
                            ExecuteNonQuery(con, $"PRAGMA incremental_vacuum({vacuumPagesPerCycle});");
                        else
                            ExecuteNonQuery(con, "PRAGMA incremental_vacuum;");
                    }

                    result.VacuumExecuted = vacuumAfterCleanup;
                }
            }

            return result;
        }

        private static int DeleteOlderRowsInBatches(SQLiteConnection con, string tableName, DateTime cutoffUtc, int batchSize)
        {
            if (batchSize < 100)
                batchSize = 100;

            var totalDeleted = 0;
            var cutoffText = cutoffUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

            while (true)
            {
                int deletedThisRound;

                using (var tx = con.BeginTransaction())
                {
                    using (var cmd = con.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = $@"
DELETE FROM {tableName}
WHERE rowid IN (
    SELECT rowid
    FROM {tableName}
    WHERE snapshot_utc < @cutoff_utc
    LIMIT @batch_size
);";

                        cmd.Parameters.AddWithValue("@cutoff_utc", cutoffText);
                        cmd.Parameters.AddWithValue("@batch_size", batchSize);

                        deletedThisRound = cmd.ExecuteNonQuery();
                    }

                    tx.Commit();
                }

                totalDeleted += deletedThisRound;

                if (deletedThisRound <= 0)
                    break;
            }

            return totalDeleted;
        }

        private static void InsertMetricRow(
            SQLiteConnection con,
            SQLiteTransaction tx,
            DateTime snapshotLocalTime,
            int intervalMs,
            MonitorSnapshot s,
            string metricText,
            string diskJson,
            bool hasMissingValues,
            string missingText)
        {
            using (var cmd = con.CreateCommand())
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
                cmd.Parameters.AddWithValue("@nvidia_temp_c", DbValue(s.NvidiaTemperatureC));
                cmd.Parameters.AddWithValue("@nvidia_vram_usage_percent", DbValue(s.NvidiaVramUsagePercent));
                cmd.Parameters.AddWithValue("@nvidia_vram_used_gb", DbValue(s.NvidiaVramUsedGB));
                cmd.Parameters.AddWithValue("@nvidia_vram_total_gb", DbValue(s.NvidiaVramTotalGB));
                cmd.Parameters.AddWithValue("@disk_json", DbValue(diskJson));
                cmd.Parameters.AddWithValue("@has_missing_values", hasMissingValues ? 1 : 0);
                cmd.Parameters.AddWithValue("@missing_text", DbValue(missingText));
                cmd.Parameters.AddWithValue("@metric_text", DbValue(metricText));

                cmd.ExecuteNonQuery();
            }
        }

        private static void InsertPingRow(SQLiteConnection con, SQLiteTransaction tx, DateTime snapshotLocalTime, string pingJson)
        {
            using (var cmd = con.CreateCommand())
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

        private static void InsertProcessRow(SQLiteConnection con, SQLiteTransaction tx, DateTime snapshotLocalTime, string processJson)
        {
            using (var cmd = con.CreateCommand())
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

        private void EnsureInitialized()
        {
            if (!_initialized)
                Initialize();
        }

        private static void ExecuteNonQuery(SQLiteConnection con, string sql)
        {
            using (var cmd = con.CreateCommand())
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

        public void Dispose()
        {
            lock (_sync)
            {
                _initialized = false;
            }
        }
    }
}