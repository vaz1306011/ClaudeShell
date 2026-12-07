using Microsoft.Win32;
using System.Runtime.InteropServices;
using static ClaudeKeyFix.Gdip;
using static ClaudeKeyFix.Native;

namespace ClaudeKeyFix;

/// <summary>
/// Win11 設定頁風格的小視窗:Mica 背景、跟著系統深淺色,兩張卡片各一個切換開關
/// (「啟用」和「開機時自動啟動」),開關顏色用系統強調色。
/// 關閉視窗時,工具開著就留在背景繼續作用;工具關著就整個結束。
/// </summary>
internal static unsafe class MainWindow
{
    public const string ClassName = "ClaudeKeyFixWindow";
    /// <summary>再開一次 exe 時,請已在執行的那份把視窗叫出來</summary>
    public const uint WM_APP_SHOW = 0x8001;

    private const uint WindowStyle = 0x00C00000 | 0x00080000 | 0x00020000; // CAPTION | SYSMENU | MINIMIZEBOX
    private const uint WM_DESTROY = 0x2, WM_PAINT = 0xF, WM_CLOSE = 0x10, WM_ERASEBKGND = 0x14, WM_SETTINGCHANGE = 0x1A;
    private const uint WM_KEYDOWN = 0x100, WM_TIMER = 0x113, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202;
    private const uint WM_MOUSELEAVE = 0x2A3, WM_DPICHANGED = 0x2E0, WM_DWMCOLORIZATIONCOLORCHANGED = 0x320;

    // 96 DPI 下的版面(依 Win11 設定頁的卡片尺寸)
    private const int ClientW = 460, Pad = 16, CardH = 68, Gap = 4;
    private const int ClientH = Pad * 2 + CardH * 2 + Gap;

    private static readonly string[] Titles = { "啟用", "開機時自動啟動" };
    private static readonly string[] Subtitles = { "Claude 在前景時，Ctrl+Q 交給輸入法換候選字", "登入 Windows 後在背景執行" };

    private static IntPtr _hwnd;
    private static readonly bool[] On = new bool[2];
    private static readonly float[] Knob = new float[2]; // 圓鈕位置:0 = 關,1 = 開
    private static int _hover = -1, _pressed = -1, _focus;
    private static bool _showFocus;
    /// <summary>Win11 22H2 起才有 Mica,更舊的系統用純色底</summary>
    private static readonly bool Mica = Environment.OSVersion.Version.Build >= 22621;

    private struct Theme
    {
        public uint Bg, Card, CardHover, CardPressed, CardStroke, Text1, Text2;
        public uint Accent, OnAccent, OffFill, OffFillHover, OffStroke, OffKnob;
    }
    private static Theme T;

    public static IntPtr Handle => _hwnd;

    public static void Create(bool show)
    {
        var si = new StartupInput { Version = 1 };
        GdiplusStartup(out _, ref si, IntPtr.Zero);

        IntPtr inst = GetModuleHandle(null);
        fixed (char* cls = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = inst,
                hCursor = LoadCursorW(IntPtr.Zero, 32512 /* IDC_ARROW */),
                lpszClassName = cls,
                hIcon = AppIcon(large: true),
                hIconSm = AppIcon(large: false),
            };
            RegisterClassExW(&wc);
        }

        _hwnd = CreateWindowExW(0, ClassName, "ClaudeKeyFix", WindowStyle,
            unchecked((int)0x80000000) /* CW_USEDEFAULT */, 0, 400, 200, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);

