using Microsoft.Win32;

namespace ClaudeKeyFix;

/// <summary>開機自動啟動:寫在目前使用者的 Run 登錄機碼</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "ClaudeKeyFix";
    public const string Arg = "--autostart";

    private static string ExePath => Environment.ProcessPath ?? "";

    public static bool IsOn
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunValue) is string;
        }
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(RunValue, $"\"{ExePath}\" {Arg}");
        else k.DeleteValue(RunValue, false);
    }

    /// <summary>
    /// 自動啟動指向的 exe 不存在了(例如 exe 被搬走)就改指向現在這一份;
    /// 也把舊版安裝腳本放在「啟動」資料夾的捷徑換成登錄檔。
    /// </summary>
    public static void Repair()
    {
        try
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ClaudeKeyFix.lnk");
            if (File.Exists(lnk))
            {
                File.Delete(lnk);
                Set(true);
                return;
            }
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            if (k?.GetValue(RunValue) is string cmd)
            {
                string c = cmd.Trim();
                string target = c.StartsWith('"') ? c.Split('"')[1] : c.Split(' ')[0];
                if (!File.Exists(target)) Set(true);
            }
        }
        catch
        {
            // 修不了也不影響主要功能
        }
    }
}
