using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class PointerOverlay : NativeWindow, IDisposable {
    const int Size = 832, Margin = 16;
    static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    const uint SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    readonly Bitmap image = new Bitmap(Size, Size, PixelFormat.Format32bppPArgb);
    readonly IntPtr dc, dib, bits, old;
    bool shown;
    int anchorX = Margin, anchorY = Margin;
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
    public static bool ShouldFlip(int roomBefore, int roomAfter, int extent, int margin, bool enabled) {
        if (!enabled) return false;
        int required = extent + margin;
        if (roomAfter >= required) return false;
        return roomBefore >= required || roomBefore > roomAfter;
    }
    public void Render(Point p, double scale, byte opacity, double dpiScale, int style, Rectangle monitorBounds, bool edgeFlipEnabled) {
        double magnitude = scale * dpiScale;
        int extentX = (int)Math.Ceiling(25 * magnitude), extentY = (int)Math.Ceiling(32 * magnitude);
        bool flipX = ShouldFlip(p.X-monitorBounds.Left, monitorBounds.Right-p.X, extentX, Margin, edgeFlipEnabled);
        bool flipY = ShouldFlip(p.Y-monitorBounds.Top, monitorBounds.Bottom-p.Y, extentY, Margin, edgeFlipEnabled);
        int roomX = Math.Max(0, (flipX ? p.X-monitorBounds.Left : monitorBounds.Right-p.X) - Margin);
        int roomY = Math.Max(0, (flipY ? p.Y-monitorBounds.Top : monitorBounds.Bottom-p.Y) - Margin);
        double fit = edgeFlipEnabled ? Math.Min(1, Math.Min(roomX/(double)Math.Max(1, extentX), roomY/(double)Math.Max(1, extentY))) : 1;
        magnitude *= fit;
        if (magnitude <= 0) return;
        extentX = (int)Math.Ceiling(25 * magnitude);
        extentY = (int)Math.Ceiling(32 * magnitude);
        anchorX = Margin + (flipX ? extentX : 0);
        anchorY = Margin + (flipY ? extentY : 0);
        int renderWidth = extentX + Margin * 2, renderHeight = extentY + Margin * 2;
        var rect = new Rectangle(0, 0, renderWidth, renderHeight);
        using (var g = Graphics.FromImage(image)) {
            g.SetClip(rect);
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = (float)magnitude;
            using (var transform = new Matrix(flipX ? -s : s, 0, 0, flipY ? -s : s, anchorX, anchorY))
                g.Transform = transform;
            PointF[] outline = { new PointF(0,0), new PointF(0,24), new PointF(6,18), new PointF(10,26),
                new PointF(14,24), new PointF(10,16), new PointF(19,16) };
            if (style == 2) {
                float pulse = 7 + (float)(2 * Math.Sin(Environment.TickCount / 100.0));
                using (var ring = new Pen(Color.FromArgb(180, 0, 220, 255), 1.4f) { LineJoin = LineJoin.Round })
                    g.DrawEllipse(ring, 10 - pulse, 10 - pulse, pulse * 2, pulse * 2);
            }
            Color accent = style == 1 ? Color.FromArgb(0, 235, 255) : style == 2 ? Color.FromArgb(255, 78, 210) : Color.FromArgb(21, 213, 204);
            if (style == 1) {
                using (var glow = new Pen(Color.FromArgb(55, accent), 10f) { LineJoin = LineJoin.Round }) g.DrawPolygon(glow, outline);
                using (var glow = new Pen(Color.FromArgb(115, accent), 6f) { LineJoin = LineJoin.Round }) g.DrawPolygon(glow, outline);
            }
            using (var outer = new Pen(Color.FromArgb(225, accent), 4.5f) { LineJoin = LineJoin.Round })
            using (var inner = new Pen(Color.FromArgb(24, 31, 39), 1.8f) { LineJoin = LineJoin.Round }) {
                g.DrawPolygon(outer, outline);
                g.FillPolygon(Brushes.White, outline);
                g.DrawPolygon(inner, outline);
            }
        }
        var data = image.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try {
            int rowBytes = renderWidth * 4;
            for (int y=0; y<renderHeight; y++)
                CopyMemory(IntPtr.Add(bits, y*Size*4), IntPtr.Add(data.Scan0, y*data.Stride), (UIntPtr)rowBytes);
        }
        finally { image.UnlockBits(data); }
        var destination = new Point(p.X - anchorX, p.Y - anchorY);
        var origin = Point.Empty;
        var dimensions = new Size(renderWidth, renderHeight);
        var blend = new Blend { opacity = opacity, alpha = 1 };
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref destination, ref dimensions, dc, ref origin, 0, ref blend, 2)) {
            // Reassert topmost on every frame. MoveTo must never demote this window.
            SetWindowPos(Handle, HWND_TOPMOST, destination.X, destination.Y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            shown = true;
        }
    }
    public void MoveTo(Point p) {
        if (shown) SetWindowPos(Handle, HWND_TOPMOST, p.X - anchorX, p.Y - anchorY, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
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
