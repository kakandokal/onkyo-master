using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace OnkyoMaster.Services;

internal static class WindowsShutdown
{
    public static bool IsPowerOffRequested()
    {
        // Windows reports a reboot and a power-off to WPF with the same session-ending reason.
        // Inspect the latest request (1074) or cancellation/failure (1075/1073), including reboots.
        const string filter = "*[System[Provider[@Name='User32'] and (EventID=1074 or EventID=1075 or EventID=1073)" +
                              " and TimeCreated[timediff(@SystemTime) >= 0 and timediff(@SystemTime) <= 30000]]]";
        try
        {
            var query = new EventLogQuery("System", PathType.LogName, filter) { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            using var record = reader.ReadEvent();
            if (record?.Id != 1074) return false;
            var fields = record.Properties;
            return fields.Count >= 5 && fields[4].Value is string action && IsPowerOffAction(action);
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    private static bool IsPowerOffAction(string action)
    {
        // User32 writes param5 in the initiating process's UI language. System processes can
        // use English even on a localized desktop, or the Russian system language on an English desktop.
        if (action.Equals("shutdown", StringComparison.OrdinalIgnoreCase)
            || action.Equals("power off", StringComparison.OrdinalIgnoreCase)
            || action is "Завершить работу" or "Выключение питания") return true;
        return MatchesUser32String(action, 706) || MatchesUser32String(action, 707);
    }

    private static bool MatchesUser32String(string action, int resourceId)
    {
        var value = new StringBuilder(128);
        var user32 = Path.Combine(Environment.SystemDirectory, "user32.dll");
        return SHLoadIndirectString($"@{user32},-{resourceId}", value, (uint)value.Capacity, IntPtr.Zero) == 0
            && value.Length > 0 && action.Equals(value.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHLoadIndirectString(string source, StringBuilder output, uint capacity, IntPtr reserved);
}
