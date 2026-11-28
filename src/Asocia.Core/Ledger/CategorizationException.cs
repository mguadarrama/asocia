namespace Asocia.Core.Ledger;

public sealed class CategorizationException(CategorizationErrorCode code, string message) : Exception(message)
{
    public CategorizationErrorCode Code { get; } = code;
}
