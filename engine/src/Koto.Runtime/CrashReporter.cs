using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Koto.Runtime;

/// <summary>
/// Writes a crash report when the process dies of an unhandled exception: a minidump (Windows) and the session
/// report, side by side in the reports folder, so a tester's crash can be debugged from home.
/// </summary>
public static partial class CrashReporter
{
    private static SessionReport? current;
    private static string? folder;

    /// <summary>Catch unhandled exceptions for the rest of the process's life. Call once, at start.</summary>
    /// <param name="report">The session's report, kept up to date by the host.</param>
    /// <param name="reports">The folder reports go in.</param>
    public static void Install(SessionReport report, string reports)
    {
        current = report;
        folder = reports;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write(e.ExceptionObject as Exception ?? new InvalidOperationException(e.ExceptionObject?.ToString()), "crash");
    }

    /// <summary>Write a minidump and the report now. Returns the report's path, or null when nothing was installed.</summary>
    /// <param name="error">The exception.</param>
    /// <param name="outcome"><c>crash</c> or <c>error</c>.</param>
    public static string? Write(Exception error, string outcome = "crash")
    {
        if (current is null || folder is null)
        {
            return null;
        }

        string stem = Path.Combine(folder, $"{outcome}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}");
        string? dump = null;
        try
        {
            Directory.CreateDirectory(folder);
            dump = WriteMinidump(stem + ".dmp") ? Path.GetFileName(stem + ".dmp") : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
            current.Log($"crash: no minidump ({e.Message})");
        }

        string path = stem + ".kreport";
        current.Write(path, outcome, 1, error, dump);
        return path;
    }

    /// <summary>Write a minidump of this process (Windows only; elsewhere returns false).</summary>
    /// <param name="path">The <c>.dmp</c> file.</param>
    public static bool WriteMinidump(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        using Process self = Process.GetCurrentProcess();

        // MiniDumpWithDataSegs | MiniDumpWithHandleData | MiniDumpWithIndirectlyReferencedMemory | MiniDumpWithThreadInfo
        const uint type = 0x1 | 0x4 | 0x40 | 0x1000;
        return MiniDumpWriteDump(self.Handle, (uint)self.Id, file.SafeFileHandle.DangerousGetHandle(), type, 0, 0, 0);
    }

    [LibraryImport("dbghelp.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MiniDumpWriteDump(nint process, uint processId, nint file, uint type, nint exception, nint userStream, nint callback);
}
