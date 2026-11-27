using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace SmartDesktop.App;

internal sealed record PortablePackageFile(string Path, string Sha256);
internal sealed record PortablePackageManifest(string Product, int Version, PortablePackageFile[] Files);

internal sealed class PortableUninstall
{
    internal const string ManifestName = "smartdesktop-package.json";
    private const string ApplicationName = "SmartDesktop.App.exe";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly string _executable;
    private readonly string _manifestHash;
    internal IReadOnlySet<string> ProgramFiles { get; }

    private PortableUninstall(string executable, string manifestHash, HashSet<string> files)
    {
        _executable = executable;
        _manifestHash = manifestHash;
        ProgramFiles = files;
    }

    internal static bool IsPackaged(string? executable) => executable is not null &&
        Paths.Equals(Path.GetFileName(executable), ApplicationName) &&
        File.Exists(Path.Combine(Path.GetDirectoryName(executable)!, ManifestName));

    internal static PortableUninstall Inspect(string executable)
    {
        if (!IsPackaged(executable) || DesktopPanelStore.LocalPath(executable) is not { } local ||
            Path.GetDirectoryName(local) is not { } root || Paths.Equals(root, Path.GetPathRoot(root)))
            throw new IOException("这个副本没有可验证的卸载清单。");
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Paths.Equals(root, windows) || root.StartsWith(windows + '\\', StringComparison.OrdinalIgnoreCase))
            throw new IOException("程序包不能从 Windows 系统目录执行卸载。");
        DesktopVerifiedCopy.CheckDirectories(root);
        var manifestPath = Path.Combine(root, ManifestName);
        if (!DesktopVerifiedCopy.IsPlainFile(manifestPath)) throw new IOException("程序包卸载清单不可用。");
        var manifestHash = DesktopVerifiedCopy.HashFile(manifestPath);
        using var stream = File.OpenRead(manifestPath);
        if (stream.Length > 512 * 1024) throw new IOException("程序包卸载清单超过容量。");
        var manifest = JsonSerializer.Deserialize<PortablePackageManifest>(stream, Json);
        if (manifest is not { Product: "SmartDesktop", Version: 1, Files.Length: > 0 and <= 4096 })
            throw new IOException("程序包卸载清单无效。");
        var files = new HashSet<string>(Paths);
        foreach (var item in manifest.Files)
        {
            if (item is null || !TryPath(root, item.Path, out var path) || Paths.Equals(path, manifestPath) ||
                item.Sha256 is not { Length: 64 } || !item.Sha256.All(char.IsAsciiHexDigit) || !files.Add(path))
                throw new IOException("程序包卸载清单含有无效或重复的路径。");
            DesktopVerifiedCopy.CheckDirectories(Path.GetDirectoryName(path)!);
            if (!DesktopVerifiedCopy.Matches(path, item.Sha256) || File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                throw new IOException($"程序包中的「{Path.GetFileName(path)}」已缺失或被修改。请使用完整试用包。");
        }
        if (new[] { ApplicationName, "hostfxr.dll", "coreclr.dll", "PresentationFramework.dll" }
            .Any(name => !files.Contains(Path.Combine(root, name))))
            throw new IOException("程序包卸载清单缺少必要文件。");
        files.Add(manifestPath);
        return new(local, manifestHash, files);
    }

    private static bool TryPath(string root, string? relative, out string path)
    {
        path = "";
        if (string.IsNullOrEmpty(relative) || relative.Length > 260 || relative.Contains('\\')) return false;
        var segments = relative.Split('/');
        if (segments.Any(part => part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.IndexOfAny(Path.GetInvalidFileNameChars()) != -1)) return false;
        path = Path.Combine(root, Path.Combine(segments));
        return true;
    }

    internal Process Launch(string receiptPath, Process application)
    {
        using var resource = typeof(PortableUninstall).Assembly.GetManifestResourceStream("SmartDesktop.App.UninstallPackage.ps1")
            ?? throw new IOException("找不到卸载程序。");
        using var reader = new StreamReader(resource);
        var script = reader.ReadToEnd();
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var windowsPowerShell = Path.Combine(system, "WindowsPowerShell", "v1.0");
        var start = new ProcessStartInfo(Path.Combine(windowsPowerShell, "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = system
        };
        start.Environment["PSModulePath"] = Path.Combine(windowsPowerShell, "Modules");
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-EncodedCommand");
        start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        start.Environment["SMARTDESKTOP_UNINSTALL_REQUEST"] = JsonSerializer.Serialize(new
        {
            executable = _executable, manifestHash = _manifestHash, receiptPath,
            processId = application.Id, processStarted = application.StartTime.ToUniversalTime().Ticks.ToString()
        }, Json);
        return Process.Start(start) ?? throw new IOException("卸载程序未能启动。");
    }
}
