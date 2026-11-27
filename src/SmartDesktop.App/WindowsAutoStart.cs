using Microsoft.Win32;

namespace SmartDesktop.App;

internal sealed class WindowsAutoStart(RegistryKey hive, string keyPath, string executable)
{
    private const string ValueName = "SmartDesktop";
    internal string Command => $"\"{executable}\" --autostart";

    internal static WindowsAutoStart CurrentUser(string executable) =>
        new(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", executable);

    internal (bool Registered, bool CurrentPath) Read()
    {
        using var key = hive.OpenSubKey(keyPath);
        var registered = key?.GetValue(ValueName) as string;
        return (registered is not null, string.Equals(registered, Command, StringComparison.OrdinalIgnoreCase));
    }

    internal void Set(bool enabled)
    {
        if (enabled)
        {
            if (Command.Length > 260) throw new System.IO.IOException("程序路径太长。请解压到较短的固定路径后重试。");
            using var key = hive.CreateSubKey(keyPath);
            key.SetValue(ValueName, Command, RegistryValueKind.String);
        }
        else
        {
            using var key = hive.OpenSubKey(keyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    internal void RemoveCurrent()
    {
        using var key = hive.OpenSubKey(keyPath, writable: true);
        if (key is not null && string.Equals(key.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase))
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