        if (Mica)
        {
            var m = new MARGINS { left = -1, right = -1, top = -1, bottom = -1 };
            DwmExtendFrameIntoClientArea(_hwnd, ref m);
            int backdrop = 2; // DWMSBT_MAINWINDOW = Mica
            DwmSetWindowAttribute(_hwnd, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, ref backdrop, 4);
        }
        LoadTheme();
        Resize(GetDpiForWindow(_hwnd), null);
        if (show) Show();
    }

    /// <summary>exe 裡的圖示(.NET 把 ApplicationIcon 放在資源 32512),依 DPI 取合適尺寸</summary>
    private static IntPtr AppIcon(bool large)
    {
        LoadIconMetric(GetModuleHandle(null), 32512, large ? 1 : 0, out IntPtr icon);
        return icon;
    }

    public static void Show()
    {
        Refresh();
        ShowWindow(_hwnd, 9 /* SW_RESTORE */);
        ShowWindow(_hwnd, 5 /* SW_SHOW */);
        SetForegroundWindow(_hwnd);
    }

    /// <summary>重新讀取實際狀態,圓鈕直接放到定位</summary>
    private static void Refresh()
    {
        On[0] = KeyHook.IsOn;
        On[1] = AutoStart.IsOn;
        for (int i = 0; i < 2; i++) Knob[i] = On[i] ? 1 : 0;
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    private static void Toggle(int i)
    {
        if (i == 0)
        {
            if (KeyHook.IsOn) KeyHook.Stop();
            else if (!KeyHook.Start()) MessageBoxW(_hwnd, "無法安裝鍵盤掛鉤。", "ClaudeKeyFix", 0x10);
            On[0] = KeyHook.IsOn;
        }
        else
        {
            try { AutoStart.Set(!AutoStart.IsOn); }
            catch (Exception e) { MessageBoxW(_hwnd, "無法變更開機自動啟動:" + e.Message, "ClaudeKeyFix", 0x10); }
            On[1] = AutoStart.IsOn;
        }
        SetTimer(_hwnd, 1, 15, IntPtr.Zero); // 圓鈕滑動動畫
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    // ── 主題 ──

    private static void LoadTheme()
    {
        bool dark = false;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            dark = k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { }

        // 開關的強調色:淺色用 AccentDark1,深色用 AccentLight2(和 WinUI 一樣)
        uint accent = dark ? 0xFF60CDFF : 0xFF005FB8;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            if (k?.GetValue("AccentPalette") is byte[] p && p.Length >= 32)
            {
                int i = (dark ? 1 : 4) * 4;
                accent = 0xFF000000u | (uint)p[i] << 16 | (uint)p[i + 1] << 8 | p[i + 2];
            }
        }
        catch { }

        T = dark
            ? new Theme
            {
                Bg = 0xFF202020, Card = 0x0DFFFFFF, CardHover = 0x15FFFFFF, CardPressed = 0x08FFFFFF, CardStroke = 0x19000000,
                Text1 = 0xFFFFFFFF, Text2 = 0xC5FFFFFF,
                Accent = accent, OnAccent = 0xFF000000, OffFill = 0x19000000, OffFillHover = 0x0BFFFFFF,
                OffStroke = 0x8BFFFFFF, OffKnob = 0xC5FFFFFF,
            }
            : new Theme
            {
                Bg = 0xFFF3F3F3, Card = 0xB3FFFFFF, CardHover = 0x80F9F9F9, CardPressed = 0x4DF9F9F9, CardStroke = 0x0F000000,
                Text1 = 0xE4000000, Text2 = 0x9E000000,
                Accent = accent, OnAccent = 0xFFFFFFFF, OffFill = 0x06000000, OffFillHover = 0x0F000000,
                OffStroke = 0x72000000, OffKnob = 0x9E000000,
            };

        int d = dark ? 1 : 0;
        DwmSetWindowAttribute(_hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref d, 4);
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    // ── 版面 ──

    private static void Resize(uint dpi, RECT* suggested)
    {
        var r = new RECT { right = S(ClientW, dpi), bottom = S(ClientH, dpi) };
        AdjustWindowRectExForDpi(ref r, WindowStyle, false, 0, dpi);
        if (suggested != null)
            SetWindowPos(_hwnd, IntPtr.Zero, suggested->left, suggested->top, r.right - r.left, r.bottom - r.top, 0x14 /* NOZORDER|NOACTIVATE */);
        else
            SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, r.right - r.left, r.bottom - r.top, 0x16 /* NOMOVE|NOZORDER|NOACTIVATE */);
        InvalidateRect(_hwnd, IntPtr.Zero, false);
    }

    private static int S(int v, uint dpi) => (int)Math.Round(v * dpi / 96.0);

    private static RectF CardRect(int i, float s, float w) =>
        new(MathF.Round(Pad * s), MathF.Round((Pad + i * (CardH + Gap)) * s), MathF.Round(w - Pad * 2 * s), MathF.Round(CardH * s));

    private static int HitTest(int x, int y)
    {
        GetClientRect(_hwnd, out RECT rc);
        float s = GetDpiForWindow(_hwnd) / 96f;
        for (int i = 0; i < 2; i++)
        {
            var c = CardRect(i, s, rc.right);
            if (x >= c.X && x < c.X + c.W && y >= c.Y && y < c.Y + c.H) return i;
        }
        return -1;
    }

    // ── 繪製 ──

    private static void Paint(IntPtr hdc)
    {
        GetClientRect(_hwnd, out RECT rc);
        int w = rc.right, h = rc.bottom;
        if (w <= 0 || h <= 0) return;
        float s = GetDpiForWindow(_hwnd) / 96f;

        // 畫在 32 位元 DIB 上再整張貼上去,透明的地方就會透出 Mica
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr dib = CreateDIBSection(hdc, &bi, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (dib == IntPtr.Zero) return;
        IntPtr mem = CreateCompatibleDC(hdc);
        IntPtr old = SelectObject(mem, dib);

        GdipCreateBitmapFromScan0(w, h, w * 4, PixelFormat32bppPARGB, bits, out IntPtr bmp);
        GdipGetImageGraphicsContext(bmp, out IntPtr g);
        GdipSetSmoothingMode(g, 4 /* AntiAlias */);
        GdipSetPixelOffsetMode(g, 4 /* Half */);
        GdipSetTextRenderingHint(g, 4 /* AntiAlias,透明底上不能用 ClearType */);
        GdipGraphicsClear(g, Mica ? 0 : T.Bg);

        // 繁中 Windows 介面字型(拉丁字母部分和 Segoe UI 同款)
        if (GdipCreateFontFamilyFromName("Microsoft JhengHei UI", IntPtr.Zero, out IntPtr fam) != 0)
            GdipCreateFontFamilyFromName("Segoe UI", IntPtr.Zero, out fam);
        GdipCreateFont(fam, 14 * s, 0, UnitPixel, out IntPtr body);
        GdipCreateFont(fam, 12 * s, 0, UnitPixel, out IntPtr caption);

        for (int i = 0; i < 2; i++) DrawCard(g, i, s, w, body, caption);

        GdipDeleteFont(caption);
        GdipDeleteFont(body);
        GdipDeleteFontFamily(fam);
        GdipDeleteGraphics(g);
        GdipDisposeImage(bmp);

        BitBlt(hdc, 0, 0, w, h, mem, 0, 0, 0x00CC0020 /* SRCCOPY */);
        SelectObject(mem, old);
        DeleteDC(mem);
        DeleteObject(dib);
    }

    private static void DrawCard(IntPtr g, int i, float s, int w, IntPtr body, IntPtr caption)
    {
        var c = CardRect(i, s, w);
        bool hover = _hover == i, pressed = hover && _pressed == i;
        float r = 4 * s;

        FillRound(g, c.X, c.Y, c.W, c.H, r, pressed ? T.CardPressed : hover ? T.CardHover : T.Card);
        StrokeRound(g, c.X, c.Y, c.W, c.H, r, MathF.Max(1, MathF.Round(s)), T.CardStroke);
        if (_showFocus && _focus == i)
        {
            float f = 2 * s;
            StrokeRound(g, c.X - f, c.Y - f, c.W + f * 2, c.H + f * 2, r + f, f, T.Text1);
        }

        // 開關:40×20,靠右
        float tw = 40 * s, th = 20 * s, tx = c.X + c.W - 16 * s - tw, ty = MathF.Round(c.Y + (c.H - th) / 2);
        bool on = On[i];
        if (on)
        {
            FillRound(g, tx, ty, tw, th, th / 2, hover ? (T.Accent & 0x00FFFFFF) | 0xE6000000 : T.Accent);
        }
        else
        {
            FillRound(g, tx, ty, tw, th, th / 2, hover ? T.OffFillHover : T.OffFill);
            StrokeRound(g, tx, ty, tw, th, th / 2, MathF.Max(1, MathF.Round(s)), T.OffStroke);
        }
        float kr = (pressed ? 7.5f : hover ? 7 : 6) * s;
        FillCircle(g, tx + th / 2 + Knob[i] * (tw - th), ty + th / 2, kr, on ? T.OnAccent : T.OffKnob);

        // 開關左邊的「開啟/關閉」
        float labelW = 60 * s;
        Text(g, on ? "開啟" : "關閉", body, new RectF(tx - 12 * s - labelW, c.Y, labelW, c.H), T.Text1, 2);

        // 標題和說明
        float textX = c.X + 16 * s, textW = tx - 12 * s - labelW - textX;
        Text(g, Titles[i], body, new RectF(textX, c.Y + 13 * s, textW, 22 * s), T.Text1);
        Text(g, Subtitles[i], caption, new RectF(textX, c.Y + 35 * s, textW, 20 * s), T.Text2);
    }

    // ── 訊息 ──

    [UnmanagedCallersOnly]
    private static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case WM_PAINT:
                IntPtr hdc = BeginPaint(hwnd, out PAINTSTRUCT ps);
                Paint(hdc);
                EndPaint(hwnd, ref ps);
                return 0;

            case WM_ERASEBKGND:
                return 1;

            case WM_MOUSEMOVE:
            {
                int hit = HitTest((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
                if (hit != _hover)
                {
                    _hover = hit;
                    InvalidateRect(hwnd, IntPtr.Zero, false);
                }
                var t = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = 2 /* TME_LEAVE */, hwndTrack = hwnd };
                TrackMouseEvent(ref t);
                return 0;
            }

            case WM_MOUSELEAVE:
                _hover = -1;
                InvalidateRect(hwnd, IntPtr.Zero, false);
                return 0;

            case WM_LBUTTONDOWN:
                _pressed = HitTest((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
                _showFocus = false;
                if (_pressed >= 0) _focus = _pressed;
                SetCapture(hwnd);
                InvalidateRect(hwnd, IntPtr.Zero, false);
                return 0;

            case WM_LBUTTONUP:
            {
                ReleaseCapture();
                int hit = HitTest((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
                int was = _pressed;
                _pressed = -1;
                if (hit >= 0 && hit == was) Toggle(hit);
                else InvalidateRect(hwnd, IntPtr.Zero, false);
                return 0;
            }

            case WM_KEYDOWN:
                switch ((int)w)
                {
                    case 0x09: case 0x26: case 0x28: // Tab、上、下:兩個開關間切換
                        if (_showFocus) _focus ^= 1;
                        _showFocus = true;
                        InvalidateRect(hwnd, IntPtr.Zero, false);
                        return 0;
                    case 0x20: case 0x0D: // 空白鍵、Enter
                        _showFocus = true;
                        Toggle(_focus);
                        return 0;
                    case 0x1B: // Esc
                        PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                        return 0;
                }
                break;

            case WM_TIMER:
            {
                bool moving = false;
                for (int i = 0; i < 2; i++)
                {
                    float target = On[i] ? 1 : 0;
                    if (Knob[i] == target) continue;
                    Knob[i] = Knob[i] < target ? MathF.Min(target, Knob[i] + 0.2f) : MathF.Max(target, Knob[i] - 0.2f);
                    moving = true;
                }
                if (!moving) KillTimer(hwnd, 1);
                InvalidateRect(hwnd, IntPtr.Zero, false);
                return 0;
            }

            case WM_SETTINGCHANGE:
            case WM_DWMCOLORIZATIONCOLORCHANGED:
                LoadTheme(); // 切換深淺色或強調色時跟著變
                break;

            case WM_DPICHANGED:
                Resize((uint)(w & 0xFFFF), (RECT*)l);
                return 0;

            case WM_APP_SHOW:
                Show();
                return 0;

            case WM_CLOSE:
                // 工具開著:藏起來繼續作用;關著:整個結束
                if (KeyHook.IsOn) ShowWindow(hwnd, 0 /* SW_HIDE */);
                else DestroyWindow(hwnd);
                return 0;

            case WM_DESTROY:
                PostQuitMessage(0);
                return 0;
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    public static void RunLoop()
    {
        while (GetMessageW(out MSG m, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref m);
            DispatchMessageW(ref m);
        }
    }
}
