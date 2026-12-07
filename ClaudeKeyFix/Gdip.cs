using System.Runtime.InteropServices;

namespace ClaudeKeyFix;

/// <summary>GDI+ 扁平 API:畫反鋸齒的圓角、圓形和文字,並保留透明度讓 Mica 透出來</summary>
internal static class Gdip
{
    private const string D = "gdiplus.dll";
    public const int PixelFormat32bppPARGB = 0xE200B;
    public const int UnitPixel = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct StartupInput
    {
        public uint Version;
        public IntPtr Callback;
        public int SuppressBackgroundThread, SuppressExternalCodecs;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF
    {
        public float X, Y, W, H;
        public RectF(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
    }

    [DllImport(D)] public static extern int GdiplusStartup(out IntPtr token, ref StartupInput input, IntPtr output);
    [DllImport(D)] public static extern int GdipCreateBitmapFromScan0(int w, int h, int stride, int format, IntPtr scan0, out IntPtr bmp);
    [DllImport(D)] public static extern int GdipGetImageGraphicsContext(IntPtr img, out IntPtr g);
    [DllImport(D)] public static extern int GdipDeleteGraphics(IntPtr g);
    [DllImport(D)] public static extern int GdipDisposeImage(IntPtr img);
    [DllImport(D)] public static extern int GdipSetSmoothingMode(IntPtr g, int mode);
    [DllImport(D)] public static extern int GdipSetPixelOffsetMode(IntPtr g, int mode);
    [DllImport(D)] public static extern int GdipSetTextRenderingHint(IntPtr g, int mode);
    [DllImport(D)] public static extern int GdipGraphicsClear(IntPtr g, uint color);
    [DllImport(D)] public static extern int GdipCreateSolidFill(uint color, out IntPtr brush);
    [DllImport(D)] public static extern int GdipDeleteBrush(IntPtr brush);
    [DllImport(D)] public static extern int GdipCreatePen1(uint color, float width, int unit, out IntPtr pen);
    [DllImport(D)] public static extern int GdipDeletePen(IntPtr pen);
    [DllImport(D)] public static extern int GdipCreatePath(int fillMode, out IntPtr path);
    [DllImport(D)] public static extern int GdipDeletePath(IntPtr path);
    [DllImport(D)] public static extern int GdipAddPathArc(IntPtr path, float x, float y, float w, float h, float start, float sweep);
    [DllImport(D)] public static extern int GdipClosePathFigure(IntPtr path);
    [DllImport(D)] public static extern int GdipFillPath(IntPtr g, IntPtr brush, IntPtr path);
    [DllImport(D)] public static extern int GdipDrawPath(IntPtr g, IntPtr pen, IntPtr path);
    [DllImport(D)] public static extern int GdipFillEllipse(IntPtr g, IntPtr brush, float x, float y, float w, float h);
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern int GdipCreateFontFamilyFromName(string name, IntPtr collection, out IntPtr family);
    [DllImport(D)] public static extern int GdipDeleteFontFamily(IntPtr family);
    [DllImport(D)] public static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, out IntPtr font);
    [DllImport(D)] public static extern int GdipDeleteFont(IntPtr font);
    [DllImport(D)] public static extern int GdipCreateStringFormat(int flags, ushort lang, out IntPtr format);
    [DllImport(D)] public static extern int GdipSetStringFormatAlign(IntPtr f, int align);
    [DllImport(D)] public static extern int GdipSetStringFormatLineAlign(IntPtr f, int align);
    [DllImport(D)] public static extern int GdipSetStringFormatTrimming(IntPtr f, int trimming);
    [DllImport(D)] public static extern int GdipDeleteStringFormat(IntPtr f);
    [DllImport(D, CharSet = CharSet.Unicode)]
    public static extern int GdipDrawString(IntPtr g, string text, int len, IntPtr font, ref RectF rect, IntPtr format, IntPtr brush);

    // ── 小工具 ──

    private static IntPtr RoundPath(float x, float y, float w, float h, float r)
    {
        GdipCreatePath(0, out IntPtr p);
        float d = r * 2;
        GdipAddPathArc(p, x, y, d, d, 180, 90);
        GdipAddPathArc(p, x + w - d, y, d, d, 270, 90);
        GdipAddPathArc(p, x + w - d, y + h - d, d, d, 0, 90);
        GdipAddPathArc(p, x, y + h - d, d, d, 90, 90);
        GdipClosePathFigure(p);
        return p;
    }

    public static void FillRound(IntPtr g, float x, float y, float w, float h, float r, uint color)
    {
        IntPtr p = RoundPath(x, y, w, h, r);
        GdipCreateSolidFill(color, out IntPtr b);
        GdipFillPath(g, b, p);
        GdipDeleteBrush(b);
        GdipDeletePath(p);
    }

    /// <summary>沿著矩形內側畫框線(線條完全落在矩形內)</summary>
    public static void StrokeRound(IntPtr g, float x, float y, float w, float h, float r, float width, uint color)
    {
        float i = width / 2;
        IntPtr p = RoundPath(x + i, y + i, w - width, h - width, Math.Max(0, r - i));
        GdipCreatePen1(color, width, UnitPixel, out IntPtr pen);
        GdipDrawPath(g, pen, p);
        GdipDeletePen(pen);
        GdipDeletePath(p);
    }

    public static void FillCircle(IntPtr g, float cx, float cy, float r, uint color)
    {
        GdipCreateSolidFill(color, out IntPtr b);
        GdipFillEllipse(g, b, cx - r, cy - r, r * 2, r * 2);
        GdipDeleteBrush(b);
    }

    /// <summary>單行文字;align 0 靠左、2 靠右,垂直置中</summary>
    public static void Text(IntPtr g, string s, IntPtr font, RectF rect, uint color, int align = 0)
    {
        GdipCreateStringFormat(0x1000 /* NoWrap */, 0, out IntPtr f);
        GdipSetStringFormatAlign(f, align);
        GdipSetStringFormatLineAlign(f, 1);
        GdipSetStringFormatTrimming(f, 3 /* EllipsisCharacter */);
        GdipCreateSolidFill(color, out IntPtr b);
        GdipDrawString(g, s, s.Length, font, ref rect, f, b);
        GdipDeleteBrush(b);
        GdipDeleteStringFormat(f);
    }
}
