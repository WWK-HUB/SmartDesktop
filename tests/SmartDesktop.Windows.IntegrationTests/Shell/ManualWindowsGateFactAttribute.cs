namespace SmartDesktop.Windows.IntegrationTests;

/// <summary>
/// 手动 Windows 关卡：默认 Skip（CI 与日常 dotnet test 不受影响），
/// 设 SMARTDESKTOP_WINDOWS_GATE=1 后由 IDE 或命令行显式运行。
/// 这样在 Visual Studio / VS Code 的测试资源管理器里不需要改代码就能跑真实关卡。
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ManualWindowsGateFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "SMARTDESKTOP_WINDOWS_GATE";

    public ManualWindowsGateFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(EnvironmentVariable) != "1")
        {
            Skip = $"手动 Windows 关卡：设置环境变量 {EnvironmentVariable}=1 后重新运行（默认 Skip，CI 不执行）。";
        }
    }
}
