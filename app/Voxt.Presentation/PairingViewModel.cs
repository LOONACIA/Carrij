using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Voxt.Client;

namespace Voxt.Presentation;

public sealed record CodeCap(string Text, string Margin, bool Next, bool Empty);

public sealed partial class PairingViewModel(ServerViewModel server, DictationService dictation) : ObservableObject
{
    private const int CodeLength = 6;
    private CancellationTokenSource? _pairCts;
    private (Uri BaseUri, string Name)? _pairTarget;
    [ObservableProperty] private string _pairTitle = "";
    [ObservableProperty] private bool _pairPanelVisible;
    [ObservableProperty] private bool _isPairing;
    [ObservableProperty] private bool _codeFocused;
    [ObservableProperty] private Hint _pairHint = Hint.Empty;
    /// <summary>Mac 서버처럼 터미널에 붙여 넣을 명령이 있는지. voxt 앱이 공유하는 서버는 그 PC의 설정 창에 코드가 보인다.</summary>
    [ObservableProperty] private bool _commandVisible = true;
    [ObservableProperty] private string _codeLead = "";
    [ObservableProperty] private string _commandCaption = "";
    [ObservableProperty] private string _pairScriptBefore = "";
    [ObservableProperty] private string _pairScriptAfter = "";

    internal void Stop() => _pairCts?.Cancel();

    /// <param name="hostedByApp">voxt 앱이 공유하는 서버인지 (찾기의 TXT <c>host=app</c>). 주소를 직접 적어 모르면 null: 두 경우를 함께 안내한다.</param>
    internal void BeginPairing(Uri baseUri, string name, ServerInvite? preview = null, bool? hostedByApp = false)
    {
        _pairCts?.Cancel();
        _pairTarget = (baseUri, name);
        PairTitle = UiText.Current.PairTitle(name);
        PairPanelVisible = true;
        ShowPairHint("");
        CommandVisible = hostedByApp != true;
        CodeLead = hostedByApp == true ? UiText.Current.PairLead(name) : "";
        CommandCaption = hostedByApp is null
            ? UiText.Current.MaybeMac
            : UiText.Current.MacCommand;
        // 명령은 고정폭 글꼴로 표시한다. 앞뒤 문구의 순서는 번역에서 정한다.
        var instruction = hostedByApp is null ? UiText.Current.PairInstructions("\0") : UiText.Current.MacInstructions("\0");
        var parts = instruction.Split('\0');
        PairScriptBefore = parts[0];
        PairScriptAfter = parts[1];
        // 코드 대신 붙여 넣을 짧은 명령: 같은 비밀값을 이 서버에 계속 보내 본다 (찾기에 안 보이는 주소여도).
        // 앱이 공유하는 서버에는 명령을 붙여 넣을 터미널이 없으므로 코드만
        if (hostedByApp != true) server.Invite.Show(preview ?? dictation.StartInvite(baseUri, name), server.Invite.InvitePanelVisible);
        Code = "";
        server.RequestFocus(FocusTarget.PairPanel);
    }

    [RelayCommand]
    internal void ClosePairing()
    {
        _pairCts?.Cancel();
        _pairCts = null;
        _pairTarget = null;
        PairPanelVisible = false;
        if (!server.Invite.InvitePanelVisible) dictation.CancelInvite();
    }

    private string _code = "";
    public string Code
    {
        get => _code;
        set
        {
            // 붙여넣기는 PreviewTextInput을 거치지 않으므로 여기서 숫자만 남긴다 ("123 456"도 받는다)
            var digits = new string([.. value.Where(char.IsAsciiDigit).Take(CodeLength)]);
            if (digits == _code && digits == value) return;
            _code = digits;
            OnPropertyChanged();
            if (digits != value) server.RequestFocus(FocusTarget.CodeEnd);
            OnPropertyChanged(nameof(CodeCaps));
            if (digits.Length == CodeLength && !IsPairing) Pair(digits);
            else if (digits.Length > 0) ShowPairHint("");
        }
    }

    private async void Pair(string code)
    {
        if (_pairTarget is not { } target) return;
        if (dictation.ServerLockReason() is { } reason)
        {
            ShowPairHint(reason, error: true);
            return;
        }
        _pairCts?.Cancel();
        var cts = _pairCts = new CancellationTokenSource();
        IsPairing = true;
        ShowPairHint(UiText.Current.Pairing);
        try
        {
            var result = await dictation.PairAsync(target.BaseUri, code, cts.Token);
            if (cts.IsCancellationRequested) return;
            Log.Info($"페어링 완료: {result.ServerName ?? target.Name} ({target.BaseUri})");
            dictation.UseServer(target.BaseUri.GetLeftPart(UriPartial.Authority), result.Token, result.ServerId,
                result.ServerName ?? target.Name, result.DeviceId);
            server.IsExpanded = false; // 연결했으니 접는다 (찾기도 멈춘다)
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            Log.Warn($"페어링 실패: {ex.Message}");
            ShowPairHint(ex is ServerRejectedException ? Messages.WithoutStatus(ex.Message) : TranscriptionClient.DescribeError(ex), error: true);
            Code = "";
        }
        finally
        {
            IsPairing = false;
            if (PairPanelVisible) server.RequestFocus(FocusTarget.Code);
        }
    }

    internal void ShowPairHint(string text, bool error = false) =>
        PairHint = new Hint(text, error ? HintTone.Error : HintTone.Normal);

    partial void OnCodeFocusedChanged(bool value) => OnPropertyChanged(nameof(CodeCaps));
    partial void OnIsPairingChanged(bool value) => OnPropertyChanged(nameof(CodeCaps));

    public CodeCap[] CodeCaps => Enumerable.Range(0, CodeLength).Select(i => new CodeCap(
        i < Code.Length ? Code[i].ToString() : "",
        i == CodeLength / 2 ? "18,0,0,0" : i == 0 ? "0" : "8,0,0,0",
        CodeFocused && i == Math.Min(Code.Length, CodeLength - 1) && !IsPairing,
        i >= Code.Length)).ToArray();
}
