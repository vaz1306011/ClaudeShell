using System.Runtime.InteropServices;
using System.Text;
using static ClaudeKeyFix.Native;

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
internal static unsafe class KeyHook
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const int VK_Q = 0x51, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
    private const uint LLKHF_INJECTED = 0x10;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    /// <summary>標記自己送出的按鍵,避免再被自己攔下</summary>
    private static readonly IntPtr Marker = new(0x434C4B46); // "CLKF"

    private static IntPtr _hook;
    private static IntPtr _lastHwnd;
    private static bool _lastIsClaude;
    /// <summary>上一次按下的 Q 有沒有被換掉,放開時要跟著換</summary>
    private static bool _qReplaced;

    /// <summary>測試用:改成攔這個程式(例如 msedge.exe),且連模擬按鍵也處理</summary>
    public static string? TestTarget;

    public static bool IsOn => _hook != IntPtr.Zero;

    public static bool Start()
    {
        if (IsOn) return true;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, &Callback, GetModuleHandle(null), 0);
        return IsOn;
    }

    public static void Stop()
    {
        if (!IsOn) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    [UnmanagedCallersOnly]
    private static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = (KBDLLHOOKSTRUCT*)lParam;
            int msg = (int)wParam;
            bool up = msg is WM_KEYUP or WM_SYSKEYUP;
            bool candidate = k->vkCode == VK_Q
                && k->dwExtraInfo != Marker
                && ((k->flags & LLKHF_INJECTED) == 0 || TestTarget != null)
                && (msg is WM_KEYDOWN or WM_KEYUP or WM_SYSKEYDOWN or WM_SYSKEYUP);
            bool isCtrlQ = candidate
                && IsDown(VK_CONTROL) && !IsDown(VK_MENU) && !IsDown(VK_LWIN) && !IsDown(VK_RWIN)
                && ForegroundIsClaude();
            // 先放開 Ctrl 再放開 Q 時,放開的 Q 也要換,才會跟按下時成對
            bool replace = up ? candidate && (isCtrlQ || _qReplaced) : isCtrlQ;
            if (candidate) _qReplaced = !up && isCtrlQ;
            if (replace)
            {
                var input = new INPUT
                {
                    type = 1,
                    ki = new KEYBDINPUT { wVk = VK_Q, wScan = 0, dwFlags = up ? KEYEVENTF_KEYUP : 0, dwExtraInfo = Marker },
                };
                SendInput(1, &input, sizeof(INPUT));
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
        GetWindowThreadProcessId(hwnd, out uint pid);
        string? path = ProcessPath(pid);
        _lastIsClaude = path != null && (TestTarget != null
            ? path.EndsWith("\\" + TestTarget, StringComparison.OrdinalIgnoreCase)
            : path.Contains(@"\WindowsApps\Claude_", StringComparison.OrdinalIgnoreCase)
              && path.EndsWith(@"\claude.exe", StringComparison.OrdinalIgnoreCase));
        return _lastIsClaude;
    }

    /// <summary>拿不到路徑(權限或程序已結束)就回傳 null</summary>
    private static string? ProcessPath(uint pid)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int len = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref len) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }
}
