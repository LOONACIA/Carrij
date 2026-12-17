using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Voxt.Presentation;

public enum ServerChoice { None, Local, Remote }

public enum ServerChoiceFocus { Local, Model20, ModelNano }

public interface IDialogs
{
    void ShowServerChoice(ServerChoiceViewModel choice);
}

public sealed partial class ServerChoiceViewModel(string recommended, PlatformConventions? conventions = null) : ObservableObject
{
    public event Action? CloseRequested;
    public event Action<ServerChoiceFocus>? FocusRequested;

    private PlatformConventions Device => conventions ?? PlatformConventions.Windows;
    public string LocalTitle => $"{Device.ThisDevice}에서";
    public string LocalDescription => $"모델을 {Device.ToThisDevice} 받아 돌립니다. 다음에서 모델을 고릅니다.";
    public string RemoteDescription => $"{Device.ThisDeviceOr} 같은 네트워크에서 도는 voxt 서버에 연결하거나, 서버를 새로 설치합니다. 모델은 그 서버가 돌립니다.";
    public string Recommendation => $"{Device.ThisDevice}에 추천";

    [ObservableProperty] private Hint _localServerHint = Hint.Empty;

    public ServerChoice Choice { get; private set; }
    public string? Model { get; private set; }
    public bool Recommend20 { get; } = recommended == "2.0";
    public bool RecommendNano { get; } = recommended == "nano";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(PlaceStepVisible))]
    private bool _modelStepVisible;
    public bool PlaceStepVisible => !ModelStepVisible;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Model20Name))]
    private string _model20Text = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ModelNanoName))]
    private string _modelNanoText = "";
    public string Model20Name => $"2.0. {Model20Text}";
    public string ModelNanoName => $"nano. {ModelNanoText}";

    [RelayCommand]
    private void ChooseLocal()
    {
        ModelStepVisible = true;
        FocusRequested?.Invoke(Recommend20 ? ServerChoiceFocus.Model20 : ServerChoiceFocus.ModelNano);
    }

    [RelayCommand]
    private void ChooseRemote()
    {
        Choice = ServerChoice.Remote;
        Model = null;
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void Later() => CloseRequested?.Invoke();

    [RelayCommand]
    private void PickModel(string model)
    {
        Choice = ServerChoice.Local;
        Model = model;
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void Back()
    {
        ModelStepVisible = false;
        FocusRequested?.Invoke(ServerChoiceFocus.Local);
    }

    public void HandleEscape()
    {
        if (ModelStepVisible) Back();
        else Later();
    }

    internal void SetModelText(string model, string text)
    {
        if (model == "2.0") Model20Text = text;
        else ModelNanoText = text;
    }
}
