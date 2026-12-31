// using System;
// using System.Data.SQLite;
// using System.Globalization;
// using System.IO;
//
// namespace HardwareMonitorService.Core
// {
//     public sealed class SqliteRetentionMaintenance : IDisposable
//     {
//         private readonly string _dbPath;
//         private readonly string _connectionString;
//
//         public SqliteRetentionMaintenance(string dbPath)
//         {
//             if (string.IsNullOrWhiteSpace(dbPath))
//                 throw new ArgumentException("dbPath is null or empty.", nameof(dbPath));
//
//             _dbPath = dbPath;
//
//             // 维护连接尽量轻量：不要在这里做 journal_mode / auto_vacuum / schema bootstrap
//             _connectionString =
//                 $"Data Source={_dbPath};Version=3;Pooling=False;Busy Timeout=1000;Synchronous=NORMAL;";
//         }
//
//         public bool DatabaseExists()
//         {
//             return File.Exists(_dbPath);
//         }
//
//         public bool HasAnyData()
//         {
//             if (!DatabaseExists())
//                 return false;
//
//             using (var con = new SQLiteConnection(_connectionString))
//             {
//                 con.Open();
//                 ExecuteNonQuery(con, "PRAGMA busy_timeout = 1000;");
//
//                 return HasAnyRows(con, "metric")
//                     || HasAnyRows(con, "ping")
//                     || HasAnyRows(con, "process");
//             }
//         }
//
//         public RetentionCleanupResult CleanupRetention(
//             DateTime cutoffUtc,
//             int batchSize,
//             bool vacuumAfterCleanup,
//             int vacuumPagesPerCycle)
//         {
//             var result = new RetentionCleanupResult();
//
//             if (!DatabaseExists())
//                 return result;
//
//             using (var con = new SQLiteConnection(_connectionString))
//             {
//                 con.Open();
//                 ExecuteNonQuery(con, "PRAGMA busy_timeout = 1000;");
//                 ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");
//
//                 result.MetricDeletedRows = DeleteOlderRowsInBatches(con, "metric", cutoffUtc, batchSize);
//                 result.PingDeletedRows = DeleteOlderRowsInBatches(con, "ping", cutoffUtc, batchSize);
//                 result.ProcessDeletedRows = DeleteOlderRowsInBatches(con, "process", cutoffUtc, batchSize);
//
//                 if (result.TotalDeletedRows > 0)
//                 {
//                     // 先截断 WAL
//                     ExecuteNonQuery(con, "PRAGMA wal_checkpoint(TRUNCATE);");
//
//                     // 再做增量压缩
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
//             int totalDeleted = 0;
//             string cutoffText = cutoffUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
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
//         private static bool HasAnyRows(SQLiteConnection con, string tableName)
//         {
//             using (var cmd = con.CreateCommand())
//             {
//                 cmd.CommandText = $"SELECT 1 FROM {tableName} LIMIT 1;";
//                 var obj = cmd.ExecuteScalar();
//                 return obj != null && obj != DBNull.Value;
//             }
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
//         public void Dispose()
//         {
//         }
//     }
//
//     public sealed class RetentionCleanupResult
//     {
//         public int MetricDeletedRows { get; set; }
//         public int PingDeletedRows { get; set; }
//         public int ProcessDeletedRows { get; set; }
//
//         public int TotalDeletedRows
//         {
//             get { return MetricDeletedRows + PingDeletedRows + ProcessDeletedRows; }
//         }
//
//         public bool VacuumExecuted { get; set; }
//     }
// }

using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;

namespace HardwareMonitorService.Core
{
    /// <summary>
    /// SQLite 历史保留维护器。
    /// 分批删除过期快照，历史页损坏时可按保留期限重建快照库。
    /// </summary>
    public sealed class SqliteRetentionMaintenance : IDisposable
    {
        private readonly string _dbPath;
        private readonly string _connectionString;
        private readonly object _sync = new object();
        private bool _disposed;

