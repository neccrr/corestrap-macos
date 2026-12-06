using System.Runtime.InteropServices;

namespace Bloxstrap.Utility
{
    /// <summary>
    /// Cross-process lock backed by flock(2) on a file in Paths.Locks.
    /// Replaces the named Win32 mutexes upstream uses. The kernel drops the lock when the
    /// owning process exits, so a crash never leaves a stale lock behind.
    /// The lock file also records the owner's PID, which lets other processes signal it (SIGTERM).
    /// </summary>
    public sealed class FileLock : IDisposable
    {
        private const int LOCK_EX = 2, LOCK_NB = 4, LOCK_UN = 8;

        [DllImport("libc", SetLastError = true)]
        private static extern int flock(int fd, int operation);

        [DllImport("libc", SetLastError = true, EntryPoint = "open")]
        private static extern int sys_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, int mode);

        [DllImport("libc", SetLastError = true, EntryPoint = "close")]
        private static extern int sys_close(int fd);

        // raw open(2) instead of FileStream: .NET emulates FileShare with flock on Unix, which would
        // clash with our own flock. O_CLOEXEC keeps child processes (the watcher, integrations)
        // from inheriting and holding the lock.
        // O_CREAT is deliberately not used: open(2) is variadic, and on Apple Silicon variadic
        // arguments go on the stack, so a P/Invoke'd mode would be garbage. The file is created
        // beforehand with File.Open instead.
        private static readonly int OpenFlags = OperatingSystem.IsMacOS()
            ? 0x0002 | 0x01000000   // O_RDWR | O_CLOEXEC (Darwin)
            : 0x0002 | 0x00080000;  // O_RDWR | O_CLOEXEC (Linux, for tests)

        private int _fd = -1;

        public string Name { get; }
        public string FilePath { get; }
        public bool IsAcquired { get; private set; }

        public FileLock(string name)
        {
            Name = name;
            FilePath = GetPath(name);
        }

        public static string GetPath(string name)
        {
            string dir = String.IsNullOrEmpty(Paths.Locks) ? Path.Combine(Paths.Temp, "Locks") : Paths.Locks;
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, name + ".lock");
        }

        /// <summary>Try to take the lock without waiting.</summary>
        public bool TryAcquire()
        {
            if (IsAcquired)
                return true;

            if (!File.Exists(FilePath))
                using (File.Open(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)) { }

            int fd = sys_open(FilePath, OpenFlags, 0);

            if (fd < 0)
                throw new IOException($"Could not open lock file {FilePath} (errno {Marshal.GetLastPInvokeError()})");

            if (flock(fd, LOCK_EX | LOCK_NB) != 0)
            {
                sys_close(fd);
                return false;
            }

            // the PID goes in a side file: .NET emulates FileShare with flock on Unix, so other
            // processes could not read the locked file itself
            File.WriteAllText(FilePath + ".pid", Environment.ProcessId + "\n");

            _fd = fd;
            IsAcquired = true;
            return true;
        }

        public async Task<bool> AcquireAsync(TimeSpan timeout, CancellationToken token = default)
        {
            var deadline = DateTime.UtcNow + timeout;

            while (!TryAcquire())
            {
                if (timeout != Timeout.InfiniteTimeSpan && DateTime.UtcNow >= deadline)
                    return false;

                await Task.Delay(250, token);
            }

            return true;
        }

        /// <summary>Is another process currently holding this lock?</summary>
        public static bool IsHeld(string name)
        {
            using var probe = new FileLock(name);
            return !probe.TryAcquire();
        }

        /// <summary>PID recorded by the current holder, if any.</summary>
        public static int? GetHolderPid(string name)
        {
            try
            {
                string text = File.ReadAllText(GetPath(name) + ".pid").Trim();
                return int.TryParse(text, out int pid) ? pid : null;
            }
            catch (IOException) { return null; }
        }

        public void Release()
        {
            if (!IsAcquired || _fd < 0)
                return;

            try { File.Delete(FilePath + ".pid"); } catch (IOException) { }
            flock(_fd, LOCK_UN);
            sys_close(_fd);
            _fd = -1;
            IsAcquired = false;
        }

        public void Dispose() => Release();
    }

    /// <summary>macOS version of upstream Utility/InterProcessLock.cs, same API, backed by <see cref="FileLock"/>.</summary>
    public class InterProcessLock : IDisposable
    {
        private readonly FileLock _lock;

        public bool IsAcquired => _lock.IsAcquired;

        public InterProcessLock(string name) : this(name, TimeSpan.Zero) { }

        public InterProcessLock(string name, TimeSpan timeout)
        {
            _lock = new FileLock("Bloxstrap-" + name);

            if (timeout == TimeSpan.Zero)
                _lock.TryAcquire();
            else
                _lock.AcquireAsync(timeout).GetAwaiter().GetResult();
        }

        public void Dispose()
        {
            _lock.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
