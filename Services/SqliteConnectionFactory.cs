using System;
using System.Data;
using System.Threading;
using Microsoft.Data.Sqlite;

namespace DocsTagger.Services
{
    /// <summary>
    /// Открытие соединений с SQLite с прагмами, безопасными для файла на SMB-шаре,
    /// и повторными попытками при блокировках (SQLITE_BUSY/LOCKED).
    /// </summary>
    internal static class SqliteConnectionFactory
    {
        public static SqliteConnection Open(string databasePath)
        {
            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Private,
                Pooling = true,
                DefaultTimeout = 15
            };

            var connection = new SqliteConnection(builder.ToString());
            connection.Open();

            Execute(connection, "PRAGMA foreign_keys = ON;", null);
            Execute(connection, "PRAGMA journal_mode = DELETE;", null);   // WAL по сети запрещён
            Execute(connection, "PRAGMA synchronous = NORMAL;", null);
            Execute(connection, "PRAGMA busy_timeout = 15000;", null);

            return connection;
        }

        public static bool IsTransient(SqliteException exception)
        {
            // 5 = SQLITE_BUSY, 6 = SQLITE_LOCKED, 10 = SQLITE_IOERR, 11 = SQLITE_CORRUPT
            return exception.SqliteErrorCode is 5 or 6 or 10 or 11;
        }

        /// <summary>Повторяет операцию при временных ошибках блокировки/ввода-вывода.</summary>
        public static T WithRetry<T>(Func<T> action, ILog? log, string operation)
        {
            const int maxAttempts = 5;

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return action();
                }
                catch (SqliteException ex) when (IsTransient(ex) && attempt < maxAttempts)
                {
                    var delay = 150 * (int)Math.Pow(2, attempt - 1);
                    log?.Warn($"Операция «{operation}» отложена: {ex.Message}. Повтор через {delay} мс (попытка {attempt}).");
                    Thread.Sleep(delay);
                }
            }
        }

        public static int Execute(
            SqliteConnection connection,
            string sql,
            SqliteTransaction? transaction,
            params (string Name, object? Value)[] parameters)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = transaction;

            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }

            return command.ExecuteNonQuery();
        }

        public static object? ExecuteScalar(
            SqliteConnection connection,
            string sql,
            SqliteTransaction? transaction,
            params (string Name, object? Value)[] parameters)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = transaction;

            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }

            var result = command.ExecuteScalar();
            return result == DBNull.Value ? null : result;
        }

        public static int ExecuteScalarInt(SqliteConnection connection, string sql, SqliteTransaction? transaction)
        {
            var result = ExecuteScalar(connection, sql, transaction);
            return result == null ? 0 : Convert.ToInt32(result);
        }
    }
}
