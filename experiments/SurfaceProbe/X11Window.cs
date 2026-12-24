using System.Runtime.InteropServices;

namespace ViewportForge.Experiments;

/// <summary>Single-thread-owned Linux x64 Xlib window for bounded presentation experiments.</summary>
/// <remarks>This is X11, including XWayland, rather than a native Wayland adapter.</remarks>
internal sealed partial class X11Window : IDisposable
{
    private nint display, window, colormap;
    private readonly nint protocols, deleteWindow;
    private int width, height;
    private bool closeRequested;

    /// <summary>Opens an independent display connection and creates one mapped window.</summary>
    internal X11Window(int width, int height, nint parent = 0)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Experimental Xlib ABI is qualified only for Linux x64.");
        ValidateSize(width, height);
        display = XOpenDisplay(0);
        if (display == 0) throw new InvalidOperationException("XOpenDisplay failed; verify DISPLAY and X server access.");
        try
        {
            var screen = XDefaultScreen(display);
            var root = XDefaultRootWindow(display);
            var visual = XDefaultVisual(display, screen);
            var depth = XDefaultDepth(display, screen);
            // An Avalonia parent can use a 32-bit ARGB visual. Inheriting it prevents opaque Vulkan
            // swapchain selection on the tested Dawn path; choose the screen's own default visual.
            colormap = XCreateColormap(display, root, visual, 0);
            if (colormap == 0) throw new InvalidOperationException("XCreateColormap returned no colormap.");
            var attributes = new WindowAttributes { Colormap = colormap, BorderPixel = 0 };
            window = XCreateWindow(display, parent == 0 ? root : parent,
                0, 0, (uint)width, (uint)height, 0, depth, 1, visual,
                (nuint)((1L << 3) | (1L << 13)), ref attributes);
            if (window == 0) throw new InvalidOperationException("XCreateWindow returned no window.");
            Console.WriteLine($"x11-window defaultDepth={depth} explicitVisual=True parent={parent}");
            this.width = width;
            this.height = height;
            // StructureNotifyMask | ButtonPressMask, as defined by X11/X.h.
            XSelectInput(display, window, (nint)((1L << 17) | (1L << 2) | (1L << 3) | (1L << 6)));
            protocols = XInternAtom(display, "WM_PROTOCOLS", 0);
            deleteWindow = XInternAtom(display, "WM_DELETE_WINDOW", 0);
            var protocol = deleteWindow;
            if (XSetWMProtocols(display, window, ref protocol, 1) == 0)
                throw new InvalidOperationException("XSetWMProtocols failed.");
            XStoreName(display, window, "ViewportForge - X11 feasibility");
            XMapWindow(display, window);
            XFlush(display);
        }
        catch { Dispose(); throw; }
    }

    /// <summary>Borrowed display connection; valid until disposal.</summary>
    internal nint Display => display;
    /// <summary>Borrowed XID; zero after observed external destruction or disposal.</summary>
    internal nint Handle => window;
    /// <summary>Optional wheel adapter, receiving +1 or -1 for X11 buttons 4 and 5.</summary>
    internal Action<int>? Wheel { get; set; }
    /// <summary>Pointer position and optional left-button state, dispatched at the managed pump boundary.</summary>
    internal Action<int, int, bool?>? Pointer { get; set; }

    /// <summary>Sends a synthetic X11 wheel button through the actual event queue for bounded smoke tests.</summary>
    internal void InjectWheel(int direction)
    {
        if (direction is not (1 or -1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!Pump()) throw new InvalidOperationException("Cannot inject input into a closed X11 window.");
        var e = new Event { Type = 4, Display = display, Window = window,
            Root = XDefaultRootWindow(display), Button = direction > 0 ? 4u : 5u };
        if (XSendEvent(display, window, 0, (nint)(1L << 2), ref e) == 0)
            throw new InvalidOperationException("XSendEvent failed.");
        XFlush(display);
    }

    /// <summary>Returns dimensions from creation and ConfigureNotify, without querying a destroyed XID.</summary>
    internal void GetSize(out int width, out int height) { width = this.width; height = this.height; }

    /// <summary>Requests a resize; the authoritative observed dimensions arrive through Pump.</summary>
    internal void Resize(int width, int height)
    {
        ValidateSize(width, height);
        if (!Pump()) return;
        XResizeWindow(display, window, (uint)width, (uint)height);
        XFlush(display);
    }

    /// <summary>Drains a bounded event burst and reports whether rendering should continue.</summary>
    internal bool Pump()
    {
        if (display == 0 || window == 0 || closeRequested) return false;
        // Bound work even if another client floods this display connection with events.
        for (var count = 0; count < 4096 && XPending(display) > 0; count++)
        {
            XNextEvent(display, out var e);
            if (e.Type == 17 && e.DestroyWindow == window)
            {
                window = 0;
                closeRequested = true;
                return false;
            }
            if (e.Window != window) continue;
            if (e.Type == 33 && e.MessageType == protocols && e.Format == 32 && e.Data0 == deleteWindow)
            {
                // Keep the XID alive until the caller releases its GPU surface before disposing this owner.
                closeRequested = true;
                return false;
            }
            if (e.Type == 22) { width = e.Width; height = e.Height; }
            if (e.Type == 4 && e.Button is 4 or 5) Wheel?.Invoke(e.Button == 4 ? 1 : -1);
            if (e.Type == 6) Pointer?.Invoke(e.X, e.Y, null);
            if (e.Type is 4 or 5 && e.Button == 1) Pointer?.Invoke(e.X, e.Y, e.Type == 4);
        }
        return !closeRequested;
    }

    /// <summary>Destroys the owned window and closes its connection; caller must first release GPU users.</summary>
    public void Dispose()
    {
        if (display == 0) return;
        // Observe already delivered DestroyNotify even when WM_DELETE has stopped rendering.
        // A hostile client must not keep shutdown alive by replenishing the event queue.
        var pending = Math.Min(XPending(display), 4096);
        for (var i = 0; i < pending; i++)
        {
            XNextEvent(display, out var e);
            if (e.Type == 17 && e.DestroyWindow == window) window = 0;
        }
        if (window != 0) XDestroyWindow(display, window);
        window = 0;
        if (colormap != 0) XFreeColormap(display, colormap);
        colormap = 0;
        XCloseDisplay(display);
        display = 0;
        closeRequested = true;
    }

    private static void ValidateSize(int width, int height)
    {
        if (width is < 1 or > 16384) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is < 1 or > 16384) throw new ArgumentOutOfRangeException(nameof(height));
    }

    // Verified by compiling sizeof/offsetof against Ubuntu libx11-dev 1.8.7 headers:
    // Linux LP64 XEvent is 24 longs (192 bytes). These offsets are not portable to 32-bit ABIs.
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    private struct Event
    {
        [FieldOffset(0)] internal int Type;
        [FieldOffset(24)] internal nint Display;
        [FieldOffset(32)] internal nint Window;
        [FieldOffset(40)] internal nint Root;
        [FieldOffset(40)] internal nint DestroyWindow;
        [FieldOffset(40)] internal nint MessageType;
        [FieldOffset(48)] internal int Format;
        [FieldOffset(56)] internal nint Data0;
        [FieldOffset(56)] internal int Width;
        [FieldOffset(60)] internal int Height;
        [FieldOffset(84)] internal uint Button;
        [FieldOffset(64)] internal int X;
        [FieldOffset(68)] internal int Y;
    }

    // Linux LP64 XSetWindowAttributes: sizeof=112, border_pixel=24, colormap=96.
    // Only fields selected by CWBorderPixel | CWColormap are read by XCreateWindow.
    [StructLayout(LayoutKind.Explicit, Size = 112)]
    private struct WindowAttributes
    {
        [FieldOffset(24)] internal nuint BorderPixel;
        [FieldOffset(96)] internal nint Colormap;
    }

    [LibraryImport("libX11.so.6")] private static partial nint XOpenDisplay(nint name);
    [LibraryImport("libX11.so.6")] private static partial nint XDefaultRootWindow(nint display);
    [LibraryImport("libX11.so.6")] private static partial int XDefaultScreen(nint display);
    [LibraryImport("libX11.so.6")] private static partial int XDefaultDepth(nint display, int screen);
    [LibraryImport("libX11.so.6")] private static partial nint XDefaultVisual(nint display, int screen);
    [LibraryImport("libX11.so.6")] private static partial nint XCreateColormap(nint display, nint window, nint visual, int allocation);
    [LibraryImport("libX11.so.6")] private static partial int XFreeColormap(nint display, nint colormap);
    [LibraryImport("libX11.so.6")] private static partial nint XCreateWindow(nint display, nint parent, int x, int y, uint width, uint height, uint borderWidth, int depth, uint windowClass, nint visual, nuint valueMask, ref WindowAttributes attributes);
    [LibraryImport("libX11.so.6")] private static partial int XSelectInput(nint display, nint window, nint eventMask);
    [LibraryImport("libX11.so.6", StringMarshalling = StringMarshalling.Utf8)] private static partial nint XInternAtom(nint display, string name, int onlyIfExists);
    [LibraryImport("libX11.so.6")] private static partial int XSetWMProtocols(nint display, nint window, ref nint protocols, int count);
    [LibraryImport("libX11.so.6", StringMarshalling = StringMarshalling.Utf8)] private static partial int XStoreName(nint display, nint window, string name);
    [LibraryImport("libX11.so.6")] private static partial int XMapWindow(nint display, nint window);
    [LibraryImport("libX11.so.6")] private static partial int XFlush(nint display);
    [LibraryImport("libX11.so.6")] private static partial int XPending(nint display);
    [LibraryImport("libX11.so.6")] private static partial int XNextEvent(nint display, out Event e);
    [LibraryImport("libX11.so.6")] private static partial int XSendEvent(nint display, nint window, int propagate, nint eventMask, ref Event e);
    [LibraryImport("libX11.so.6")] private static partial int XResizeWindow(nint display, nint window, uint width, uint height);
    [LibraryImport("libX11.so.6")] private static partial int XDestroyWindow(nint display, nint window);
    [LibraryImport("libX11.so.6")] private static partial int XCloseDisplay(nint display);
}
