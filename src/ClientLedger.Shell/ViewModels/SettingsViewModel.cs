using System.Collections.ObjectModel;
using System.IO;
using ClientLedger.Data;
using ClientLedger.Data.Audit;
using ClientLedger.Foundation.Contracts;
using ClientLedger.Foundation.Platform;
using ClientLedger.Licensing;
using ClientLedger.Security;
using ClientLedger.Shell.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClientLedger.Shell.ViewModels;

public sealed record RoleOption(UserRole Role, string Name, string Description)
{
    public override string ToString() => Name;
}

public sealed record PermissionItem(string Token, string Label);

public sealed record ThemeOption(string Mode, string Name);

/// <summary>
/// 设置页。把底座的四个能力做成可观察、可操作的界面：
/// 角色与数据范围、审计追溯、许可证、数据维护。
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly IUserContext _userContext;
    private readonly IPermissionService _permissions;
    private readonly ILicenseService _license;
    private readonly IAuditQuery _auditQuery;
    private readonly IEnumerable<IDemoDataContributor> _demoContributors;
    private readonly DataMaintenanceService _maintenance;
    private readonly IDialogService _dialogs;
    private readonly AppInfo _appInfo;
    private readonly AppPaths _paths;
    private readonly IUpdateService _updateService;
    private readonly ISettingsStore _settings;
    private readonly IAppLog _log;

    private bool _suppressRoleChange;
    private bool _suppressAutoCheckWrite;
    private bool _suppressThemeChange;

    public SettingsViewModel(
        IUserContext userContext,
        IPermissionService permissions,
        ILicenseService license,
        IAuditQuery auditQuery,
        IEnumerable<IDemoDataContributor> demoContributors,
        DataMaintenanceService maintenance,
        IDialogService dialogs,
        AppInfo appInfo,
        AppPaths paths,
        IUpdateService updateService,
        ISettingsStore settings,
        IAppLog log)
    {
        _userContext = userContext;
        _permissions = permissions;
        _license = license;
        _auditQuery = auditQuery;
        _demoContributors = demoContributors;
        _maintenance = maintenance;
        _dialogs = dialogs;
        _appInfo = appInfo;
        _paths = paths;
        _updateService = updateService;
        _settings = settings;
        _log = log;

        _updateService.Changed += (_, _) => RefreshUpdateState();

        Roles =
        [
            new RoleOption(UserRole.Owner, RoleCatalog.DisplayName(UserRole.Owner), RoleCatalog.Description(UserRole.Owner)),
            new RoleOption(UserRole.Manager, RoleCatalog.DisplayName(UserRole.Manager), RoleCatalog.Description(UserRole.Manager)),
            new RoleOption(UserRole.Staff, RoleCatalog.DisplayName(UserRole.Staff), RoleCatalog.Description(UserRole.Staff)),
            new RoleOption(UserRole.ReadOnly, RoleCatalog.DisplayName(UserRole.ReadOnly), RoleCatalog.Description(UserRole.ReadOnly))
        ];

        ThemeOptions =
        [
            new ThemeOption(ThemeService.LightMode, "浅色 Paper"),
            new ThemeOption(ThemeService.DarkMode, "深色 Ink")
        ];

        VersionText = $"{_appInfo.ProductName} v{_appInfo.DisplayVersion}";
        DatabasePath = _paths.DatabaseFilePath;
        LogPath = _paths.LogDirectory;
        BackupPath = _paths.BackupDirectory;
    }

    public override string Title => "设置";

    public override string Subtitle => "权限、审计、授权与数据";

    public ObservableCollection<RoleOption> Roles { get; }

    public ObservableCollection<ThemeOption> ThemeOptions { get; }

    public ObservableCollection<PermissionItem> PermissionItems { get; } = [];

    public ObservableCollection<AuditRecord> Audits { get; } = [];

    [ObservableProperty]
    private RoleOption? _selectedRole;

    [ObservableProperty]
    private ThemeOption? _selectedTheme;

    [ObservableProperty]
    private string _identityText = string.Empty;

    [ObservableProperty]
    private string _scopeText = string.Empty;

    [ObservableProperty]
    private string _licenseStatusText = string.Empty;

    [ObservableProperty]
    private string _licenseTone = "neutral";

    [ObservableProperty]
    private string _licenseMessage = string.Empty;

    [ObservableProperty]
    private string _licenseIdText = "—";

    [ObservableProperty]
    private string _buyerText = "—";

    [ObservableProperty]
    private string _updatesUntilText = "—";

    [ObservableProperty]
    private string _auditCountText = string.Empty;

    [ObservableProperty]
    private string _databasePath = string.Empty;

    [ObservableProperty]
    private string _logPath = string.Empty;

    [ObservableProperty]
    private string _backupPath = string.Empty;

    [ObservableProperty]
    private string _companyName = string.Empty;

    [ObservableProperty]
    private string _companyPhone = string.Empty;

    [ObservableProperty]
    private string _companyEmail = string.Empty;

    [ObservableProperty]
    private string _companyAddress = string.Empty;

    [ObservableProperty]
    private string _companyTaxNumber = string.Empty;

    [ObservableProperty]
    private string _companyBankName = string.Empty;

    [ObservableProperty]
    private string _companyBankAccount = string.Empty;

    [ObservableProperty]
    private string _quoteFooterNote = string.Empty;

    [ObservableProperty]
    private string _companyLogoPath = string.Empty;

    [ObservableProperty]
    private string _versionText = string.Empty;

    [ObservableProperty]
    private string _noticeText = string.Empty;

    [ObservableProperty]
    private bool _canReadAudit;

    [ObservableProperty]
    private bool _canManageSettings;

    [ObservableProperty]
    private bool _canResetData;

    [ObservableProperty]
    private bool _canRestore;

    [ObservableProperty]
    private bool _canManageLicense;

    [ObservableProperty]
    private string _updateStatusText = string.Empty;

    [ObservableProperty]
    private string _availableVersionText = "—";

    [ObservableProperty]
    private int _updateProgress;

    [ObservableProperty]
    private bool _isUpdateBusy;

    [ObservableProperty]
    private bool _hasUpdateAvailable;

    [ObservableProperty]
    private bool _updateReadyToRestart;

    [ObservableProperty]
    private bool _autoCheckUpdates = true;

    [ObservableProperty]
    private bool _autoUpdateSupported;

    public override Task ActivateAsync(CancellationToken cancellationToken = default) =>
        LoadAsync(cancellationToken);

    [RelayCommand]
    private async Task ApplyRoleAsync()
    {
        if (SelectedRole is null)
        {
            return;
        }

        if (!_permissions.Has(Permissions.PlatformSettingsWrite))
        {
            NoticeText = "当前角色无权调整权限。";
            return;
        }

        try
        {
            await _userContext.SwitchRoleAsync(SelectedRole.Role).ConfigureAwait(true);
            NoticeText = $"已切换为「{SelectedRole.Name}」，导航与数据范围已同步调整。";
            await LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.Error("切换角色失败。", ex);
            NoticeText = "切换角色失败，详见日志。";
        }
    }

    [RelayCommand]
    private async Task ImportLicenseAsync()
    {
        if (!_permissions.Has(Permissions.PlatformLicenseManage))
        {
            NoticeText = "当前角色无权管理许可证。";
            return;
        }

        var path = _dialogs.PickOpenFile("许可证文件 (*.json)|*.json|所有文件 (*.*)|*.*", "导入许可证");
        if (path is null)
        {
            return;
        }

        var imported = await _license.ImportAsync(path).ConfigureAwait(true);
        await LoadAsync().ConfigureAwait(true);

        if (imported)
        {
            _dialogs.Alert("许可证已导入", _license.Current.Message);
        }
        else
        {
            _dialogs.Alert("导入失败", _license.Current.Message);
        }
    }

    [RelayCommand]
    private async Task BackupAsync()
    {
        if (!_permissions.Has(Permissions.PlatformDataBackup))
        {
            NoticeText = "当前角色无权备份数据。";
            return;
        }

        try
        {
            var target = await _maintenance.BackupAsync().ConfigureAwait(true);
            _dialogs.Alert("备份完成", $"备份文件已生成：\n{target}");
        }
        catch (Exception ex)
        {
            _log.Error("备份失败。", ex);
            _dialogs.Alert("备份失败", ex.Message);
        }
    }

    [RelayCommand]
    private async Task RestoreBackupAsync()
    {
        if (!CanRestore)
        {
            NoticeText = "当前角色无权从备份还原数据。";
            return;
        }

        var path = _dialogs.PickOpenFile(
            "数据库备份 (*.db)|*.db|所有文件 (*.*)|*.*",
            "从备份还原",
            _paths.BackupDirectory);

        if (path is null)
        {
            return;
        }

        if (!_dialogs.Confirm(
                "还原数据",
                "当前数据会先自动备份，所选备份将在下次启动 ClientLedger 时替换当前数据库。是否继续？",
                "准备还原",
                danger: true))
        {
            return;
        }

        try
        {
            var safetyBackup = await _maintenance.PrepareRestoreAsync(path).ConfigureAwait(true);
            _dialogs.Alert("还原已准备", $"已生成安全备份：\n{safetyBackup}\n\n请关闭并重新启动 ClientLedger 完成还原。");
        }
        catch (Exception ex)
        {
            _log.Error("准备数据还原失败。", ex);
            _dialogs.Alert("还原失败", ex.Message);
        }
    }

    [RelayCommand]
    private async Task SaveCompanyProfileAsync()
    {
        if (!CanManageSettings)
        {
            NoticeText = "当前角色无权修改报价单资料。";
            return;
        }

        try
        {
            var profile = new CompanyProfile
            {
                CompanyName = CompanyName.Trim(),
                Phone = CompanyPhone.Trim(),
                Email = CompanyEmail.Trim(),
                Address = CompanyAddress.Trim(),
                TaxNumber = CompanyTaxNumber.Trim(),
                BankName = CompanyBankName.Trim(),
                BankAccount = CompanyBankAccount.Trim(),
                FooterNote = QuoteFooterNote.Trim(),
                LogoPath = CompanyLogoPath
            };

            await _settings.SetJsonAsync(CompanyProfile.SettingsKey, profile).ConfigureAwait(true);
            NoticeText = "报价单资料已保存。";
        }
        catch (Exception ex)
        {
            _log.Error("保存报价单资料失败。", ex);
            _dialogs.Alert("保存失败", ex.Message);
        }
    }

    [RelayCommand]
    private async Task PickCompanyLogoAsync()
    {
        if (!CanManageSettings)
        {
            NoticeText = "当前角色无权修改报价单资料。";
            return;
        }

        var path = _dialogs.PickOpenFile(
            "图片文件 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg|所有文件 (*.*)|*.*",
            "选择报价单 Logo");

        if (path is null)
        {
            return;
        }

        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not ".png" and not ".jpg" and not ".jpeg")
        {
            NoticeText = "Logo 仅支持 PNG、JPG 或 JPEG 图片。";
            return;
        }

        try
        {
            var assetsDirectory = Path.Combine(_paths.DataDirectory, "assets");
            Directory.CreateDirectory(assetsDirectory);
            var target = Path.Combine(assetsDirectory, $"quote-logo{extension}");
            await using (var source = File.OpenRead(path))
            await using (var destination = File.Create(target))
            {
                await source.CopyToAsync(destination).ConfigureAwait(true);
            }

            CompanyLogoPath = target;
            NoticeText = "Logo 已选择，点击「保存报价单资料」后生效。";
        }
        catch (Exception ex)
        {
            _log.Error("复制报价单 Logo 失败。", ex);
            _dialogs.Alert("选择 Logo 失败", ex.Message);
        }
    }

    [RelayCommand]
    private void ClearCompanyLogo()
    {
        CompanyLogoPath = string.Empty;
        NoticeText = "Logo 已清除，点击「保存报价单资料」后生效。";
    }

    [RelayCommand]
    private async Task ClearDemoAsync()
    {
        if (!_permissions.Has(Permissions.PlatformDataReset))
        {
            NoticeText = "当前角色无权清除数据。";
            return;
        }

        if (!_dialogs.Confirm(
                "清除示例数据",
                "只会删除带示例标记的客户、联系人、跟进、日程与报价，你自己录入的数据不会受影响。",
                "清除示例数据",
                danger: true))
        {
            return;
        }

        var total = 0;
        foreach (var contributor in _demoContributors)
        {
            try
            {
                total += await contributor.ClearDemoAsync().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                _log.Error($"模块 {contributor.ModuleId} 清理示例数据失败。", ex);
            }
        }

        NoticeText = total == 0 ? "没有需要清理的示例数据。" : $"已清理 {total} 个示例客户及其关联记录。";
        await LoadAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private void OpenDataFolder() => _maintenance.OpenDataFolder();

    [RelayCommand]
    private void OpenLogFolder() => _maintenance.OpenLogFolder();

    [RelayCommand]
    private async Task RefreshAuditsAsync() => await LoadAsync().ConfigureAwait(true);

    [RelayCommand]
    private async Task CheckUpdatesAsync() => await _updateService.CheckAsync().ConfigureAwait(true);

    [RelayCommand]
    private async Task DownloadUpdatesAsync() => await _updateService.DownloadAsync().ConfigureAwait(true);

    [RelayCommand]
    private void RestartToUpdate() => _updateService.ApplyAndRestart();

    partial void OnSelectedRoleChanged(RoleOption? value)
    {
        if (_suppressRoleChange || value is null)
        {
            return;
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var session = _userContext.Current;

        _suppressRoleChange = true;
        SelectedRole = Roles.FirstOrDefault(role => role.Role == session.Role);
        _suppressRoleChange = false;

        IdentityText = session.Actor;
        ScopeText = session.ScopeDisplayName;

        CanReadAudit = session.Has(Permissions.PlatformAuditRead);
        CanManageSettings = session.Has(Permissions.PlatformSettingsWrite);
        CanResetData = session.Has(Permissions.PlatformDataReset);
        CanRestore = session.Has(Permissions.PlatformDataRestore);
        CanManageLicense = session.Has(Permissions.PlatformLicenseManage);

        PermissionItems.Clear();
        foreach (var token in ClientLedger.Security.Permissions.All.Where(session.Has))
        {
            PermissionItems.Add(new PermissionItem(token, ClientLedger.Security.Permissions.Describe(token)));
        }

        var snapshot = _license.Current;
        LicenseStatusText = snapshot.StatusText;
        LicenseMessage = snapshot.Message;
        LicenseTone = snapshot.Status switch
        {
            LicenseStatus.Licensed => "success",
            LicenseStatus.TrialActive => "warning",
            LicenseStatus.LicensedUpdateExpired => "warning",
            _ => "danger"
        };
        LicenseIdText = string.IsNullOrWhiteSpace(snapshot.LicenseId) ? "—" : snapshot.LicenseId;
        BuyerText = string.IsNullOrWhiteSpace(snapshot.Buyer) ? "—" : snapshot.Buyer;
        UpdatesUntilText = snapshot.UpdatesUntil is null
            ? (snapshot.Status is LicenseStatus.Licensed ? "永久" : "—")
            : Formats.Day(snapshot.UpdatesUntil.Value);

        if (CanReadAudit)
        {
            try
            {
                Audits.Clear();
                foreach (var record in await _auditQuery.RecentAsync(200, null, cancellationToken).ConfigureAwait(true))
                {
                    Audits.Add(record);
                }

                AuditCountText = $"最近 {Audits.Count} 条";
            }
            catch (Exception ex)
            {
                _log.Error("读取审计日志失败。", ex);
                AuditCountText = "读取失败";
            }
        }
        else
        {
            Audits.Clear();
            AuditCountText = "当前角色无权查看审计";
        }

        _suppressAutoCheckWrite = true;
        var autoCheck = await _settings.GetAsync("update.autoCheck", cancellationToken).ConfigureAwait(true);
        AutoCheckUpdates = autoCheck != "0";
        _suppressAutoCheckWrite = false;

        _suppressThemeChange = true;
        var themeMode = await _settings.GetAsync("theme.mode", cancellationToken).ConfigureAwait(true);
        SelectedTheme = ThemeOptions.FirstOrDefault(
            option => string.Equals(option.Mode, themeMode, StringComparison.OrdinalIgnoreCase)) ?? ThemeOptions[0];
        _suppressThemeChange = false;

        var companyProfile = await _settings.GetJsonAsync<CompanyProfile>(CompanyProfile.SettingsKey, cancellationToken).ConfigureAwait(true) ?? new CompanyProfile();
        CompanyName = companyProfile.CompanyName;
        CompanyPhone = companyProfile.Phone;
        CompanyEmail = companyProfile.Email;
        CompanyAddress = companyProfile.Address;
        CompanyTaxNumber = companyProfile.TaxNumber;
        CompanyBankName = companyProfile.BankName;
        CompanyBankAccount = companyProfile.BankAccount;
        QuoteFooterNote = companyProfile.FooterNote;
        CompanyLogoPath = companyProfile.LogoPath;

        RefreshUpdateState();
    }

    partial void OnAutoCheckUpdatesChanged(bool value)
    {
        if (_suppressAutoCheckWrite)
        {
            return;
        }

        _ = _settings.SetAsync("update.autoCheck", value ? "1" : "0");
    }

    partial void OnSelectedThemeChanged(ThemeOption? value)
    {
        if (_suppressThemeChange || value is null)
        {
            return;
        }

        ThemeService.Apply(value.Mode);
        _ = _settings.SetAsync("theme.mode", value.Mode);
        NoticeText = $"已切换为{value.Name}主题。";
    }

    private void RefreshUpdateState()
    {
        var snapshot = _updateService.Current;
        UpdateStatusText = snapshot.StatusText;
        UpdateProgress = snapshot.ProgressPercent;
        HasUpdateAvailable = snapshot.State is UpdateState.Available;
        UpdateReadyToRestart = snapshot.State is UpdateState.ReadyToRestart;
        IsUpdateBusy = snapshot.State is UpdateState.Checking or UpdateState.Downloading;
        AutoUpdateSupported = snapshot.IsInstalled;
        AvailableVersionText = snapshot.AvailableVersion is { } version ? $"v{version}" : "—";
    }
}