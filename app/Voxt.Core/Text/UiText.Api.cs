namespace Voxt;

public abstract partial class UiText
{
    public abstract string ApiUnauthorized { get; }
    public abstract string ApiLengthRequired { get; }
    public abstract string ApiRequestTooLarge { get; }
    public abstract string ApiServerError { get; }
    public abstract string ApiInvalidRequestError { get; }
    public abstract string ApiNotADevice { get; }
    public abstract string ApiBusy { get; }
    public abstract string ApiUpdateInProgress { get; }
    public abstract string ApiUpdateUnsupported { get; }
    public abstract string ApiUpdateFailed(string? detail);
    public abstract string ApiInvalidModel { get; }
    public abstract string ApiStateBroken { get; }
    public abstract string ApiDeleteFailed { get; }
    public abstract string ApiModelNotReady { get; }
    public abstract string ApiInvalidAudio { get; }
    public abstract string ApiPairingClosed { get; }
    public abstract string ApiPairingExpired { get; }
    public abstract string ApiPairingLocked { get; }
    public abstract string ApiPairingWrongCode { get; }
}
