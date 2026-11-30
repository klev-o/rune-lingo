using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RuneLingo.Companion;

internal sealed class LayeredOverlaySurface : IDisposable
{
    private Bitmap? bitmap;
    private nint deviceContext;
    private nint dib;
    private nint previousBitmap;

    public bool Present(nint window, Size size, int dpi, Color background, byte opacity, Action<Graphics> paint)
    {
        if (bitmap?.Size != size && !Resize(size))
            return false;

        if (bitmap!.HorizontalResolution != dpi || bitmap.VerticalResolution != dpi)
            bitmap.SetResolution(dpi, dpi);
        using (var graphics = Graphics.FromImage(bitmap!))
        {
            graphics.Clear(background);
            paint(graphics);
        }

        var nativeSize = new NativeSize(size.Width, size.Height);
        var source = new NativePoint(0, 0);
        var blend = new BlendFunction(0, 0, opacity, 1);
        const uint useAlpha = 2;
        return UpdateLayeredWindow(window, 0, 0, ref nativeSize, deviceContext, ref source, 0, ref blend, useAlpha);
    }

    private bool Resize(Size size)
    {
        Dispose();
        deviceContext = CreateCompatibleDC(0);
        if (deviceContext == 0)
            return false;

        var info = new BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            Width = size.Width,
            Height = -size.Height,
            Planes = 1,
            BitCount = 32
        };
        dib = CreateDIBSection(deviceContext, ref info, 0, out var pixels, 0, 0);
        if (dib == 0)
        {
            Dispose();
            return false;
        }
        previousBitmap = SelectObject(deviceContext, dib);
        if (previousBitmap == 0 || previousBitmap == -1)
        {
            Dispose();
            return false;
        }
        bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, pixels);
        return true;
    }

    public void Dispose()
    {
        bitmap?.Dispose();
        bitmap = null;
        if (previousBitmap != 0 && previousBitmap != -1)
            SelectObject(deviceContext, previousBitmap);
        if (dib != 0)
            DeleteObject(dib);
        if (deviceContext != 0)
            DeleteDC(deviceContext);
        previousBitmap = dib = deviceContext = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeSize(int Width, int Height);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativePoint(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct BlendFunction(byte Operation, byte Flags, byte Opacity, byte AlphaFormat);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint ImageSize;
        public int XPixelsPerMeter;
        public int YPixelsPerMeter;
        public uint ColorsUsed;
        public uint ColorsImportant;
    }

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern nint CreateCompatibleDC(nint deviceContext);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern nint CreateDIBSection(nint deviceContext, ref BitmapInfoHeader info,
        uint colorUse, out nint pixels, nint section, uint offset);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    private static extern nint SelectObject(nint deviceContext, nint handle);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint deviceContext);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(nint window, nint destination, nint position,
        ref NativeSize size, nint sourceContext, ref NativePoint source, uint colorKey,
        ref BlendFunction blend, uint flags);
}
