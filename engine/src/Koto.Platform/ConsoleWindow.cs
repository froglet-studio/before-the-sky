using System.Runtime.InteropServices;

namespace Koto.Platform;

/// <summary>
/// The console window Windows opens for a console program started from Explorer or the Start menu. A windowed app
/// started that way does not want it, but the same exe run from a terminal (or by CI) must keep printing there.
/// </summary>
public static partial class ConsoleWindow
{
    /// <summary>
    /// Close the console when this process is the only one attached to it (Windows made it just for us), and send
    /// Console.Out and Console.Error nowhere. A terminal the process was started from is left alone.
    /// </summary>
    /// <returns>True when the console was closed; false on other systems, or when started from a terminal.</returns>
    public static bool DetachIfOwn()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        // redirected output (CI, a build's smoke run, a pipe) means someone is reading it: keep it
        if (Console.IsErrorRedirected || Console.IsOutputRedirected)
        {
            return false;
        }

        Span<uint> ids = stackalloc uint[4];
        uint count = GetConsoleProcessList(ref MemoryMarshal.GetReference(ids), (uint)ids.Length);
        if (count != 1 || !FreeConsole())
        {
            return false;
        }

        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);
        return true;
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetConsoleProcessList(ref uint ids, uint count);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();
}
