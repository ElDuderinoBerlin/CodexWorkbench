namespace CodexVsix.Services;

internal enum IsolatedPromptFailure
{
    None,
    ProviderUnsupported,
    Timeout,
    Failed
}

internal readonly struct IsolatedPromptResult
{
    private IsolatedPromptResult(string? text, IsolatedPromptFailure failure)
    {
        Text = text;
        Failure = failure;
    }

    internal string? Text { get; }
    internal IsolatedPromptFailure Failure { get; }

    internal static IsolatedPromptResult Success(string? text) =>
        string.IsNullOrWhiteSpace(text) ? Fail(IsolatedPromptFailure.Failed) : new(text, IsolatedPromptFailure.None);

    internal static IsolatedPromptResult Fail(IsolatedPromptFailure failure) => new(null, failure);
}
