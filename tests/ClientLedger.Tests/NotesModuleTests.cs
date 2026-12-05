using ClientLedger.Data;
using ClientLedger.Data.Audit;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Notes.Data;
using ClientLedger.Modules.Notes.Domain;
using ClientLedger.Security;

namespace ClientLedger.Tests;

public sealed class NotesModuleTests
{
    [Fact]
    public async Task NoteStore_SaveListDelete_RoundTrips()
    {
        using var scope = new TestScope();
        var clock = new FixedClock(DateTimeOffset.UtcNow);
        var factory = new SqliteConnectionFactory(scope.Paths.DatabaseFilePath, scope.Log);
        var initializer = new DatabaseInitializer(
            factory,
            [new PlatformMigrationSource(), new NotesMigrationSource()],
            clock,
            scope.Log);
        await initializer.InitializeAsync();

        var identity = new TestIdentity();
        var settings = new SettingsStore(factory, clock);
        var unitOfWork = new SqliteUnitOfWork(factory);
        var audit = new AuditStore(factory, identity, clock);
        var userContext = new UserContext(settings, identity);
        var permissions = new PermissionService(userContext);
        var store = new NoteStore(unitOfWork, factory, permissions, userContext, audit, clock);

        var id = await store.SaveAsync(new Note
        {
            Id = "note_test",
            Title = "示例笔记",
            Body = "正文"
        });

        var item = Assert.Single(await store.ListAsync());
        Assert.Equal("示例笔记", item.Title);
        Assert.Equal("正文", item.Body);

        await store.DeleteAsync(id);
        Assert.Empty(await store.ListAsync());
    }
}