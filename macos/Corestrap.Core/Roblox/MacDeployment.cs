using Bloxstrap.AppData;
using Bloxstrap.Platform;
using Bloxstrap.RobloxInterfaces;

namespace Bloxstrap.Roblox
{
    /// <summary>
    /// macOS counterpart of the package parts of upstream RobloxInterfaces/Deployment.cs.
    /// Version lookup (clientsettingscdn client-version API) and mirror selection are reused from
    /// upstream Deployment; only the download location differs.
    ///
    /// Roblox for macOS is published as one zip per version:
    ///   Intel:          {mirror}/mac/{version}-RobloxPlayer.zip
    ///   Apple Silicon:  {mirror}/mac/arm64/{version}-RobloxPlayer.zip
    /// Non-production channels are tried under /channel/{name}/ and /channel/common/ first.
    /// </summary>
    public static class MacDeployment
    {
        public static IEnumerable<string> GetZipCandidates(string baseUrl, string channel, string versionGuid, string zipName, bool arm64)
        {
            string arch = arm64 ? "/mac/arm64" : "/mac";
            string file = $"{versionGuid}-{zipName}";

            if (!String.Equals(channel, Deployment.DefaultChannel, StringComparison.OrdinalIgnoreCase))
            {
                yield return $"{baseUrl}/channel/{channel.ToLowerInvariant()}{arch}/{file}";
                yield return $"{baseUrl}/channel/common{arch}/{file}";
            }

            yield return $"{baseUrl}{arch}/{file}";
        }

        /// <summary>Which builds to try, best first: native arm64 on Apple Silicon (unless disabled), then Intel.</summary>
        public static IEnumerable<bool> GetArchitecturePreference(bool appleSilicon, bool forceIntel)
        {
            if (appleSilicon && !forceIntel)
                yield return true;

            yield return false;
        }

        public record ResolvedPackage(string Url, bool Arm64, long? Size);

        /// <summary>Find the first download URL that exists for this version.</summary>
        public static async Task<ResolvedPackage> ResolvePackageAsync(MacAppData appData, string versionGuid, CancellationToken token)
        {
            const string LOG_IDENT = "MacDeployment::ResolvePackageAsync";

            var tried = new List<string>();

            foreach (bool arm64 in GetArchitecturePreference(MacOS.IsAppleSilicon, MacApp.Settings.Prop.ForceIntelRoblox))
            {
                foreach (string url in GetZipCandidates(Deployment.BaseUrl, Deployment.Channel, versionGuid, appData.ZipName, arm64))
                {
                    tried.Add(url);

                    using var request = new HttpRequestMessage(HttpMethod.Head, url);
                    using var response = await App.HttpClient.SendAsync(request, token);

                    App.Logger.WriteLine(LOG_IDENT, $"HEAD {url} -> {(int)response.StatusCode}");

                    if (response.IsSuccessStatusCode)
                    {
                        if (!arm64 && MacOS.IsAppleSilicon)
                            App.Logger.WriteLine(LOG_IDENT, "Using the Intel build; Roblox will run under Rosetta 2");

                        return new ResolvedPackage(url, arm64, response.Content.Headers.ContentLength);
                    }
                }
            }

            throw new InvalidHTTPResponseException($"Could not find a macOS download for {versionGuid}. Tried:\n{String.Join('\n', tried)}");
        }

        /// <summary>Download to the cache folder with progress reporting. Returns the local zip path.</summary>
        public static async Task<string> DownloadAsync(ResolvedPackage package, string versionGuid, IProgress<double?> progress, CancellationToken token)
        {
            const string LOG_IDENT = "MacDeployment::DownloadAsync";

            Directory.CreateDirectory(Paths.Downloads);

            string fileName = $"{versionGuid}-{(package.Arm64 ? "arm64" : "x86_64")}-{Path.GetFileName(new Uri(package.Url).AbsolutePath)}";
            string destination = Path.Combine(Paths.Downloads, fileName);
            string partial = destination + ".part";

            if (File.Exists(destination) && package.Size is long expected && new FileInfo(destination).Length == expected)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Already downloaded: {destination}");
                return destination;
            }

            App.Logger.WriteLine(LOG_IDENT, $"Downloading {package.Url}");

            using var response = await App.HttpClient.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();

            long? total = response.Content.Headers.ContentLength ?? package.Size;

            await using (var source = await response.Content.ReadAsStreamAsync(token))
            await using (var target = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                long read = 0;
                int n;
                double lastReported = -1;

                while ((n = await source.ReadAsync(buffer, token)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, n), token);
                    read += n;

                    if (total is long t && t > 0)
                    {
                        double pct = Math.Floor(read * 100.0 / t);
                        if (pct != lastReported)
                        {
                            lastReported = pct;
                            progress.Report(pct);
                        }
                    }
                }

                if (total is long size && read != size)
                    throw new InvalidHTTPResponseException($"Download was cut short ({read} of {size} bytes)");
            }

            File.Move(partial, destination, overwrite: true);

            App.Logger.WriteLine(LOG_IDENT, $"Saved to {destination}");
            return destination;
        }
    }
}
