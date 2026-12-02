using System.Text.Json;
using ClientLedger.Foundation.Platform;
using Microsoft.Data.Sqlite;

namespace ClientLedger.Data;

public sealed record PendingRestoreInfo(string SourcePath, DateTimeOffset RequestedUtc);

public sealed class PendingRestoreService(
    IDbConnectionFactory factory,
    AppPaths paths,
    IAppLog log)
{
    public async Task ApplyAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(paths.RestoreMarkerPath))
        {
            return;
        }

        try
        {
            var json = await File.ReadAllTextAsync(paths.RestoreMarkerPath, cancellationToken).ConfigureAwait(false);
            var info = JsonSerializer.Deserialize<PendingRestoreInfo>(json);

            if (info is null || !File.Exists(info.SourcePath))
            {
                log.Warn("待还原的数据文件不存在，已忽略还原请求。");
                File.Delete(paths.RestoreMarkerPath);
                return;
            }

            await BackupValidator.ValidateAsync(info.SourcePath, cancellationToken).ConfigureAwait(false);

            var safetyBackup = Path.Combine(
                paths.BackupDirectory,
                $"pre-restore-apply-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");

            await using (var connection = await factory.OpenAsync(cancellationToken).ConfigureAwait(false))
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "VACUUM INTO $path;";
                command.Parameters.AddWithValue("$path", safetyBackup);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            SqliteConnection.ClearAllPools();

            File.Copy(info.SourcePath, factory.DatabasePath, overwrite: true);
            DeleteIfExists(factory.DatabasePath + "-wal");
            DeleteIfExists(factory.DatabasePath + "-shm");
            File.Delete(paths.RestoreMarkerPath);

            log.Info($"已应用待处理的数据还原，安全备份：{safetyBackup}");
        }
        catch (Exception ex)
        {
            log.Error("应用待处理的数据还原失败。", ex);
        }
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}