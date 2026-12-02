using System.IO;
using System.Text;
using ClientLedger.Data;
using ClientLedger.Data.Audit;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Data;
using ClientLedger.Modules.Crm.Domain;
using ClientLedger.Security;
using ClientLedger.Shell.Services;

namespace ClientLedger.Tests;

public sealed class CsvAndBackupTests
{
    [Fact]
    public async Task ExportAndParse_RoundTripsQuotedValues()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (store, csv, _) = CreateServices(scope, factory, clock);

        await store.SaveAsync(new Customer
        {
            Id = "cus_roundtrip",
            Name = "含,逗号\"引号\n换行",
            Industry = "制造业",
            Grade = CustomerGrade.B,
            Status = CustomerStatus.Won
        });

        var path = Path.Combine(scope.Root, "customers.csv");
        Assert.Equal(1, await csv.ExportAsync(path));

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var preview = await csv.ParseAsync(path);
        Assert.Empty(preview.Errors);
        var customer = Assert.Single(preview.Customers);
        Assert.Equal("cus_roundtrip", customer.Id);
        Assert.Equal("含,逗号\"引号\n换行", customer.Name);
        Assert.Equal(CustomerGrade.B, customer.Grade);
        Assert.Equal(CustomerStatus.Won, customer.Status);
    }

    [Fact]
    public async Task ParseAndImport_UpdatesExistingAndCreatesNew()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (store, csv, _) = CreateServices(scope, factory, clock);

        await store.SaveAsync(new Customer { Id = "cus_existing", Name = "旧名称" });

        var path = Path.Combine(scope.Root, "import.csv");
        await File.WriteAllTextAsync(path, """
            客户ID,客户名称,等级,阶段,电话
            cus_existing,新名称,B,已成交,13800000000
            ,新建客户,,,
            """, new UTF8Encoding(true));

        var preview = await csv.ParseAsync(path);
        Assert.Empty(preview.Errors);
        Assert.Equal(2, preview.Customers.Count);

        var result = await csv.ImportAsync(preview.Customers);
        Assert.Equal(1, result.Created);
        Assert.Equal(1, result.Updated);

        var existing = await store.GetAsync("cus_existing");
        Assert.NotNull(existing);
        Assert.Equal("新名称", existing!.Name);
        Assert.Equal(CustomerStatus.Won, existing.Status);
        Assert.Equal("13800000000", existing.Phone);
    }

    [Fact]
    public async Task Parse_ReportsInvalidRows()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (_, csv, _) = CreateServices(scope, factory, clock);

        var path = Path.Combine(scope.Root, "invalid.csv");
        await File.WriteAllTextAsync(path, """
            客户ID,客户名称,等级
            cus_dup,重复一,A
            cus_dup,重复二,A
            ,客户丙,不合法等级
            """, new UTF8Encoding(true));

        var preview = await csv.ParseAsync(path);
        Assert.NotEmpty(preview.Errors);
        Assert.Contains(preview.Errors, error => error.Contains("客户ID重复", StringComparison.Ordinal));
        Assert.Contains(preview.Errors, error => error.Contains("无法识别等级", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Parse_ForcesOwnerForOwnedScope()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (_, csv, userContext) = CreateServices(scope, factory, clock);
        await userContext.SwitchRoleAsync(UserRole.Staff);

        var path = Path.Combine(scope.Root, "staff.csv");
        await File.WriteAllTextAsync(path, """
            客户名称,负责人
            客户甲,别人的账号
            """, new UTF8Encoding(true));

        var preview = await csv.ParseAsync(path);
        Assert.Empty(preview.Errors);
        Assert.Equal(userContext.Current.Actor, Assert.Single(preview.Customers).Owner);
    }

    [Fact]
    public async Task Backup_PrepareRestore_CreatesMarkerAndSafetyBackup()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (store, _, _) = CreateServices(scope, factory, clock);
        await store.SaveAsync(new Customer { Id = "cus_backup", Name = "备份客户" });

        var maintenance = new DataMaintenanceService(factory, scope.Paths, clock, scope.Log);
        var backup = await maintenance.BackupAsync();
        Assert.True(File.Exists(backup));

        var safety = await maintenance.PrepareRestoreAsync(backup);
        Assert.True(File.Exists(safety));
        Assert.True(File.Exists(scope.Paths.RestoreMarkerPath));

        var pending = new PendingRestoreService(factory, scope.Paths, scope.Log);
        await pending.ApplyAsync();
        if (File.Exists(scope.Paths.RestoreMarkerPath))
        {
            var logFile = Directory.GetFiles(scope.Log.LogDirectory, "*.log").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
            Assert.Fail(logFile is null ? "还原标记未被删除。" : await File.ReadAllTextAsync(logFile));
        }

        Assert.NotNull(await store.GetAsync("cus_backup"));
    }

    [Fact]
    public async Task BackupValidator_RejectsNonDatabaseFile()
    {
        using var scope = new TestScope();
        var path = Path.Combine(scope.Root, "not-a-database.db");
        await File.WriteAllTextAsync(path, "not a sqlite database");

        await Assert.ThrowsAsync<InvalidDataException>(() => BackupValidator.ValidateAsync(path));
    }

    private static (CustomerStore Store, CustomerCsvService Csv, IUserContext UserContext) CreateServices(
        TestScope scope,
        SqliteConnectionFactory factory,
        FixedClock clock)
    {
        var identity = new TestIdentity();
        var settings = new SettingsStore(factory, clock);
        var unitOfWork = new SqliteUnitOfWork(factory);
        var audit = new AuditStore(factory, identity, clock);
        var userContext = new UserContext(settings, identity);
        var permissions = new PermissionService(userContext);
        var store = new CustomerStore(unitOfWork, factory, permissions, userContext, audit, clock);
        var csv = new CustomerCsvService(store, permissions, userContext);
        return (store, csv, userContext);
    }
}