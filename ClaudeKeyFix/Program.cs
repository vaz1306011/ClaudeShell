using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ClaudeKeyFix;

/// <summary>
/// 讓 Claude 桌面 app 不再搶走輸入法的 Ctrl+Q。
///
/// Claude 的「切換最近項目」判斷 Ctrl+Q 時,e.key 不是字母就改看 e.code === "KeyQ"。
/// 輸入法組字中按 Ctrl+Q,e.key 是 "Process",但 e.code 仍是由掃描碼算出的 "KeyQ",
/// 所以輸入法換候選字的同時,Claude 也會打開切換器搶走焦點。
///
/// 這裡只在 Claude 視窗在前景時,攔下實體的 Q 鍵,改送一個掃描碼為 0 的 Q:
/// 輸入法看的是虛擬鍵,照樣收到 Q;Chromium 算不出 e.code,切換器的條件就不成立。
/// 不修改 Claude、不注入,其他 app 完全不受影響。
/// </summary>
internal static class Program
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const int VK_Q = 0x51, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const uint LLKHF_INJECTED = 0x10;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    /// <summary>標記自己送出的按鍵,避免再被自己攔下</summary>
    private static readonly IntPtr Marker = new(0x434C4B46); // "CLKF"

    private static IntPtr _hook;
    private static readonly LowLevelKeyboardProc Proc = HookCallback; // 保持參考,避免被 GC
    private static IntPtr _lastHwnd;
    private static bool _lastIsClaude;
    private static bool _enabled = true;
    /// <summary>測試用:--test-target 名稱.exe 改成攔那個程式,且連模擬按鍵也處理</summary>
    private static string? _testTarget;

    [STAThread]
    private static void Main(string[] args)
    {
        int ti = Array.IndexOf(args, "--test-target");
        if (ti >= 0 && ti + 1 < args.Length) _testTarget = args[ti + 1];

        using var mutex = new Mutex(true, @"Local\ClaudeKeyFix", out bool first);
        if (!first) return;

        ApplicationConfiguration.Initialize();
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, Proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            MessageBox.Show("無法安裝鍵盤掛鉤。", "ClaudeKeyFix", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        using var tray = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "ClaudeKeyFix:Claude 的 Ctrl+Q 交給輸入法",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip(),
        };
        var toggle = new ToolStripMenuItem("啟用") { Checked = true, CheckOnClick = true };
        toggle.CheckedChanged += (_, _) => _enabled = toggle.Checked;
        tray.ContextMenuStrip.Items.Add(toggle);
        tray.ContextMenuStrip.Items.Add("結束", null, (_, _) => Application.Exit());

        Application.Run();
        UnhookWindowsHookEx(_hook);
    }

    private static unsafe IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _enabled)
        {
            var k = (KBDLLHOOKSTRUCT*)lParam;
            int msg = (int)wParam;
            if (k->vkCode == VK_Q
                && k->dwExtraInfo != Marker
                && ((k->flags & LLKHF_INJECTED) == 0 || _testTarget != null)
                && (msg is WM_KEYDOWN or WM_KEYUP or WM_SYSKEYDOWN or WM_SYSKEYUP)
                && IsDown(VK_CONTROL) && !IsDown(VK_MENU) && !IsDown(VK_LWIN) && !IsDown(VK_RWIN)
                && ForegroundIsClaude())
            {
                bool up = msg is WM_KEYUP or WM_SYSKEYUP;
                var input = new INPUT
                {
                    type = 1,
                    ki = new KEYBDINPUT { wVk = VK_Q, wScan = 0, dwFlags = up ? KEYEVENTF_KEYUP : 0, dwExtraInfo = Marker },
                };
                SendInput(1, ref input, Marshal.SizeOf<INPUT>());
                return 1; // 吃掉原本帶掃描碼的按鍵
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary>只認 WindowsApps 裡的 Claude 桌面 app(Claude Code CLI 也叫 claude.exe,但不在這裡)</summary>
    private static bool ForegroundIsClaude()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == _lastHwnd) return _lastIsClaude;
        _lastHwnd = hwnd;
        _lastIsClaude = false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            string? path = p.MainModule?.FileName;
            if (_testTarget != null)
                _lastIsClaude = path != null && path.EndsWith("\\" + _testTarget, StringComparison.OrdinalIgnoreCase);
            else _lastIsClaude = path != null
                && path.Contains(@"\WindowsApps\Claude_", StringComparison.OrdinalIgnoreCase)
                && path.EndsWith(@"\claude.exe", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // 拿不到路徑(權限或程序已結束)就當成不是
        }
        return _lastIsClaude;
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode, scanCode, flags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern uint SendInput(uint n, ref INPUT input, int size);
}
