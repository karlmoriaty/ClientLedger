using System.IO;
using System.Text;
using ClientLedger.Data;
using ClientLedger.Data.Audit;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Data;
using ClientLedger.Modules.Crm.Domain;
using ClientLedger.Security;

namespace ClientLedger.Tests;

public sealed class ContactCsvTests
{
    [Fact]
    public async Task Import_ByCustomerName_ThenUpdateById()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (customerStore, contactStore, csv, _) = CreateServices(scope, factory, clock);

        await customerStore.SaveAsync(new Customer { Id = "cus_contact", Name = "客户甲" });

        var importPath = Path.Combine(scope.Root, "contacts.csv");
        await File.WriteAllTextAsync(importPath, """
            姓名,客户名称,电话,主联系人
            张三,客户甲,13800000000,是
            """, new UTF8Encoding(true));

        var preview = await csv.ParseAsync(importPath);
        Assert.Empty(preview.Errors);
        var imported = Assert.Single(preview.Contacts);
        var result = await csv.ImportAsync(preview.Contacts);
        Assert.Equal(1, result.Created);

        var contacts = await contactStore.ListAsync();
        var contact = Assert.Single(contacts);
        Assert.Equal("张三", contact.Name);
        Assert.Equal("客户甲", contact.CustomerName);
        Assert.True(contact.IsPrimary);
        Assert.Equal("13800000000", contact.Phone);

        var updatePath = Path.Combine(scope.Root, "contacts-update.csv");
        await File.WriteAllTextAsync(updatePath, $"""
            联系人ID,姓名,客户ID,电话
            {contact.Id},张三改,cus_contact,13900000000
            """, new UTF8Encoding(true));

        var updatePreview = await csv.ParseAsync(updatePath);
        Assert.Empty(updatePreview.Errors);
        var updateResult = await csv.ImportAsync(updatePreview.Contacts);
        Assert.Equal(1, updateResult.Updated);
        Assert.Equal("张三改", (await contactStore.GetAsync(contact.Id))!.Name);
    }

    [Fact]
    public async Task Parse_ReportsUnknownCustomerAndDuplicateCustomerName()
    {
        using var scope = new TestScope();
        var (factory, initializer) = scope.CreateDatabase();
        await initializer.InitializeAsync();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var (customerStore, _, csv, _) = CreateServices(scope, factory, clock);

        await customerStore.SaveAsync(new Customer { Id = "cus_same_1", Name = "同名客户" });
        await customerStore.SaveAsync(new Customer { Id = "cus_same_2", Name = "同名客户" });

        var path = Path.Combine(scope.Root, "contacts-invalid.csv");
        await File.WriteAllTextAsync(path, """
            姓名,客户名称
            张三,不存在的客户
            李四,同名客户
            """, new UTF8Encoding(true));

        var preview = await csv.ParseAsync(path);
        Assert.Contains(preview.Errors, error => error.Contains("客户名称不存在", StringComparison.Ordinal));
        Assert.Contains(preview.Errors, error => error.Contains("对应多个客户", StringComparison.Ordinal));
    }

    private static (CustomerStore Customers, ContactStore Contacts, ContactCsvService Csv, IUserContext UserContext)
        CreateServices(TestScope scope, SqliteConnectionFactory factory, FixedClock clock)
    {
        var identity = new TestIdentity();
        var settings = new SettingsStore(factory, clock);
        var unitOfWork = new SqliteUnitOfWork(factory);
        var audit = new AuditStore(factory, identity, clock);
        var userContext = new UserContext(settings, identity);
        var permissions = new PermissionService(userContext);
        var customers = new CustomerStore(unitOfWork, factory, permissions, userContext, audit, clock);
        var contacts = new ContactStore(unitOfWork, factory, permissions, userContext, audit, clock);
        var csv = new ContactCsvService(contacts, customers, permissions);
        return (customers, contacts, csv, userContext);
    }
}