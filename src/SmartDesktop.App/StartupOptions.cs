using System.IO;

namespace SmartDesktop.App;

internal sealed record StartupOptions(bool Mock, bool Smoke, bool UiSelfTest, bool ReadOnlyCheck,
    string? SettingsRoot, string? ChainReport, bool AutoStart)
{
    internal static StartupOptions Parse(string[] args)
    {
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var pieces = args[i].Split('=', 2);
            var name = pieces[0].ToLowerInvariant();
            if (name is "--settings" or "--native-chain")
            {
                var value = pieces.Length == 2 ? pieces[1] : i + 1 < args.Length && !args[i + 1].StartsWith("--")
                    ? args[++i] : "";
                if (string.IsNullOrWhiteSpace(value) || !values.TryAdd(name, Path.GetFullPath(value)))
                    throw new ArgumentException($"{name} 需要一个路径，且只能设置一次。");
            }
            else if (pieces.Length != 1 || name is not ("--mock" or "--native" or "--smoke" or "--ui-self-test" or "--startup-check" or "--autostart") || !flags.Add(name))
                throw new ArgumentException($"启动参数无效：{name}。开发模拟使用 --mock。");
        }

        var smoke = flags.Contains("--smoke");
        var selfTest = flags.Contains("--ui-self-test");
        var startupCheck = flags.Contains("--startup-check");
        var mock = flags.Contains("--mock") || smoke || selfTest;
        var chain = values.GetValueOrDefault("--native-chain");
        var settings = values.GetValueOrDefault("--settings");
        var autoStart = flags.Contains("--autostart");
        if ((mock && (flags.Contains("--native") || settings is not null)) || (smoke && selfTest) ||
            (chain is not null && (smoke || selfTest || startupCheck)) || (startupCheck && mock) ||
            (autoStart && (mock || startupCheck || chain is not null)))
            throw new ArgumentException("生产数据目录、开发自检与模拟模式的启动参数互相冲突。");
        return new StartupOptions(mock, smoke, selfTest, startupCheck, settings, chain, autoStart);
    }
}
