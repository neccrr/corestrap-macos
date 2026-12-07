using System.Runtime.InteropServices;

namespace Bloxstrap.Platform
{
    /// <summary>
    /// Thin wrappers around the macOS tools and APIs the port needs:
    /// ditto (archive extraction), xattr (quarantine), codesign (ad-hoc signing),
    /// open (launching apps and URLs), Launch Services (URL scheme handlers) and CPU detection.
    /// </summary>
    public static class MacOS
    {
        public const string Ditto = "/usr/bin/ditto";
        public const string Xattr = "/usr/bin/xattr";
        public const string Codesign = "/usr/bin/codesign";
        public const string Open = "/usr/bin/open";
        public const string Pgrep = "/usr/bin/pgrep";
        public const string LsRegister = "/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister";

        public static bool IsMacOS => OperatingSystem.IsMacOS();

        public record ToolResult(int ExitCode, string Output, string Error)
        {
            public bool Success => ExitCode == 0;
        }

        /// <summary>Run a tool with an argument list (no shell, no quoting issues) and capture its output.</summary>
        public static async Task<ToolResult> RunAsync(string fileName, IEnumerable<string> args, CancellationToken token = default)
        {
            const string LOG_IDENT = "MacOS::RunAsync";

            var psi = new ProcessStartInfo(fileName)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };

            foreach (string arg in args)
                psi.ArgumentList.Add(arg);

            App.Logger.WriteLine(LOG_IDENT, $"{fileName} {String.Join(' ', psi.ArgumentList)}");

            using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {fileName}");

            var stdout = process.StandardOutput.ReadToEndAsync(token);
            var stderr = process.StandardError.ReadToEndAsync(token);

            await process.WaitForExitAsync(token);

            var result = new ToolResult(process.ExitCode, await stdout, await stderr);

            if (!result.Success)
                App.Logger.WriteLine(LOG_IDENT, $"{Path.GetFileName(fileName)} exited with {result.ExitCode}: {result.Error.Trim()}");

            return result;
        }

        private static async Task RunCheckedAsync(string fileName, IEnumerable<string> args, CancellationToken token = default)
        {
            var result = await RunAsync(fileName, args, token);

            if (!result.Success)
                throw new InvalidOperationException($"{Path.GetFileName(fileName)} failed ({result.ExitCode}): {result.Error.Trim()}");
        }

        /// <summary>
        /// Extract a zip with ditto, which keeps symlinks, executable bits and extended attributes
        /// that .app bundles rely on (plain unzip and System.IO.Compression lose some of these).
        /// </summary>
        public static Task ExtractZipAsync(string zipPath, string destination, CancellationToken token = default)
        {
            Directory.CreateDirectory(destination);
            return RunCheckedAsync(Ditto, new[] { "-x", "-k", zipPath, destination }, token);
        }

        /// <summary>Remove the com.apple.quarantine attribute recursively so Gatekeeper does not block the bundle.</summary>
        public static async Task RemoveQuarantineAsync(string path, CancellationToken token = default)
        {
            // xattr exits non-zero when the attribute is absent on some files; that is fine.
            await RunAsync(Xattr, new[] { "-dr", "com.apple.quarantine", path }, token);
        }

        /// <summary>Ad-hoc re-sign a bundle after its contents changed, so macOS will still run it.</summary>
        public static Task AdHocSignAsync(string bundlePath, CancellationToken token = default) =>
            RunCheckedAsync(Codesign, new[] { "--force", "--deep", "--sign", "-", bundlePath }, token);

        public static async Task<bool> VerifySignatureAsync(string bundlePath, CancellationToken token = default) =>
            (await RunAsync(Codesign, new[] { "--verify", "--deep", "--strict", bundlePath }, token)).Success;

        /// <summary>Reveal a file or folder in Finder (replaces explorer.exe /select).</summary>
        public static void Reveal(string path) => Process.Start(Open, new[] { "-R", path });

        /// <summary>Open a folder, file or URL with its default handler (replaces ShellExecute).</summary>
        public static void OpenPath(string pathOrUrl) => Process.Start(Open, new[] { pathOrUrl });

