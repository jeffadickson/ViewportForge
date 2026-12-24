using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using ViewportForge.Core;
using ViewportForge.Interaction;
using ViewportForge.Rendering;
using ViewportForge.Text;
using ViewportForge.WebGPU;
namespace ViewportForge.Avalonia;
/// <summary>Windows native-child GPU viewport. The creating UI thread owns controller and backend.</summary>
public sealed partial class WebGpuViewportHost : NativeControlHost, IDisposable
{
    private readonly Primitive[] primitives=new Primitive[32768];
    private readonly GlyphQuad[] glyphs=new GlyphQuad[4096];
    private readonly DrawRange[] ranges=new DrawRange[2];
    private WebGpuBackend? backend;
    private SkiaTextFrame? text;
    private nint window;
    private bool disposed, failed, scheduled, hasFrame, textDirty=true;
    private ulong publishedRevision;
    private NativeInput? input;
    private int generation;
    private Action<TimeSpan>? frameCallback;
    private sealed class ProgressState { internal bool Posted; }
    private ProgressState progress = new();
    private TimeSpan lastProgress;
    /// <summary>Creates a Windows GPU host over a caller-owned controller.</summary>
    public WebGpuViewportHost(IViewportFrameSource controller){ArgumentNullException.ThrowIfNull(controller);Source=controller;Focusable=true;}
    /// <summary>Preserves the rectangle-controller constructor for existing clients.</summary>
    public WebGpuViewportHost(ViewportController controller):this((IViewportFrameSource)controller){}
    /// <summary>Shared typed scene command controller.</summary>
    public IViewportFrameSource Source {get;}
    /// <summary>Rectangle controller for existing clients. Other domains use Source.</summary>
    public ViewportController Controller=>Source as ViewportController??throw new InvalidOperationException("Use Source for a non-rectangle viewport.");
    /// <summary>Owned GPU backend, available while the native child exists.</summary>
    public WebGpuBackend? Backend=>backend;
    /// <summary>Last managed/native-boundary failure diagnostic.</summary>
    public string? LastFailure {get;private set;}
    /// <summary>Most recent frame status; Busy and Suspended are retryable.</summary>
    public RenderStatus LastStatus {get;private set;}=RenderStatus.Suspended;
    /// <summary>Accepted command/frame notification on the UI thread.</summary>
    public event EventHandler? StateChanged;
    /// <summary>Retains immutable annotation data; callers keep their own wrapper.</summary>
    public void SetTextFrame(SkiaTextFrame? frame){Dispatcher.UIThread.VerifyAccess();ObjectDisposedException.ThrowIf(disposed,this);var next=frame?.Retain();text?.Dispose();text=next;textDirty=true;Schedule();}
    /// <summary>Runs the same command handler used by native input and automation.</summary>
    public ViewportOutcome Execute(ViewportCommand command){Dispatcher.UIThread.VerifyAccess();ObjectDisposedException.ThrowIf(disposed,this);var result=Source.Execute(command);if(result==ViewportOutcome.Success){Schedule();StateChanged?.Invoke(this,EventArgs.Empty);PostNavigation(command.Action);}return result;}
    /// <inheritdoc/>
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Native GPU presentation currently supports Windows HWND; use EngineeringViewport elsewhere.");
        // WS_CHILD | WS_VISIBLE | SS_NOTIFY. Without SS_NOTIFY the STATIC
        // control is transparent to hit testing and the input subclass misses clicks.
        window=CreateWindowEx(0,"STATIC","ViewportForge GPU",0x50000100,0,0,1,1,parent.Handle,0,GetModuleHandle(null),0);
        if(window==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try {backend=new WebGpuBackend(0,0,32768);LastStatus=backend.ConfigureSurface(window,LowLatencyNavigation && Environment.GetEnvironmentVariable("VIEWPORTFORGE_FIFO")!="1");if(LastStatus!=RenderStatus.Success)throw new InvalidOperationException(backend.LastFailure??"Surface configuration failed");input=new NativeInput(this,window);int attachment=++generation;progress=new();frameCallback=t=>{if(attachment==generation)Frame(t);};Schedule();return new PlatformHandle(window,"HWND");}
        catch {backend?.Dispose();backend=null;DestroyWindow(window);window=0;throw;}
    }
    /// <inheritdoc/>
    protected override void DestroyNativeControlCore(IPlatformHandle control){generation++;ResetNavigation();frameCallback=null;scheduled=false;input?.Dispose();input=null;backend?.Dispose();backend=null;hasFrame=false;if(window!=0){DestroyWindow(window);window=0;}}
    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e){base.OnAttachedToVisualTree(e);Schedule();}
    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change){base.OnPropertyChanged(change);if(change.Property==BoundsProperty)Schedule();}
    private void Schedule(){if(disposed || failed || window==0 || scheduled)return;var top=TopLevel.GetTopLevel(this);if(top==null)return;scheduled=true;if(frameCallback is {} callback)top.RequestAnimationFrame(callback);else scheduled=false;}
    private void Frame(TimeSpan timestamp,bool urgent=false)
    {
        // A posted navigation does not consume the animation callback.
        if(!urgent) scheduled=false;
        if(disposed || failed || backend==null || window==0)return;
        try {
            if(input?.Failure is {} failure)throw new InvalidOperationException("Native input failed",failure);
            LastStatus=backend.Poll();if(LastStatus!=RenderStatus.Success){PostProgress();return;}
            if(Responsive)
            {
                LastStatus=backend.PollPresentation();
                if(LastStatus!=RenderStatus.Success){PostProgress();return;}
                // Leave a slot free. Dirty revisions survive backpressure.
                if(backend.PresentationStatistics.InFlight>=2){LastStatus=RenderStatus.Busy;Schedule();return;}
            }
            if(!GetClientRect(window,out var rect))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            int width=Math.Clamp(rect.Right,0,8192),height=Math.Clamp(rect.Bottom,0,8192);
            LastStatus=backend.TryResize(width,height);if(LastStatus is RenderStatus.Busy){Schedule();return;}if(LastStatus!=RenderStatus.Success){PostProgress();return;}
            var beforeResize=Source.Revision; var resize=Source.Execute(new(ViewportAction.Resize,new(width,height)));
            if(resize!=ViewportOutcome.Success){LastStatus=RenderStatus.InvalidInput;LastFailure="Controller rejected physical resize; no frame was published.";PostProgress();return;}
            if(beforeResize!=Source.Revision)PostProgress();
            if(width==0 || height==0){LastStatus=RenderStatus.Suspended;Schedule();return;}
            if(!hasFrame || publishedRevision!=Source.Revision || textDirty){
                if(!Source.TryWritePrimitives(primitives,out int count)){LastStatus=RenderStatus.InvalidInput;PostProgress();return;}
                if(text is {} annotation){if(!annotation.TryWriteGlyphs(glyphs,new Vector4(0.85f,0.9f,0.95f,1),new Vector4(0,0,width,height),0,0,out int glyphCount)){LastStatus=RenderStatus.InvalidInput;PostProgress();return;}ranges[0]=new(RenderBatchKind.Primitives,0,count);ranges[1]=new(RenderBatchKind.Glyphs,0,glyphCount);LastStatus=backend.TryRender(primitives.AsSpan(0,count),annotation.AtlasSnapshot,glyphs.AsSpan(0,glyphCount),ranges,new Vector4(0.02f,0.03f,0.04f,1),out _);}
                else LastStatus=backend.TryRender(primitives.AsSpan(0,count),new Vector4(0.02f,0.03f,0.04f,1),out _);
                if(LastStatus!=RenderStatus.Success){if(LastStatus==RenderStatus.Busy)Schedule();else PostProgress();return;}hasFrame=true;publishedRevision=Source.Revision;textDirty=false;
                unpublished=true;
            }
            else if(Responsive && !retryPresent && timestamp-lastProgress<TimeSpan.FromMilliseconds(250))
            {
                Schedule();
                return;
            }
            var began=System.Diagnostics.Stopwatch.GetTimestamp();
            LastStatus=backend.TryPresent();
            PresentationTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-began;
            retryPresent=LastStatus==RenderStatus.Busy;
            if(LastStatus==RenderStatus.Success)
            {
                if(unpublished) FreshPresentations++;
                unpublished=false;
                // Surface acquisition may have yielded long enough for the
                // render fence to signal. Retire it now without waiting.
                if(Responsive)
                {
                    LastStatus=backend.Poll();
                    if(LastStatus==RenderStatus.Success) ProbeFullQueue();
                }
            }
            if(timestamp-lastProgress>=TimeSpan.FromMilliseconds(250)){lastProgress=timestamp;PostProgress();}
            if(LastStatus is RenderStatus.Success or RenderStatus.Busy or RenderStatus.Suspended)Schedule();else PostProgress();
        }catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException){failed=true;LastFailure=error.GetType().Name+": "+error.Message;LastStatus=RenderStatus.DeviceLost;PostProgress();}
        finally
        {
            var ready=progressWaiter;
            progressWaiter=null;
            ready?.TrySetResult();
        }
    }
    private void PostProgress(){var notification=progress;if(notification.Posted)return;notification.Posted=true;int attachment=generation;Dispatcher.UIThread.Post(()=>{notification.Posted=false;if(disposed || attachment!=generation)return;try{StateChanged?.Invoke(this,EventArgs.Empty);}catch(Exception error)when(error is not OutOfMemoryException and not AccessViolationException){failed=true;LastFailure=error.GetType().Name+": "+error.Message;LastStatus=RenderStatus.DeviceLost;}});}
    /// <summary>Releases GPU ownership before destroying its borrowed HWND.</summary>
    public void Dispose(){Dispatcher.UIThread.VerifyAccess();if(disposed)return;disposed=true;generation++;ResetNavigation();frameCallback=null;scheduled=false;input?.Dispose();input=null;backend?.Dispose();backend=null;text?.Dispose();text=null;}
    // A rooted callback is restored before HWND destruction; exceptions remain inside managed state.
    private sealed class NativeInput:IDisposable
    {
        private readonly WebGpuViewportHost host;private readonly nint hwnd;private readonly WindowProcedure procedure;private nint previous;private Point? drag,boxStart;private bool zoomBox;private GCHandle root;
        internal Exception? Failure {get;private set;}
        internal NativeInput(WebGpuViewportHost host,nint hwnd){this.host=host;this.hwnd=hwnd;procedure=Dispatch;previous=SetWindowLongPtr(hwnd,-4,Marshal.GetFunctionPointerForDelegate(procedure));if(previous==0)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());root=GCHandle.Alloc(this);}
        private nint Dispatch(nint h,uint message,nuint w,nint l){nint forwarding=previous;try {if(Failure==null){var p=new Point(unchecked((short)(long)l),unchecked((short)((long)l>>16)));switch(message){case 0x0201:SetFocus(h);if(Down(0x10)){boxStart=p;zoomBox=Down(0x11);SetCapture(h);}else host.Execute(new(Down(0x11)?ViewportAction.ToggleSelect:ViewportAction.Select,new(p.X,p.Y)));break;case 0x0202:if(boxStart is {} start){host.Execute(new(zoomBox?ViewportAction.BoxZoom:ViewportAction.BoxSelect,new(start.X,start.Y),End:new WorldPoint(p.X,p.Y)));boxStart=null;ReleaseCapture();}break;case 0x0215:drag=null;boxStart=null;break;case 0x0100:var delta=w switch {0x25=>new WorldPoint(20,0),0x27=>new WorldPoint(-20,0),0x26=>new WorldPoint(0,20),0x28=>new WorldPoint(0,-20),_=>default};if(delta!=default){host.Execute(new(ViewportAction.Pan,delta));break;}if(w is 0x6B or 0xBB or 0x6D or 0xBD){host.Execute(new(ViewportAction.Zoom,new(host.Source.Width/2.0,host.Source.Height/2.0),w is 0x6B or 0xBB?1.2:1/1.2));break;}if(w==0x1B){host.Execute(new(ViewportAction.ClearCursor,default));break;}ViewportAction? action=w switch {0x52=>ViewportAction.Reset,0x5A when Down(0x11)=>ViewportAction.Undo,0x59 when Down(0x11)=>ViewportAction.Redo,_=>null};if(action is {} a)host.Execute(new(a,default));break;case 0x0204:case 0x0207:SetFocus(h);drag=p;SetCapture(h);break;case 0x0205:case 0x0208:drag=null;ReleaseCapture();break;case 0x0200:if(drag is {} prior){host.Execute(new(ViewportAction.Pan,new(p.X-prior.X,p.Y-prior.Y)));drag=p;}else host.Execute(new(Down(0x12)?ViewportAction.SnapCursor:ViewportAction.MoveCursor,new(p.X,p.Y)));break;case 0x020A:var screen=new NativePoint{X=(int)p.X,Y=(int)p.Y};ScreenToClient(h,ref screen);host.Execute(new(ViewportAction.Zoom,new(screen.X,screen.Y),Math.Pow(1.15,unchecked((short)((ulong)w>>16))/120.0)));return 0;}}}catch(Exception error){Failure=error;}return forwarding!=0 && IsWindow(h)?CallWindowProc(forwarding,h,message,w,l):0;}
        public void Dispose(){if(previous==0)return;if(IsWindow(hwnd)&&SetWindowLongPtr(hwnd,-4,previous)==0){DestroyWindow(hwnd);if(IsWindow(hwnd))throw new InvalidOperationException("Could not detach native input");}previous=0;if(root.IsAllocated)root.Free();GC.KeepAlive(procedure);}
    }
    private static bool Down(int key)=>GetKeyState(key)<0;
    [DllImport("user32")]private static extern short GetKeyState(int key);
    [DllImport("user32")]private static extern nint SetFocus(nint h);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]private delegate nint WindowProcedure(nint h,uint message,nuint w,nint l);
    [StructLayout(LayoutKind.Sequential)]private struct NativeRect{internal int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]private struct NativePoint{internal int X,Y;}
    [DllImport("user32",EntryPoint="CreateWindowExW",CharSet=CharSet.Unicode,SetLastError=true)]private static extern nint CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint module,nint param);
    [DllImport("kernel32",EntryPoint="GetModuleHandleW",CharSet=CharSet.Unicode)]private static extern nint GetModuleHandle(string? name);
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool DestroyWindow(nint h);
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool IsWindow(nint h);
    [DllImport("user32",SetLastError=true)][return:MarshalAs(UnmanagedType.Bool)]private static extern bool GetClientRect(nint h,out NativeRect r);
    [DllImport("user32",EntryPoint="SetWindowLongPtrW",SetLastError=true)]private static extern nint SetWindowLongPtr(nint h,int index,nint p);
    [DllImport("user32",EntryPoint="CallWindowProcW")]private static extern nint CallWindowProc(nint p,nint h,uint message,nuint w,nint l);
    [DllImport("user32")]private static extern nint SetCapture(nint h);
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool ReleaseCapture();
    [DllImport("user32")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool ScreenToClient(nint h,ref NativePoint p);
}
