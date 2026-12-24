namespace ModernRemote.Storage;

internal sealed class PreviewCredentials : ICredentials
{
    private readonly Dictionary<Guid, string> _entries = [];
    private readonly Queue<CredentialVerification> _responses = new(
        (Environment.GetEnvironmentVariable("MODERNREMOTE_PREVIEW_CONSENT") ?? "")
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(value => Enum.TryParse<CredentialVerification>(value, out var result) ? result : CredentialVerification.Unavailable));

    public string? Read(Guid id) => _entries.GetValueOrDefault(id);
    public void Save(Guid id, string password) => _entries[id] = password;
    public void Delete(Guid id) => _entries.Remove(id);

    public async Task<CredentialVerification> VerifyAsync(string message, CancellationToken cancellation)
    {
        var result = _responses.TryDequeue(out var next) ? next : CredentialVerification.Verified;
        await Task.Delay(350, cancellation).ConfigureAwait(false);
        return result;
    }

    // Headless interactions leave the Windows clipboard untouched.
    public void Copy(string value) { }
}