        /// <summary>PIDs of running processes whose name matches exactly.</summary>
        public static async Task<IReadOnlyList<int>> FindProcessesAsync(string exactName)
        {
            var result = await RunAsync(Pgrep, new[] { "-x", exactName });

            return result.Output
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => int.TryParse(x.Trim(), out int pid) ? pid : 0)
                .Where(x => x != 0)
                .ToList();
        }

        // ---------- CPU architecture ----------

        [DllImport("libc", SetLastError = true)]
        private static extern int sysctlbyname(string name, out int oldp, ref IntPtr oldlenp, IntPtr newp, IntPtr newlen);

        private static int? SysctlInt(string name)
        {
            if (!IsMacOS)
                return null;

            IntPtr len = (IntPtr)sizeof(int);
            return sysctlbyname(name, out int value, ref len, IntPtr.Zero, IntPtr.Zero) == 0 ? value : null;
        }

        /// <summary>True on Apple Silicon hardware, even when this process runs under Rosetta 2.</summary>
        public static bool IsAppleSilicon =>
            RuntimeInformation.OSArchitecture == Architecture.Arm64 || SysctlInt("hw.optional.arm64") == 1;

        /// <summary>True when this process is an x86_64 build being translated by Rosetta 2.</summary>
        public static bool IsRunningUnderRosetta => SysctlInt("sysctl.proc_translated") == 1;

        // ---------- Launch Services (URL scheme handlers) ----------

        private const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";
        private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const uint kCFStringEncodingUTF8 = 0x08000100;

        [DllImport(CoreFoundation)]
        private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, string value, uint encoding);

        [DllImport(CoreFoundation)]
        private static extern void CFRelease(IntPtr cf);

        [DllImport(CoreFoundation)]
        private static extern bool CFStringGetCString(IntPtr theString, byte[] buffer, long bufferSize, uint encoding);

        // Deprecated since macOS 12 in favour of NSWorkspace.setDefaultApplication(at:toOpenURLsWithScheme:),
        // but still functional for custom schemes and callable without an Objective-C bridge.
        // TODO(macos): move to NSWorkspace once the Avalonia UI gives us an Objective-C runtime bridge.
        [DllImport(CoreServices)]
        private static extern int LSSetDefaultHandlerForURLScheme(IntPtr inURLScheme, IntPtr inHandlerBundleID);

        [DllImport(CoreServices)]
        private static extern IntPtr LSCopyDefaultHandlerForURLScheme(IntPtr inURLScheme);

        /// <summary>Bundle id of the app that currently opens <paramref name="scheme"/>:// links.</summary>
        public static string? GetDefaultUrlHandler(string scheme)
        {
            if (!IsMacOS)
                return null;

            IntPtr cfScheme = CFStringCreateWithCString(IntPtr.Zero, scheme, kCFStringEncodingUTF8);

            try
            {
                IntPtr handler = LSCopyDefaultHandlerForURLScheme(cfScheme);
                if (handler == IntPtr.Zero)
                    return null;

                try
                {
                    var buffer = new byte[512];
                    return CFStringGetCString(handler, buffer, buffer.Length, kCFStringEncodingUTF8)
                        ? Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0) is int n and >= 0 ? n : buffer.Length)
                        : null;
                }
                finally { CFRelease(handler); }
            }
            finally { CFRelease(cfScheme); }
        }

        /// <summary>Make the app with <paramref name="bundleId"/> the default handler for <paramref name="scheme"/>.</summary>
        public static bool SetDefaultUrlHandler(string scheme, string bundleId)
        {
            const string LOG_IDENT = "MacOS::SetDefaultUrlHandler";

            if (!IsMacOS)
                return false;

            IntPtr cfScheme = CFStringCreateWithCString(IntPtr.Zero, scheme, kCFStringEncodingUTF8);
            IntPtr cfBundle = CFStringCreateWithCString(IntPtr.Zero, bundleId, kCFStringEncodingUTF8);

            try
            {
                int status = LSSetDefaultHandlerForURLScheme(cfScheme, cfBundle);
                App.Logger.WriteLine(LOG_IDENT, $"{scheme} -> {bundleId}: OSStatus {status}");
                return status == 0;
            }
            finally
            {
                CFRelease(cfScheme);
                CFRelease(cfBundle);
            }
        }

        /// <summary>Register (or re-register) an app bundle with Launch Services so its Info.plist URL types are known.</summary>
        public static Task RegisterBundleAsync(string bundlePath) =>
            RunAsync(LsRegister, new[] { "-f", bundlePath });

        public static Task UnregisterBundleAsync(string bundlePath) =>
            RunAsync(LsRegister, new[] { "-u", bundlePath });
    }
}
