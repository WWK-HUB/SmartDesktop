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

/// <summary>
/// 会真实移动桌面图标的手动关卡（G2）。除了手动关卡开关，还必须显式设置
/// SMARTDESKTOP_G2_ALLOW_REAL_WRITE=1，且只能在已授权的独立测试账号或可回退 VM 里运行；
/// 日常桌面绝不应满足这个条件。
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ManualWindowsWriteFactAttribute : FactAttribute
{
    public const string RealWriteEnvironmentVariable = "SMARTDESKTOP_G2_ALLOW_REAL_WRITE";

    public ManualWindowsWriteFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(ManualWindowsGateFactAttribute.EnvironmentVariable) != "1")
        {
            Skip = $"手动 Windows 关卡：设置 {ManualWindowsGateFactAttribute.EnvironmentVariable}=1 后运行（默认 Skip）。";
            return;
        }

        if (Environment.GetEnvironmentVariable(RealWriteEnvironmentVariable) != "1")
        {
            Skip = $"G2 会真实移动桌面图标：必须同时设置 {RealWriteEnvironmentVariable}=1，" +
                   "且只能在授权的独立测试账号或可回退 VM 中运行。";
        }
    }
}
