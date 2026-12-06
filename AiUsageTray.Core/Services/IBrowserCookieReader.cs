namespace AiUsageTray.Services;

public interface IBrowserCookieReader
{
    string? GetCookieValue(string hostSuffix, string cookieName);
}

public sealed class NullBrowserCookieReader : IBrowserCookieReader
{
    public static readonly NullBrowserCookieReader Instance = new();
    public string? GetCookieValue(string hostSuffix, string cookieName) => null;
}
