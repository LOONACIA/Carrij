using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

public sealed record InstalledModelItem(string Name, string Description, bool CanDelete, bool Confirming,
    IRelayCommand DeleteCommand)
{
    public string ButtonText => !CanDelete ? "쓰는 중" : Confirming ? "정말 지우기" : "지우기";
    public string AutomationName => !CanDelete ? $"{Name}: 쓰는 중이라 지울 수 없음" : $"{Name} 지우기";
}

/// <summary>
/// 고급의 "받은 모델" (설계 §6.7): 이 PC(원격 서버를 쓰면 그 서버)에 받아 둔 모델과 크기를 보이고,
/// 지금 쓰지 않는 모델은 지운다 (모델 하나가 1~2GB라 바꾼 뒤 남은 것을 쉽게 지울 수 있게). 지우기는 한 번 더 눌러 확인한다.
/// </summary>
public sealed partial class InstalledModelsViewModel(SettingsService settings, DictationService dictation) : ObservableObject
{
    private AppSettings Settings => settings.Current;
    private string? _confirmDelete;

    [ObservableProperty] private string _header = "받은 모델";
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
        Header = remote ? $"받은 모델 · {(string.IsNullOrWhiteSpace(Settings.Server.Name) ? "원격 서버" : Settings.Server.Name)}" : $"받은 모델 · {dictation.Conventions.ThisDevice}";
        Description = "확인하는 중…";
        InstalledModels? models = null;
        string? error = null;
        try
        {
            models = await dictation.ListModelsAsync(CancellationToken.None);
            if (models is null) error = "확인하지 못했습니다 (서버 실행 파일이 없거나 예전 버전)";
        }
        catch (Exception ex)
        {
            Log.Warn($"받은 모델을 확인하지 못함: {ex.Message}");
            error = ex is ServerRejectedException r ? Messages.WithoutStatus(r.Message) : $"확인하지 못했습니다: {TranscriptionClient.DescribeError(ex)}";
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
        Description = models.Models.Count == 0 ? "받아 둔 모델이 없습니다"
            : $"{models.Models.Count}개 · {Size(total)}. 쓰지 않는 모델은 지워도 됩니다 (다시 고르면 다시 받습니다)";
        foreach (var m in models.Models.OrderBy(m => m.Model, StringComparer.Ordinal))
        {
            bool inUse = string.Equals(m.Model, models.Current, StringComparison.OrdinalIgnoreCase);
            bool confirming = _confirmDelete == m.Model;
            Items.Add(new InstalledModelItem(m.Model,
                inUse ? $"{Size(m.Bytes)} · 지금 쓰는 모델" : Size(m.Bytes),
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
        Description = $"{model}을 지우는 중…";
        try
        {
            await dictation.DeleteModelAsync(model, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Log.Warn($"받은 모델을 지우지 못함: {model}: {ex.Message}");
            _confirmDelete = null;
            Description = ex is ServerRejectedException r ? Messages.WithoutStatus(r.Message) : $"지우지 못했습니다: {ex.Message}";
            return;
        }
        Deleted?.Invoke();
        await RefreshAsync();
    }

    private static string Size(long bytes) => bytes >= 1e9 ? $"{bytes / 1e9:0.0}GB" : $"{Math.Max(1, bytes / 1e6):0}MB";
}
