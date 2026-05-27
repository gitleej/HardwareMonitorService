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
    /// 只负责：判断是否有数据、批量删除过期数据、执行轻量压缩。
    /// 不负责表结构初始化，不走主写入类的 bootstrap 流程。
    /// </summary>
    public sealed class SqliteRetentionMaintenance : IDisposable
    {
        private readonly string _dbPath;
        private readonly string _connectionString;
        private readonly object _sync = new object();
        private bool _disposed;

        public SqliteRetentionMaintenance(string dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath))
                throw new ArgumentException("dbPath is null or empty.", nameof(dbPath));

            _dbPath = dbPath;

            // 维护连接尽量轻量，避免 pool 与长时驻留带来的抖动。
            _connectionString =
                $"Data Source={_dbPath};Version=3;Pooling=False;Busy Timeout=1000;Synchronous=NORMAL;";
        }

        public string DatabasePath
        {
            get { return _dbPath; }
        }

        public bool DatabaseExists()
        {
            ThrowIfDisposed();
            return File.Exists(_dbPath);
        }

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

                    result.MetricDeletedRows = DeleteOlderRowsInBatches(con, "metric", cutoffUtc, batchSize);
                    result.PingDeletedRows = DeleteOlderRowsInBatches(con, "ping", cutoffUtc, batchSize);
                    result.ProcessDeletedRows = DeleteOlderRowsInBatches(con, "process", cutoffUtc, batchSize);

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

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        private SQLiteConnection OpenConnection()
        {
            var con = new SQLiteConnection(_connectionString);
            con.Open();
            return con;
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

    public sealed class RetentionCleanupResult
    {
        public int MetricDeletedRows { get; set; }
        public int PingDeletedRows { get; set; }
        public int ProcessDeletedRows { get; set; }

        public int TotalDeletedRows
        {
            get { return MetricDeletedRows + PingDeletedRows + ProcessDeletedRows; }
        }

        public bool VacuumExecuted { get; set; }
    }
}