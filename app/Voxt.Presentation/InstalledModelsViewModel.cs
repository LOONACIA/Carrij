using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

public sealed record InstalledModelItem(string Name, string Description, bool CanDelete, bool Confirming,
    IRelayCommand DeleteCommand)
{
    public string ButtonText => !CanDelete ? UiText.Current.InUse : Confirming ? UiText.Current.ConfirmDelete : UiText.Current.Delete;
    public string AutomationName => !CanDelete ? UiText.Current.CannotDelete(Name) : UiText.Current.DeleteName(Name);
}

/// <summary>
/// 고급의 "받은 모델" (설계 §6.7): 이 PC(원격 서버를 쓰면 그 서버)에 받아 둔 모델과 크기를 보이고,
/// 지금 쓰지 않는 모델은 지운다 (모델 하나가 1~2GB라 바꾼 뒤 남은 것을 쉽게 지울 수 있게). 지우기는 한 번 더 눌러 확인한다.
/// </summary>
public sealed partial class InstalledModelsViewModel(SettingsService settings, DictationService dictation) : ObservableObject
{
    private AppSettings Settings => settings.Current;
    private string? _confirmDelete;

    [ObservableProperty] private string _header = UiText.Current.InstalledModels;
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private bool _canRefresh = true;
    public ObservableCollection<InstalledModelItem> Items { get; } = [];
    public event Action? Deleted;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (!CanRefresh) return;
        _confirmDelete = null;
        CanRefresh = false;
        bool remote = dictation.IsRemote;
        Header = remote ? UiText.Current.ModelsOn(string.IsNullOrWhiteSpace(Settings.Server.Name) ? UiText.Current.RemoteServer : Settings.Server.Name) : UiText.Current.LocalModels;
        Description = UiText.Current.Checking;
        InstalledModels? models = null;
        string? error = null;
        try
        {
            models = await dictation.ListModelsAsync(CancellationToken.None);
            if (models is null) error = UiText.Current.ModelsUnavailable;
        }
        catch (Exception ex)
        {
            Log.Warn($"받은 모델을 확인하지 못함: {ex.Message}");
            error = ex is ServerRejectedException r ? Messages.WithoutStatus(r.Message) : UiText.Current.CheckFailed(TranscriptionClient.DescribeError(ex));
        }
        finally
        {
            CanRefresh = true;
        }
        Show(models, error);
    }

    public void Show(InstalledModels? models, string? error)
    {
        Items.Clear();
        if (models is null)
        {
            Description = error ?? "";
            return;
        }
        long total = models.Models.Sum(m => m.Bytes);
        Description = models.Models.Count == 0 ? UiText.Current.NoModels
            : UiText.Current.ModelCount(models.Models.Count, Size(total));
        foreach (var m in models.Models.OrderBy(m => m.Model, StringComparer.Ordinal))
        {
            bool inUse = string.Equals(m.Model, models.Current, StringComparison.OrdinalIgnoreCase);
            bool confirming = _confirmDelete == m.Model;
            Items.Add(new InstalledModelItem(m.Model,
                inUse ? UiText.Current.CurrentModel(Size(m.Bytes)) : Size(m.Bytes),
                !inUse, confirming, new RelayCommand(() =>
                {
                    if (inUse) return;
                    if (_confirmDelete != m.Model)
                    {
                        _confirmDelete = m.Model; // 한 번 더 눌러야 지운다
                        Show(models, null);
                        return;
                    }
                    DeleteModel(m.Model);
                })));
        }
    }

    private async void DeleteModel(string model)
    {
        Description = UiText.Current.Deleting(model);
        try
        {
            await dictation.DeleteModelAsync(model, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Log.Warn($"받은 모델을 지우지 못함: {model}: {ex.Message}");
            _confirmDelete = null;
            Description = ex is ServerRejectedException r ? Messages.WithoutStatus(r.Message) : UiText.Current.DeleteFailed(ex.Message);
            return;
        }
        Deleted?.Invoke();
        await RefreshAsync();
    }

    private static string Size(long bytes) => bytes >= 1e9 ? $"{bytes / 1e9:0.0}GB" : $"{Math.Max(1, bytes / 1e6):0}MB";
}
