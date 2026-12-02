using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ClientLedger.Data;

public static class BackupValidator
{
    public static async Task ValidateAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(backupPath))
        {
            throw new FileNotFoundException("备份文件不存在。", backupPath);
        }

        try
        {
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString();

            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            await using (var integrity = connection.CreateCommand())
            {
                integrity.CommandText = "PRAGMA integrity_check;";
                var result = Convert.ToString(await integrity.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
                if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"备份完整性检查失败：{result}");
                }
            }

            await using (var schema = connection.CreateCommand())
            {
                schema.CommandText = "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name IN ('platform_schema_version', 'crm_customer');";
                var count = Convert.ToInt64(await schema.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
                if (count != 2)
                {
                    throw new InvalidDataException("备份文件缺少平台或 CRM 表结构。");
                }
            }
        }
        catch (SqliteException ex)
        {
            throw new InvalidDataException("备份文件不是有效的 SQLite 数据库。", ex);
        }
    }
}