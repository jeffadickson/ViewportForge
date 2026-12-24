using Avalonia.Threading;
using ViewportForge.Interaction;

namespace ViewportForge.Avalonia;

public sealed partial class WebGpuViewportHost
{
    private bool postedNavigation, retryPresent, navigationActive, unpublished;
    private bool Responsive => navigationActive && LowLatencyNavigation;
    /// <summary>Successful surface submissions of newly rendered content on this attachment.</summary>
    public ulong FreshPresentations {get;private set;}
    /// <summary>Accumulated owner-thread stopwatch ticks inside TryPresent.</summary>
    public long PresentationTicks {get;private set;}
    private TaskCompletionSource? progressWaiter;
    private bool retirementPosted;

    // Give a full queue one more chance to retire after queued UI work.
    // Only a successful presentation arms this probe. A busy probe falls
    // back to the existing animation callback and cannot spin.
    private void ProbeFullQueue()
    {
        if(retirementPosted || backend is null || backend.PresentationStatistics.InFlight<2) return;
        retirementPosted=true;
        int attachment=generation;
        Dispatcher.UIThread.Post(()=>
        {
            if(attachment!=generation) return;
            retirementPosted=false;
            if(!disposed && !failed && Responsive && backend?.PresentationStatistics.InFlight>=2)
                Frame(lastProgress,true);
        },DispatcherPriority.Background);
    }

    /// <summary>Post a coalesced render on pan or zoom. The normal animation
    /// callback remains responsible for retries and GPU retirement.</summary>
    public bool LowLatencyNavigation { get; set; }

    /// <summary>Wait for the next host frame attempt on this attachment.
    /// Recheck the backend counters on return. A wake is not a fence.</summary>
    public Task NextFrameAsync(CancellationToken cancellation)
    {
        Dispatcher.UIThread.VerifyAccess();
        ObjectDisposedException.ThrowIf(disposed,this);
        if(window==0 || failed) throw new InvalidOperationException(LastFailure??"Inactive GPU host");
        Schedule();
        progressWaiter??=new(TaskCreationOptions.RunContinuationsAsynchronously);
        return progressWaiter.Task.WaitAsync(cancellation);
    }

    private void ResetNavigation()
    {
        retirementPosted=postedNavigation=retryPresent=navigationActive=unpublished=false;
        FreshPresentations=0;
        PresentationTicks=0;
        progressWaiter?.TrySetCanceled();
        progressWaiter=null;
    }

    // Publish after input and synchronous label updates. Never submit
    // recursively from a native window procedure or queue every pointer move.
    private void PostNavigation(ViewportAction action)
    {
        if(!LowLatencyNavigation || postedNavigation || window==0 || disposed || failed ||
           action is not (ViewportAction.Pan or ViewportAction.Zoom)) return;
        navigationActive=postedNavigation=true;
        int attachment=generation;
        Dispatcher.UIThread.Post(()=>
        {
            if(generation!=attachment) return;
            postedNavigation=false;
            if(!disposed && !failed && (!hasFrame || publishedRevision!=Source.Revision || textDirty))
                Frame(lastProgress,true);
        },DispatcherPriority.Render);
    }
}
