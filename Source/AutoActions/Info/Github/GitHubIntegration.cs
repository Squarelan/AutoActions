using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodectoryCore.Logging;
using Octokit;

namespace AutoActions.Info.Github
{
    public static class GitHubIntegration
    {
        private static readonly object _clientLock = new object();
        private static GitHubClient _client = null;

        private static GitHubClient GetClient()
        {
            if (_client != null)
                return _client;
            lock (_clientLock)
            {
                if (_client == null)
                {
                    Globals.Logs.Add($"Connecting to GitHub...", false);
                    var client = new GitHubClient(new ProductHeaderValue("AutoActions"));
                    client.SetRequestTimeout(new TimeSpan(0, 0, 10));
                    _client = client;
                }
                return _client;
            }
        }
        public static GitHubData GetGitHubData()
        {
            var client = GetClient();
            Globals.Logs.Add($"Requesting releases...", false);
            Release release;
            // Point updates at this Chinese fork so auto-update keeps the localized build
            // instead of overwriting it with the upstream English/German release.
            release = client.Repository.Release.GetLatest("Squarelan", "AutoActions").GetAwaiter().GetResult();
            Version latestGitHubVersion = ParseVersionTag(release.TagName);
            DateTime latestReleaseDate = release.PublishedAt.HasValue ? release.PublishedAt.Value.DateTime : DateTime.MinValue;
            Globals.Logs.Add($"Releases found. Latest version: {latestGitHubVersion}", false);

            List<string> sourceForgeAdditions = new List<string>()
            {
                "\n\n"+ @"[![Download HDR Profile]",
                "\n" + @"[![Download HDR Profile]",
                "\n\n" + @"[![Download AutoActions]",
                "\n" + @"[![Download AutoActions]",
                "\n\n" + @"[![Download AutoHDR]",
                "\n" + @"[![Download AutoHDR]"
            };

            string releaseChangelog = release.Body ?? string.Empty;
            foreach (string sourceForgeAddition in sourceForgeAdditions)
            {
                int markerIndex = releaseChangelog.IndexOf(sourceForgeAddition, StringComparison.Ordinal);
                if (markerIndex >= 0)
                    releaseChangelog = releaseChangelog.Substring(0, markerIndex);
            }

            string changelog = $"[{release.TagName}]\r\n\r\n{releaseChangelog}";
            Globals.Logs.Add($"Creating GitHubData...", false);
            var assets = release.Assets ?? Array.Empty<ReleaseAsset>();
            var assetx64 = assets.FirstOrDefault(a =>
                a.Name != null
                && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                && a.Name.IndexOf("_X64", StringComparison.OrdinalIgnoreCase) >= 0);
            var assetx86 = assets.FirstOrDefault(a =>
                a.Name != null
                && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                && a.Name.IndexOf("_X86", StringComparison.OrdinalIgnoreCase) >= 0);
            return new GitHubData(changelog, latestGitHubVersion, latestReleaseDate, $@"https://github.com/Squarelan/AutoActions/releases/tag/{release.TagName}", assetx64 != null ? assetx64.BrowserDownloadUrl : "", assetx86 != null ? assetx86.BrowserDownloadUrl : "");
        }

        /// <summary>
        /// Parses a release tag into a Version, tolerating a leading "v" and any
        /// non-numeric suffix (e.g. "v1.9.28", "1.9.28-zh"). Falls back to 0.0.0.0
        /// so a malformed tag can never crash the update check.
        /// </summary>
        private static Version ParseVersionTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return new Version(0, 0, 0);
            var match = System.Text.RegularExpressions.Regex.Match(tag, @"\d+(\.\d+){1,3}");
            if (!match.Success)
                return new Version(0, 0, 0);
            var parsed = new Version(match.Value);
            // Normalize to Major.Minor.Build (3 components) to match
            // VersionExtension.ApplicationVersion(), which drops the revision.
            // Otherwise a 4-segment tag like "1.9.28.0" compares as newer than the
            // running 3-segment "1.9.28" and the app updates to itself forever.
            return new Version(parsed.Major, System.Math.Max(parsed.Minor, 0), System.Math.Max(parsed.Build, 0));
        }
    }
}
