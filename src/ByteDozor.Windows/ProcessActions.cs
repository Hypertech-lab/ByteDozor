using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace ByteDozor.Windows;

internal sealed record ProcessTarget(int Pid, string Exe, DateTime StartedUtc, string WindowTitle)
{
    public string Label => $"PID {Pid}   ·   {StartedUtc.ToLocalTime():dd.MM HH:mm:ss}" +
        (WindowTitle.Length == 0 ? "" : $"   ·   {WindowTitle}");
}

internal static class ProcessActions
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    private static readonly string WindowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
    private static readonly int Session = CurrentSession();
    private static readonly SecurityIdentifier? Owner = CurrentOwner();

    private static int CurrentSession()
    {
        using var current = Process.GetCurrentProcess();
        return current.SessionId;
    }

    private static SecurityIdentifier? CurrentOwner()
    {
        using var current = WindowsIdentity.GetCurrent();
        return current.User;
    }

    internal static bool CanInspect(string exe) =>
        !string.IsNullOrWhiteSpace(exe) && Path.IsPathFullyQualified(exe) &&
        !exe.StartsWith(@"\\", StringComparison.Ordinal) &&
        !exe.StartsWith(WindowsFolder, StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(exe, Path.Combine(AppContext.BaseDirectory, "ByteDozor.exe"), StringComparison.OrdinalIgnoreCase) &&
        exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    // Keep the same handle for identity checks and termination, even if the PID is later reused.
    private static bool Matches(Process process, string exe)
    {
        if (process.Id <= 4 || process.Id == Environment.ProcessId || process.SessionId != Session)
            return false;

        var handle = process.SafeHandle;
        if (process.HasExited || !IsProcessCritical(handle, out bool critical) || critical ||
            !string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
            return false;

        const uint TokenQuery = 0x0008;
        if (!OpenProcessToken(handle, TokenQuery, out var token)) return false;
        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
            return Owner != null && identity.User is { } user && Owner.Equals(user);
    }

    internal static ProcessTarget[] Find(string exe)
    {
        if (!CanInspect(exe)) return [];
        var found = new List<ProcessTarget>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
        {
            using (process)
            {
                try
                {
                    if (Matches(process, exe))
                        found.Add(new(process.Id, exe, process.StartTime.ToUniversalTime(), process.MainWindowTitle));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException)
                {
                    // It exited during enumeration or Windows denied access.
                }
            }
        }
        return found.OrderByDescending(p => p.WindowTitle.Length > 0).ThenBy(p => p.StartedUtc).ToArray();
    }

    internal static bool End(ProcessTarget target)
    {
        if (!CanInspect(target.Exe)) return false;
        try
        {
            using var process = Process.GetProcessById(target.Pid);
            if (!Matches(process, target.Exe) || process.StartTime.ToUniversalTime() != target.StartedUtc)
                return false;
            process.Kill(entireProcessTree: false);
            if (!process.WaitForExit(3000))
                throw new TimeoutException("Windows пока не подтвердила завершение процесса.");
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }
}