        /// <summary>指定要执行历史数据清理的 SQLite 数据库。</summary>
        /// <param name="dbPath">待维护的数据库文件路径。</param>
        public SqliteRetentionMaintenance(string dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath))
                throw new ArgumentException("dbPath is null or empty.", nameof(dbPath));

            _dbPath = dbPath;

            // 维护连接尽量轻量，避免 pool 与长时驻留带来的抖动。
            _connectionString =
                $"Data Source={_dbPath};Version=3;Pooling=False;Busy Timeout=1000;Journal Mode=Default;FailIfMissing=True;Synchronous=NORMAL;";
        }

        /// <summary>历史数据清理所使用的数据库文件路径。</summary>
        public string DatabasePath
        {
            get { return _dbPath; }
        }

        /// <summary>检查数据库文件是否存在。</summary>
        /// <returns>文件存在时返回 true。</returns>
        public bool DatabaseExists()
        {
            ThrowIfDisposed();
            return File.Exists(_dbPath);
        }

        /// <summary>检查指标、网络探测和进程表中是否已有快照。</summary>
        /// <returns>任一表包含数据时返回 true，数据库不存在时返回 false。</returns>
        public bool HasAnyData()
        {
            ThrowIfDisposed();

            if (!DatabaseExists())
                return false;

            lock (_sync)
            {
                using (var con = OpenConnection())
                {
                    // 不在这里做 schema 初始化，只做最小必要设置
                    ExecuteNonQuery(con, "PRAGMA busy_timeout = 1000;");
                    ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");

                    return HasAnyRows(con, "metric")
                        || HasAnyRows(con, "ping")
                        || HasAnyRows(con, "process");
                }
            }
        }

        /// <summary>按表分批删除早于截止时间的快照，并按配置回收空闲页。</summary>
        /// <param name="cutoffUtc">过期数据的 UTC 截止时间。</param>
        /// <param name="batchSize">每批删除的行数上限，小于 100 时按 100 处理。</param>
        /// <param name="vacuumAfterCleanup">删除数据后是否尝试执行增量空间回收。</param>
        /// <param name="vacuumPagesPerCycle">本轮最多回收的页数，非正值表示由 SQLite 决定。</param>
        /// <returns>各表删除行数及增量空间回收的执行状态。</returns>
        public RetentionCleanupResult CleanupRetention(
            DateTime cutoffUtc,
            int batchSize,
            bool vacuumAfterCleanup,
            int vacuumPagesPerCycle)
        {
            ThrowIfDisposed();

            var result = new RetentionCleanupResult();

            if (!DatabaseExists())
                return result;

            if (batchSize < 100)
                batchSize = 100;

            lock (_sync)
            {
                using (var con = OpenConnection())
                {
                    ExecuteNonQuery(con, "PRAGMA busy_timeout = 1000;");
                    ExecuteNonQuery(con, "PRAGMA foreign_keys = ON;");

                    // 某张表的过期页损坏时，其他表仍可独立提交清理批次。
                    SQLiteException corruption = null;
                    int CleanTable(string table)
                    {
                        try
                        {
                            return DeleteOlderRowsInBatches(con, table, cutoffUtc, batchSize);
                        }
                        catch (SQLiteException ex) when (IsCorrupt(ex))
                        {
                            corruption = ex;
                            return 0;
                        }
                    }

                    result.MetricDeletedRows = CleanTable("metric");
                    result.PingDeletedRows = CleanTable("ping");
                    result.ProcessDeletedRows = CleanTable("process");
                    if (corruption != null)
                        throw corruption;

                    if (result.TotalDeletedRows > 0)
                    {
                        // 先截断 WAL，降低 WAL 文件滞留
                        ExecuteNonQuery(con, "PRAGMA wal_checkpoint(TRUNCATE);");

                        // 只有数据库启用了 incremental auto vacuum 时，增量压缩才真正有效
                        // 这里不强行 VACUUM，避免重锁与长时间阻塞
                        if (vacuumAfterCleanup && IsIncrementalAutoVacuumEnabled(con))
                        {
                            if (vacuumPagesPerCycle > 0)
                                ExecuteNonQuery(con, $"PRAGMA incremental_vacuum({vacuumPagesPerCycle});");
                            else
                                ExecuteNonQuery(con, "PRAGMA incremental_vacuum;");

                            result.VacuumExecuted = true;
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>结束本维护实例的使用，后续数据库操作将被拒绝。</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        private SQLiteConnection OpenConnection()
        {
            var con = new SQLiteConnection(_connectionString);
            try
            {
                con.Open();
                return con;
            }
            catch
            {
                con.Dispose();
                throw;
            }
        }

        internal static bool IsCorrupt(SQLiteException ex)
        {
            return ((int)ex.ResultCode & 0xff) == (int)SQLiteErrorCode.Corrupt;
        }

        // 仅在历史页损坏且采集写入已暂停时调用。通过时间索引避开损坏的过期页。
        internal void RebuildRetainedData(DateTime cutoffUtc)
        {
            ThrowIfDisposed();
            var candidate = _dbPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var store = new SnapshotSqliteStore(candidate))
                    store.Initialize();

                using (var con = OpenConnection())
                {
                    using (var attach = con.CreateCommand())
                    {
                        attach.CommandText = "ATTACH DATABASE @path AS fresh;";
                        attach.Parameters.AddWithValue("@path", candidate);
                        attach.ExecuteNonQuery();
                    }

                    using (var tx = con.BeginTransaction())
                    {
                        // 旧版库通过 ALTER TABLE 追加过列，按列名写入，不能假定列顺序一致。
                        if (Convert.ToInt32(Scalar(con, @"SELECT COUNT(*) FROM main.sqlite_master
                            WHERE type IN ('table','view','trigger') AND name NOT IN
                            ('metric','ping','process','sqlite_sequence') AND name NOT GLOB 'sqlite_*'")) != 0)
                            throw new InvalidDataException("存在其他业务表或触发器，已取消自动替换。");

                        var cutoff = cutoffUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
                        foreach (var table in new[] { "metric", "ping", "process" })
                            CopyRetainedRows(con, table, cutoff);

                        // 即使某张表仅有过期记录，也要保留已分配的最大自增编号。
                        ExecuteNonQuery(con, @"DELETE FROM fresh.sqlite_sequence;
                            INSERT INTO fresh.sqlite_sequence(name, seq)
                            SELECT name, seq FROM main.sqlite_sequence
                            WHERE name IN ('metric', 'ping', 'process');");
                        tx.Commit();
                    }

                    var check = Convert.ToString(Scalar(con, "PRAGMA fresh.integrity_check;"));
                    if (check != "ok")
                        throw new InvalidDataException("保留库完整性检查失败：" + check);

                    ExecuteNonQuery(con, "DETACH DATABASE fresh;");
                }

                // 旧库和新库均须完成 WAL 合并，且没有其他进程占用旧库。
                using (File.Open(_dbPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Delete))
                {
                    foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
                    {
                        if (File.Exists(_dbPath + suffix) || File.Exists(candidate + suffix))
                            throw new IOException("SQLite 日志文件仍在使用，已取消替换。");
                    }
                    File.Replace(candidate, _dbPath, null);
                }
            }
            finally
            {
                foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
                    File.Delete(candidate + suffix);
            }
        }

        private static object Scalar(SQLiteConnection con, string sql)
        {
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = sql;
                return cmd.ExecuteScalar();
            }
        }

        private static void CopyRetainedRows(SQLiteConnection con, string table, string cutoff)
        {
            var columns = Convert.ToString(Scalar(con,
                $"SELECT group_concat('[' || name || ']') FROM pragma_table_info('{table}', 'fresh');"));
            if (string.IsNullOrEmpty(columns) ||
                Convert.ToInt32(Scalar(con, $"SELECT count(*) FROM pragma_table_info('{table}', 'main');")) != columns.Split(',').Length)
                throw new InvalidDataException($"无法匹配 {table} 表结构。");

            using (var cmd = con.CreateCommand())
            {
                cmd.Parameters.AddWithValue("@cutoff", cutoff);
                string retained = $"FROM main.{table} INDEXED BY idx_{table}_snapshot_utc WHERE snapshot_utc >= @cutoff";
                cmd.CommandText = $"INSERT INTO fresh.{table} ({columns}) SELECT {columns} {retained};";
                int copied = cmd.ExecuteNonQuery();

                // 用覆盖索引核对数量，再按主键读取保留区，核对时间及各字段。
                cmd.CommandText = $"SELECT COUNT(*) {retained};";
                if (copied != Convert.ToInt32(cmd.ExecuteScalar()))
                    throw new InvalidDataException($"{table} 保留记录数量不符。");

                if (copied == 0)
                {
                    // 全部数据已过期时只检查最新一条，避免扫描已知损坏的历史页。
                    cmd.CommandText = $"SELECT snapshot_utc FROM main.{table} NOT INDEXED ORDER BY id DESC LIMIT 1;";
                    var latest = Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                    if (string.CompareOrdinal(latest, cutoff) >= 0)
                        throw new InvalidDataException($"{table} 时间索引遗漏最新快照。");
                    return;
                }

                cmd.CommandText = $@"SELECT EXISTS(
                    SELECT {columns} FROM main.{table} NOT INDEXED
                    WHERE id >= (SELECT MIN(id) FROM fresh.{table})
                      AND snapshot_utc >= @cutoff
                    EXCEPT SELECT {columns} FROM fresh.{table});";
                if (Convert.ToInt32(cmd.ExecuteScalar()) != 0)
                    throw new InvalidDataException($"{table} 保留记录内容不符。");
            }
        }

        private static int DeleteOlderRowsInBatches(SQLiteConnection con, string tableName, DateTime cutoffUtc, int batchSize)
        {
            var totalDeleted = 0;
            var cutoffText = cutoffUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

            while (true)
            {
                int deletedThisRound;

                using (var tx = con.BeginTransaction())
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
                    tx.Commit();
                }

                totalDeleted += deletedThisRound;

                if (deletedThisRound <= 0)
                    break;
            }

            return totalDeleted;
        }

        private static bool HasAnyRows(SQLiteConnection con, string tableName)
        {
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = $"SELECT 1 FROM {tableName} LIMIT 1;";
                var obj = cmd.ExecuteScalar();
                return obj != null && obj != DBNull.Value;
            }
        }

        private static bool IsIncrementalAutoVacuumEnabled(SQLiteConnection con)
        {
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "PRAGMA auto_vacuum;";
                var value = cmd.ExecuteScalar();

                // 0 = NONE, 1 = FULL, 2 = INCREMENTAL
                if (value == null || value == DBNull.Value)
                    return false;

                try
                {
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture) == 2;
                }
                catch
                {
                    return false;
                }
            }
        }

        private static void ExecuteNonQuery(SQLiteConnection con, string sql)
        {
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SqliteRetentionMaintenance));
        }
    }

    /// <summary>一次历史数据清理的删除统计和空间回收结果。</summary>
    public sealed class RetentionCleanupResult
    {
        /// <summary>本次从硬件指标表删除的行数。</summary>
        public int MetricDeletedRows { get; set; }
        /// <summary>本次从网络探测表删除的行数。</summary>
        public int PingDeletedRows { get; set; }
        /// <summary>本次从进程快照表删除的行数。</summary>
        public int ProcessDeletedRows { get; set; }

        /// <summary>本次从三张快照表删除的总行数。</summary>
        public int TotalDeletedRows
        {
            get { return MetricDeletedRows + PingDeletedRows + ProcessDeletedRows; }
        }

        /// <summary>本次清理是否执行了 SQLite 增量空间回收。</summary>
        public bool VacuumExecuted { get; set; }
    }
}