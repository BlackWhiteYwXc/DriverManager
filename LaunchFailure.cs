using System.ComponentModel;
using System.IO;

namespace HardwareHub;

internal sealed class InvalidEntryException(string message) : Exception(message) { }

internal sealed record LaunchFailure(string Reason, string Advice)
{
    private const string CheckPath = "请点击“编辑入口”，将路径改为软件的主程序或有效的快捷方式。";

    internal static LaunchFailure FromException(Exception error)
    {
        return error switch
        {
            InvalidEntryException => new(error.Message, CheckPath),
            FileNotFoundException or DirectoryNotFoundException or Win32Exception { NativeErrorCode: 2 or 3 }
                => new("找不到启动文件或所在文件夹。", CheckPath),
            UnauthorizedAccessException or Win32Exception { NativeErrorCode: 5 or 740 }
                => new("Windows 拒绝了启动请求，当前权限不足。", "请确认当前账户有权运行此软件，或从开始菜单打开并完成权限确认。"),
            Win32Exception { NativeErrorCode: 1223 }
                => new("启动请求已被取消。", "如果 Windows 弹出权限确认窗口，请在确认程序来源后允许启动。"),
            Win32Exception { NativeErrorCode: 193 or 216 }
                => new("这个文件无法在当前 Windows 系统中运行。", "请检查入口是否指向正确的程序，并确认软件版本与你的系统兼容。"),
            Win32Exception { NativeErrorCode: 32 or 33 }
                => new("启动文件正被其他程序占用。", "请等待安装或更新完成，再重新尝试。"),
            Win32Exception { NativeErrorCode: 126 or 14001 }
                => new("Windows 无法加载软件所需的组件。", "请尝试从开始菜单打开该软件。如果仍然失败，请修复安装。"),
            Win32Exception w => new($"Windows 返回错误 {w.NativeErrorCode}。", w.Message),
            ArgumentException or NotSupportedException or PathTooLongException
                => new("启动路径格式无效或路径过长。", CheckPath),
            _ => new("启动过程中发生错误。", error.Message)
        };
    }
}

// One snapshot per attempt. The UI can report the last observed stage even
// when Windows is still handling a blocking shell request on the worker.
internal sealed class LaunchProgress
{
    internal const int TimeoutSeconds = 10;
    private volatile LaunchFailure timeout = new($"{TimeoutSeconds} 秒内未能完成入口检查。", "请确认安装目录或快捷方式可以访问。");
    internal LaunchFailure Timeout => timeout;

    internal void Starting() => timeout = new($"Windows 在 {TimeoutSeconds} 秒内未返回启动结果。",
        "请检查是否有待确认的权限窗口。启动请求可能仍在处理。");

    internal void Waiting(bool gHub) => timeout = new($"{TimeoutSeconds} 秒内未检测到软件窗口。",
        gHub ? "请检查系统托盘，或从开始菜单打开 G HUB。如果能正常打开，请确认入口指向 lghub.exe。"
             : "软件可能仍在加载或只显示在系统托盘。请先查看托盘，再检查启动入口。");

    internal void Exited(int code) => timeout = new(
        code == 0 ? "启动进程已退出，未检测到软件窗口。" : $"启动进程已退出，退出码为 0x{code:X8}。",
        "启动程序可能已将请求交给后台进程。请查看系统托盘，或从开始菜单直接打开该软件。");
}
