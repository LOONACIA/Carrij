namespace Voxt;

public sealed partial class EnglishText
{
    public override string ApiUnauthorized => "Missing or invalid token.";
    public override string ApiLengthRequired => "Content-Length is required.";
    public override string ApiRequestTooLarge => "The request is too large.";
    public override string ApiServerError => "Internal server error. Check the server logs.";
    public override string ApiInvalidRequestError => "Invalid request.";
    public override string ApiNotADevice => "Only a paired device can disconnect.";
    public override string ApiBusy => "The server is transcribing. Try again shortly.";
    public override string ApiUpdateInProgress => "An update is already in progress.";
    public override string ApiUpdateUnsupported => "Only Mac services can update from the app. Run the installation command again on the server.";
    public override string ApiUpdateFailed(string? detail) => string.IsNullOrWhiteSpace(detail) ? "Update failed." : $"Update failed: {detail}";
    public override string ApiInvalidModel => "Choose 2.0 or nano.";
    public override string ApiStateBroken => "Can't read or save server data. Check the server logs.";
    public override string ApiDeleteFailed => "Couldn't delete model files. If you just switched models, try again shortly. Check the server logs.";
    public override string ApiModelNotReady => "The model isn't ready.";
    public override string ApiInvalidAudio => "Invalid audio.";
    public override string ApiPairingClosed => "Pairing is closed. Run pair on the server to get a code.";
    public override string ApiPairingExpired => "Code expired. Run pair again.";
    public override string ApiPairingLocked => "Too many incorrect attempts. Run pair again for a new code.";
    public override string ApiPairingWrongCode => "Incorrect pairing code.";
}
