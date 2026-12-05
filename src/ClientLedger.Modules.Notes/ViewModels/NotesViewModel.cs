using System.Collections.ObjectModel;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Notes.Data;
using ClientLedger.Modules.Notes.Domain;
using ClientLedger.Security;
using ClientLedger.Shell.Services;
using ClientLedger.Shell.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClientLedger.Modules.Notes.ViewModels;

public sealed partial class NotesViewModel(
    NoteStore noteStore,
    IPermissionService permissions,
    IDialogService dialogs,
    IAppLog log) : PageViewModel
{
    public override string Title => "笔记";

    public override string Subtitle => "垂直模块示例：独立数据表、权限与页面";

    public ObservableCollection<Note> Items { get; } = [];

    [ObservableProperty]
    private string _search = string.Empty;

    [ObservableProperty]
    private Note? _selected;

    [ObservableProperty]
    private string _editTitle = string.Empty;

    [ObservableProperty]
    private string _editBody = string.Empty;

    [ObservableProperty]
    private string _noticeText = string.Empty;

    [ObservableProperty]
    private bool _isEditing;

    [ObservableProperty]
    private bool _hasSelection;

    [ObservableProperty]
    private bool _canWrite;

    public override async Task ActivateAsync(CancellationToken cancellationToken = default)
    {
        CanWrite = permissions.Has(Permissions.NotesWrite);
        await RefreshAsync(cancellationToken).ConfigureAwait(true);

        if (Selected is null && Items.Count > 0)
        {
            Selected = Items[0];
        }
    }

    [RelayCommand]
    private async Task RefreshAsync() => await RefreshAsync(CancellationToken.None).ConfigureAwait(true);

    [RelayCommand]
    private void NewNote()
    {
        if (!CanWrite)
        {
            NoticeText = "当前角色无权新建笔记。";
            return;
        }

        Selected = null;
        EditTitle = string.Empty;
        EditBody = string.Empty;
        IsEditing = true;
        NoticeText = string.Empty;
    }

    [RelayCommand]
    private void EditNote()
    {
        if (Selected is null || !CanWrite)
        {
            return;
        }

        EditTitle = Selected.Title;
        EditBody = Selected.Body;
        IsEditing = true;
        NoticeText = string.Empty;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!CanWrite || !IsEditing)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(EditTitle))
        {
            NoticeText = "笔记标题不能为空。";
            return;
        }

        try
        {
            var record = new Note
            {
                Id = Selected?.Id ?? Ids.New("note"),
                Title = EditTitle.Trim(),
                Body = EditBody.Trim(),
                Owner = Selected?.Owner ?? string.Empty
            };

            await noteStore.SaveAsync(record).ConfigureAwait(true);
            IsEditing = false;
            await RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            Selected = Items.FirstOrDefault(item => item.Id == record.Id);
            NoticeText = "笔记已保存。";
        }
        catch (Exception ex)
        {
            log.Error("保存笔记失败。", ex);
            NoticeText = $"保存失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private void CancelEdit()
    {
        IsEditing = false;
        NoticeText = string.Empty;
        if (Selected is not null)
        {
            EditTitle = Selected.Title;
            EditBody = Selected.Body;
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Selected is null || !CanWrite)
        {
            return;
        }

        if (!dialogs.Confirm("删除笔记", $"确定删除「{Selected.Title}」吗？", "删除笔记", danger: true))
        {
            return;
        }

        try
        {
            await noteStore.DeleteAsync(Selected.Id).ConfigureAwait(true);
            Selected = null;
            IsEditing = false;
            await RefreshAsync(CancellationToken.None).ConfigureAwait(true);
            NoticeText = "笔记已删除。";
        }
        catch (Exception ex)
        {
            log.Error("删除笔记失败。", ex);
            NoticeText = $"删除失败：{ex.Message}";
        }
    }

    partial void OnSearchChanged(string value) => _ = RefreshAsync(CancellationToken.None);

    partial void OnSelectedChanged(Note? value)
    {
        HasSelection = value is not null;

        if (value is not null && !IsEditing)
        {
            EditTitle = value.Title;
            EditBody = value.Body;
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var items = await noteStore.ListAsync(Search, cancellationToken).ConfigureAwait(true);
            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            if (Selected is not null && Items.All(item => item.Id != Selected.Id))
            {
                Selected = null;
            }
        }
        catch (Exception ex)
        {
            log.Error("加载笔记列表失败。", ex);
            NoticeText = $"加载失败：{ex.Message}";
        }
    }
}