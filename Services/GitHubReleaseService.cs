using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Floaty.Services;

public sealed record GitHubRelease(string TagName, Uri ReleasePage);

public sealed class GitHubReleaseService
{
    private const string LatestReleaseEndpoint =
        "https://api.github.com/repos/DerJokko/Floaty/releases/latest";
    private static readonly HttpClient SharedClient = CreateClient();
    private readonly HttpClient _httpClient;

    public GitHubReleaseService()
        : this(SharedClient)
    {
    }

    public GitHubReleaseService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<GitHubRelease?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync(
            LatestReleaseEndpoint,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("tag_name", out var tagElement)
            || tagElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(tagElement.GetString())
            || !root.TryGetProperty("html_url", out var urlElement)
            || urlElement.ValueKind != JsonValueKind.String
            || !Uri.TryCreate(urlElement.GetString(), UriKind.Absolute, out var releasePage)
            || releasePage.Scheme != Uri.UriSchemeHttps
            || !string.Equals(releasePage.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("GitHub returned an invalid release response.");
        }

        var tagName = tagElement.GetString()!;
        if (!TryParseVersion(tagName, out _))
            throw new InvalidDataException($"GitHub returned an unsupported release tag: {tagName}");

        return new GitHubRelease(tagName, releasePage);
    }

    public static bool IsNewerRelease(Version installedVersion, string releaseTag)
    {
        if (!TryParseVersion(releaseTag, out var releaseVersion))
            return false;

        return releaseVersion.CompareTo(NormalizeVersion(installedVersion)) > 0;
    }

    private static bool TryParseVersion(string value, out Version version)
    {
        var versionText = value.Length > 0 && (value[0] is 'v' or 'V')
            ? value[1..]
            : value;
        if (!Version.TryParse(versionText, out var parsedVersion))
        {
            version = new Version(0, 0, 0, 0);
            return false;
        }

        version = NormalizeVersion(parsedVersion);
        return true;
    }

    private static Version NormalizeVersion(Version version) =>
        new(
            version.Major,
            Math.Max(0, version.Minor),
            Math.Max(0, version.Build),
            Math.Max(0, version.Revision));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Floaty-UpdateChecker");
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
