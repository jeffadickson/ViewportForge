using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;
namespace ViewportForge.Experiments;
/// <summary>Minimal Windows-only presentation spike. Native handles have one explicit owner.</summary>
internal static partial class NativeWindow
{
    /// <summary>Installs an owned HWND input adapter. Dispose before destroying its window.</summary>
    internal static WheelAdapter AttachWheel(nint window, Action<int> applyDirection, Action<uint, nuint, nint>? observer = null) => new(window, applyDirection, observer);
    internal sealed class WheelAdapter : IDisposable
    {
        private readonly nint window;
        private readonly WindowProcedure procedure;
        private nint previous;
        private GCHandle root;
        private ExceptionDispatchInfo? failure;
        internal void ThrowIfFaulted() => failure?.Throw();
        internal WheelAdapter(nint window, Action<int> applyDirection, Action<uint, nuint, nint>? observer)
        {
            this.window = window;
            procedure = (hwnd, message, wParam, lParam) =>
            {
                try { if (failure is null) observer?.Invoke(message, wParam, lParam); }
                catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
                if (message == 0x020A)
                {
                    // Reverse-P/Invoke must never propagate an exception into the OS message pump.
                    try { if (failure is null) applyDirection(Math.Sign(unchecked((short)((ulong)wParam >> 16)))); }
                    catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); }
                    return 0;
                }
                return CallWindowProcedure(previous, hwnd, message, wParam, lParam);
            };
            previous = SetWindowProcedure(window, -4, Marshal.GetFunctionPointerForDelegate(procedure));
            if (previous == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            root = GCHandle.Alloc(this);
        }
        public void Dispose()
        {
            if (previous == 0) return;
            if (IsWindow(window) && SetWindowProcedure(window, -4, previous) == 0)
            {
                // Ensure this callback cannot outlive its managed root if detaching failed.
                DestroyWindow(window);
                if (IsWindow(window)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not detach input callback or destroy its HWND");
            }
            previous = 0;
            if (root.IsAllocated) root.Free();
            GC.KeepAlive(procedure);
        }
    }
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] internal delegate nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam);
    [LibraryImport("user32", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] internal static partial nint SetWindowProcedure(nint window, int index, nint procedure);
    [LibraryImport("user32", EntryPoint = "CallWindowProcW")] internal static partial nint CallWindowProcedure(nint previous, nint window, uint message, nuint wParam, nint lParam);
    [LibraryImport("user32", EntryPoint = "SendMessageW")] internal static partial nint SendMessage(nint window, uint message, nuint wParam, nint lParam);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32")] internal static partial uint GetDpiForWindow(nint window);
    [LibraryImport("user32")] internal static partial nint SetCapture(nint window);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool ReleaseCapture();
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)] internal static partial nint GetModuleHandle(string? name);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] internal static partial nint CreateWindowEx(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool DestroyWindow(nint window);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetClientRect(nint window, out Rect rect);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool IsWindow(nint window);
    [LibraryImport("user32", EntryPoint = "PeekMessageW")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool PeekMessage(out Message message, nint window, uint min, uint max, uint remove);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool TranslateMessage(in Message message);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")] private static partial nint DispatchMessage(in Message message);
    [LibraryImport("user32")][return: MarshalAs(UnmanagedType.Bool)] internal static partial bool SetProcessDpiAwarenessContext(nint context);
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { internal nint Hwnd; internal uint Id; internal nuint WParam; internal nint LParam; internal uint Time; internal int X, Y; internal uint Private; }
    internal static nint Create(nint parent, int w, int h)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native presentation spike currently implements HWND only; offscreen WebGPU is portable.");
        var handle = CreateWindowEx(0, "STATIC", "ViewportForge - WebGPU feasibility", parent == 0 ? 0x10CF0000u : 0x50000000u, 0, 0, w, h, parent, 0, GetModuleHandle(null), 0);
        if (handle == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return handle;
    }
    internal static bool Pump()
    {
        while (PeekMessage(out var m, 0, 0, 0, 1)) { if (m.Id == 0x12) return false; TranslateMessage(m); DispatchMessage(m); }
        return true;
    }
}
