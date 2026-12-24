using System.Text.Json;
using System.Text.Json.Nodes;

namespace TaskBarOne.Updates;

/// <summary>A published version of TaskBarOne: its setup file, and the SHA-256 GitHub recorded when it was uploaded.</summary>
internal sealed record Release(Version Version, Uri Setup, long Size, string Sha256)
{
    /// <summary>
    /// Reads GitHub's description of the latest release. Null unless everything needed to install it safely is there:
    /// a plain version tag, this project's setup file of that same version, and its fingerprint.
    /// </summary>
    public static Release? Parse(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject release || ParseTag((string?)release["tag_name"]) is not { } version) return null;

            string setupName = SetupName(version);
            foreach (var asset in release["assets"] as JsonArray ?? [])
            {
                if ((string?)asset?["name"] != setupName) continue;
                if (!Uri.TryCreate((string?)asset["browser_download_url"], UriKind.Absolute, out var url)
                    || url.Scheme != Uri.UriSchemeHttps || url.Host != "github.com") return null;
                if ((string?)asset["digest"] is not { } digest || !digest.StartsWith("sha256:", StringComparison.Ordinal)) return null;
                string sha = digest["sha256:".Length..].ToLowerInvariant();
                if (sha.Length != 64 || !sha.All(char.IsAsciiHexDigit)) return null;
                return (long?)asset["size"] is > 0 and var size ? new Release(version, url, size, sha) : null;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            // Not the answer GitHub normally gives; treated as no release.
        }
        return null;
    }

    public static string SetupName(Version version) => $"TaskBarOne-Setup-{version.ToString(3)}.exe";

    /// <summary>"v1.2.3", and nothing else.</summary>
    public static Version? ParseTag(string? tag) =>
        tag is ['v', .. var number] && Version.TryParse(number, out var version) && version.Build >= 0 && version.Revision < 0
            ? version : null;
}
