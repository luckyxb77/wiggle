using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class PointerOverlay : NativeWindow, IDisposable {
    const int Size = 224, Anchor = 16;
    readonly Bitmap image = new Bitmap(Size, Size, PixelFormat.Format32bppPArgb);
    readonly IntPtr dc, dib, bits, old;
    bool shown;
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public int size, width, height; public short planes, depth; public int compression, bytes, x, y, used, important; }
    [StructLayout(LayoutKind.Sequential, Pack=1)]
    struct Blend { public byte operation, flags, opacity, alpha; }
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr source);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header header, uint usage, out IntPtr pixels, IntPtr mapping, uint offset);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref Point destination, ref Size size, IntPtr source, ref Point origin, int color, ref Blend blend, int flags);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd, int command);
    public PointerOverlay() {
        // Topmost layered tool window. Mouse events pass through without activation.
        CreateHandle(new CreateParams {
            Caption = "Wiggle Overlay", Style = unchecked((int)0x80000000),
            ExStyle = 0x080800A8, Width = Size, Height = Size
        });
        dc = CreateCompatibleDC(IntPtr.Zero);
        var header = new Header { size = 40, width = Size, height = -Size, planes = 1, depth = 32 };
        dib = CreateDIBSection(dc, ref header, 0, out bits, IntPtr.Zero, 0);
        if (dc == IntPtr.Zero || dib == IntPtr.Zero) { Dispose(); throw new InvalidOperationException("Overlay surface unavailable."); }
        old = SelectObject(dc, dib);
    }
    public void Render(Point p, double scale, byte opacity, double dpiScale) {
        using (var g = Graphics.FromImage(image)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(Anchor, Anchor);
            float s = (float)(scale * dpiScale);
            g.ScaleTransform(s, s);
            PointF[] outline = { new PointF(0,0), new PointF(0,24), new PointF(6,18), new PointF(10,26),
                new PointF(14,24), new PointF(10,16), new PointF(19,16) };
            using (var outer = new Pen(Color.FromArgb(225, 21, 213, 204), 4.5f) { LineJoin = LineJoin.Round })
            using (var inner = new Pen(Color.FromArgb(24, 31, 39), 1.8f) { LineJoin = LineJoin.Round }) {
                g.DrawPolygon(outer, outline);
                g.FillPolygon(Brushes.White, outline);
                g.DrawPolygon(inner, outline);
            }
        }
        var rect = new Rectangle(0, 0, Size, Size);
        var data = image.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try { CopyMemory(bits, data.Scan0, (UIntPtr)(Size * Size * 4)); }
        finally { image.UnlockBits(data); }
        var destination = new Point(p.X - Anchor, p.Y - Anchor);
        var origin = Point.Empty;
        var dimensions = new Size(Size, Size);
        var blend = new Blend { opacity = opacity, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref destination, ref dimensions, dc, ref origin, 0, ref blend, 2) && !shown) {
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x53);
            shown = true;
        }
    }
    public void MoveTo(Point p) {
        if (shown) SetWindowPos(Handle, IntPtr.Zero, p.X - Anchor, p.Y - Anchor, 0, 0, 0x15);
    }
    [DllImport("kernel32", EntryPoint="RtlMoveMemory")]
    static extern void CopyMemory(IntPtr to, IntPtr from, UIntPtr bytes);
    public void Hide() { if (shown) { ShowWindow(Handle, 0); shown = false; } }
    public void Dispose() {
        DestroyHandle();
        if (old != IntPtr.Zero) SelectObject(dc, old);
        if (dib != IntPtr.Zero) DeleteObject(dib);
        if (dc != IntPtr.Zero) DeleteDC(dc);
        image.Dispose();
    }
}
