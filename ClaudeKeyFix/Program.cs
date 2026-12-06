using static ClaudeKeyFix.Native;

namespace ClaudeKeyFix;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        int ti = Array.IndexOf(args, "--test-target");
        if (ti >= 0 && ti + 1 < args.Length) KeyHook.TestTarget = args[ti + 1];
        bool autoStarted = args.Contains(AutoStart.Arg);

        using var mutex = new Mutex(true, @"Local\ClaudeKeyFix", out bool first);
        if (!first)
        {
            // 已經在執行:手動開啟就把那一份的視窗叫出來;開機自動啟動的就安靜離開
            if (!autoStarted)
            {
                IntPtr other = FindWindowW(MainWindow.ClassName, null);
                if (other != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(other, out uint pid);
                    AllowSetForegroundWindow(pid);
                    PostMessageW(other, MainWindow.WM_APP_SHOW, IntPtr.Zero, IntPtr.Zero);
                }
            }
            return;
        }

        AutoStart.Repair();
        if (!KeyHook.Start())
            MessageBoxW(IntPtr.Zero, "無法安裝鍵盤掛鉤。", "ClaudeKeyFix", 0x10);

        // 開機自動啟動時只在背景作用,不顯示視窗
        MainWindow.Create(show: !autoStarted);
        MainWindow.RunLoop();
        KeyHook.Stop();
    }
}
