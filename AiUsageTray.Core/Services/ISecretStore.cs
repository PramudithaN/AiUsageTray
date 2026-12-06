namespace AiUsageTray.Services;

public interface ISecretStore
{
    IReadOnlyDictionary<string, string?> LoadSecrets();
    void SaveSecrets(IReadOnlyDictionary<string, string?> secrets);
}

public sealed class NullSecretStore : ISecretStore
{
    public static readonly NullSecretStore Instance = new();
    private static readonly IReadOnlyDictionary<string, string?> Empty = new Dictionary<string, string?>();

    public IReadOnlyDictionary<string, string?> LoadSecrets() => Empty;
    public void SaveSecrets(IReadOnlyDictionary<string, string?> secrets) { }
}
