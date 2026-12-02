using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using ClientLedger.Data;
using ClientLedger.Foundation.Platform;
using Microsoft.Data.Sqlite;

namespace ClientLedger.Shell.Services;

/// <summary>
/// 平台级数据维护。备份用 VACUUM INTO 而不是直接复制文件：
/// 在有活动连接、WAL 未合并时复制出来的数据库可能是坏的。
/// </summary>
public sealed class DataMaintenanceService(
    IDbConnectionFactory factory,
    AppPaths paths,
    IClock clock,
    IAppLog log)
{
    public Task<string> BackupAsync(CancellationToken cancellationToken = default) =>
        BackupAsync("clientledger", cancellationToken);

    public async Task<string> BackupAsync(string prefix, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(paths.BackupDirectory);

        var target = Path.Combine(
            paths.BackupDirectory,
            $"{prefix}-{clock.UtcNow.ToLocalTime():yyyyMMdd-HHmmss}.db");

        await using var connection = (SqliteConnection)await factory.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $path;";
        command.Parameters.AddWithValue("$path", target);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        log.Info($"数据备份已生成：{target}");
        return target;
    }

    public async Task<string> PrepareRestoreAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        var source = Path.GetFullPath(backupPath);
        var current = Path.GetFullPath(paths.DatabaseFilePath);

        if (string.Equals(source, current, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("不能使用当前正在使用的数据库作为还原源。");
        }

        await BackupValidator.ValidateAsync(source, cancellationToken).ConfigureAwait(false);
        var safetyBackup = await BackupAsync("pre-restore", cancellationToken).ConfigureAwait(false);

        var payload = JsonSerializer.Serialize(new PendingRestoreInfo(source, clock.UtcNow));
        await File.WriteAllTextAsync(paths.RestoreMarkerPath, payload, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        log.Info($"已安排数据还原，源文件：{source}；安全备份：{safetyBackup}。");

        return safetyBackup;
    }

    public void OpenDataFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = paths.DataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            log.Warn("打开数据目录失败。", ex);
        }
    }

    public void OpenLogFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = paths.LogDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            log.Warn("打开日志目录失败。", ex);
        }
    }
}