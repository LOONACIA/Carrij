using System.Windows;
using System.Windows.Controls;
using Voxt.Server;

namespace Voxt.UI;

/// <summary>
/// 고급의 "받은 모델" (설계 §6.7): 이 PC(원격 서버를 쓰면 그 서버)에 받아 둔 모델과 크기를 보이고,
/// 지금 쓰지 않는 모델은 지운다 (모델 하나가 1~2GB라 바꾼 뒤 남은 것을 쉽게 지울 수 있게). 지우기는 한 번 더 눌러 확인한다.
/// </summary>
internal partial class SettingsWindow
{
    private bool _listingModels;
    private string? _confirmDelete;

    private void InitModelsCard()
    {
        ModelsRefreshButton.Click += (_, _) => RefreshInstalledModels();
        Maintenance.ExpandedChanged += expanded =>
        {
            if (expanded) RefreshInstalledModels();
        };
    }

    private async void RefreshInstalledModels()
    {
        if (_listingModels) return;
        _listingModels = true;
        _confirmDelete = null;
        ModelsRefreshButton.IsEnabled = false;
        bool remote = _controller.IsRemote;
        ModelsCard.Header = remote ? $"받은 모델 · {(string.IsNullOrWhiteSpace(Settings.Server.Name) ? "원격 서버" : Settings.Server.Name)}" : "받은 모델 · 이 PC";
        ModelsCard.Description = "확인하는 중…";
        InstalledModels? models = null;
        string? error = null;
        try
        {
            models = await _controller.ListModelsAsync(CancellationToken.None);
            if (models is null) error = "확인하지 못했습니다 (서버 실행 파일이 없거나 예전 버전)";
        }
        catch (Exception ex)
        {
            Log.Warn($"받은 모델을 확인하지 못함: {ex.Message}");
            error = ex is ServerRejectedException r ? WithoutStatus(r.Message) : $"확인하지 못했습니다: {TranscriptionClient.DescribeError(ex)}";
        }
        finally
        {
            _listingModels = false;
            ModelsRefreshButton.IsEnabled = true;
        }
        RenderInstalledModels(models, error);
    }

    private void RenderInstalledModels(InstalledModels? models, string? error)
    {
        ModelsList.Children.Clear();
        if (models is null)
        {
            ModelsCard.Description = error ?? "";
            return;
        }
        long total = models.Models.Sum(m => m.Bytes);
        ModelsCard.Description = models.Models.Count == 0 ? "받아 둔 모델이 없습니다"
            : $"{models.Models.Count}개 · {Size(total)}. 쓰지 않는 모델은 지워도 됩니다 (다시 고르면 다시 받습니다)";
        foreach (var m in models.Models.OrderBy(m => m.Model, StringComparer.Ordinal))
        {
            bool inUse = string.Equals(m.Model, models.Current, StringComparison.OrdinalIgnoreCase);
            bool confirming = _confirmDelete == m.Model;
            var button = new Button
            {
                Style = Res("InkButton"),
                Content = inUse ? "쓰는 중" : confirming ? "정말 지우기" : "지우기",
                IsEnabled = !inUse,
                MinWidth = 84,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, inUse ? $"{m.Model}: 쓰는 중이라 지울 수 없음" : $"{m.Model} 지우기");
            if (confirming) button.SetResourceReference(ForegroundProperty, "Danger");
            button.Click += (_, _) =>
            {
                if (_confirmDelete != m.Model)
                {
                    _confirmDelete = m.Model; // 한 번 더 눌러야 지운다
                    RenderInstalledModels(models, null);
                    return;
                }
                DeleteModel(m.Model);
            };
            ModelsList.Children.Add(new SettingCard
            {
                Style = Res("InnerRow"),
                Header = m.Model,
                Description = inUse ? $"{Size(m.Bytes)} · 지금 쓰는 모델" : Size(m.Bytes),
                Content = button,
                Margin = new Thickness(24, 0, 0, 0),
            });
        }
    }

    private async void DeleteModel(string model)
    {
        ModelsCard.Description = $"{model}을 지우는 중…";
        try
        {
            await _controller.DeleteModelAsync(model, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Log.Warn($"받은 모델을 지우지 못함: {model}: {ex.Message}");
            _confirmDelete = null;
            ModelsCard.Description = ex is ServerRejectedException r ? WithoutStatus(r.Message) : $"지우지 못했습니다: {ex.Message}";
            return;
        }
        _localModelKey = null; // 받을 크기가 바뀌었다
        RefreshInstalledModels();
    }

    private static string Size(long bytes) => bytes >= 1e9 ? $"{bytes / 1e9:0.0}GB" : $"{Math.Max(1, bytes / 1e6):0}MB";
}
