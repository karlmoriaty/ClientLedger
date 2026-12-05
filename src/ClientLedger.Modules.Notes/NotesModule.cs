using ClientLedger.Data;
using ClientLedger.Foundation.Contracts;
using ClientLedger.Modules.Notes.Data;
using ClientLedger.Modules.Notes.ViewModels;
using ClientLedger.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ClientLedger.Modules.Notes;

public sealed class NotesModule : IModule
{
    public ModuleManifest Manifest { get; } = new()
    {
        Id = NotesMigrationSource.ModuleId,
        DisplayName = "笔记",
        Version = new Version(1, 0, 0),
        MinimumHostVersion = new Version(1, 0, 0),
        Description = "垂直模块示例：独立数据表、权限、导航与页面。",
        DeclaredPermissions = [Permissions.NotesRead, Permissions.NotesWrite]
    };

    public void ConfigureServices(IServiceCollection services, IModuleContext context)
    {
        services.AddSingleton<IMigrationSource, NotesMigrationSource>();
        services.AddSingleton<NoteStore>();
        services.AddTransient<NotesViewModel>();
    }

    public void RegisterNavigation(INavigationRegistry registry)
    {
        registry.Add(new NavigationItem
        {
            Id = "notes",
            Title = "笔记",
            IconKey = "FileText",
            Group = "main",
            Order = 90,
            Permission = Permissions.NotesRead,
            ViewModelFactory = services => services.GetRequiredService<NotesViewModel>()
        });
    }

    public IReadOnlyList<Uri> ResourceDictionaryUris { get; } =
    [
        new Uri("pack://application:,,,/ClientLedger.Modules.Notes;component/Themes/ModuleTemplates.xaml")
    ];
}