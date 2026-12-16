using CommunityToolkit.Mvvm.ComponentModel;

namespace Voxt.Presentation;

public enum ServerChoice { None, Local, Remote }

public interface IDialogs
{
    void ShowServerChoice(ServerChoiceViewModel choice);
}

public sealed partial class ServerChoiceViewModel(string recommended) : ObservableObject
{
    public string Recommended { get; } = recommended;
    [ObservableProperty] private string _model20Text = "";
    [ObservableProperty] private string _modelNanoText = "";
    public ServerChoice Choice { get; set; }
    public string? Model { get; set; }

    internal void SetModelText(string model, string text)
    {
        if (model == "2.0") Model20Text = text;
        else ModelNanoText = text;
    }
}
