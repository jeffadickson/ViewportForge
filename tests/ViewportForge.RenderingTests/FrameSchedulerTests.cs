using ViewportForge.Rendering;
using Xunit;
using CsCheck;

public class FrameSchedulerTests
{
    [Fact] public void ReservationsSubmitInOrderAndCancellationLeavesGaps()
    {
        var scheduler = new FrameScheduler(3);
        scheduler.TryReserve(out var a); scheduler.TryReserve(out var b);
        Assert.Equal(RenderStatus.InvalidInput, scheduler.Submit(b));
        Assert.Equal(0UL, scheduler.Submitted); Assert.Equal(2, scheduler.InFlight);
        Assert.Equal(RenderStatus.Success, scheduler.Submit(a));
        Assert.Equal(RenderStatus.Success, scheduler.Submit(b));
        scheduler.TryReserve(out var c); Assert.Equal(RenderStatus.Success, scheduler.Cancel(c));
        Assert.Equal(RenderStatus.Success, scheduler.Complete(b));
        scheduler.TryReserve(out var d); scheduler.TryReserve(out var e);
        Assert.Equal(RenderStatus.Success, scheduler.Cancel(d)); Assert.Equal(RenderStatus.Success, scheduler.Submit(e));
        scheduler.Invalidate(); Assert.Equal(RenderStatus.DeviceLost, scheduler.Complete(e));
        Assert.Equal(0, scheduler.InFlight);
    }
    [Fact] public void RegionsCannotBeReusedUntilOrderedCompletion()
    {
        var scheduler = new FrameScheduler(2);
        Assert.Equal(RenderStatus.Success, scheduler.TryReserve(out var a));
        Assert.Equal(RenderStatus.Success, scheduler.Submit(a));
        Assert.Equal(RenderStatus.Success, scheduler.TryReserve(out var b));
        Assert.Equal(RenderStatus.Success, scheduler.Submit(b));
        Assert.Equal(RenderStatus.Busy, scheduler.TryReserve(out _));
        Assert.Equal(RenderStatus.Success, scheduler.Complete(b));
        Assert.Equal(0, scheduler.InFlight);
        Assert.Equal(2UL, scheduler.Completed);
        Assert.Equal(RenderStatus.InvalidInput, scheduler.Complete(a));
    }
    [Fact] public void ForeignCancelledAndLostTicketsAreRejected()
    {
        var scheduler = new FrameScheduler(1);
        scheduler.TryReserve(out var a);
        Assert.Equal(RenderStatus.InvalidInput, new FrameScheduler(1).Submit(a));
        Assert.Equal(RenderStatus.Success, scheduler.Cancel(a));
        Assert.Equal(RenderStatus.InvalidInput, scheduler.Submit(a));
        scheduler.TryReserve(out var b);
        scheduler.Invalidate();
        Assert.Equal(RenderStatus.DeviceLost, scheduler.Submit(b));
        Assert.Equal(RenderStatus.DeviceLost, scheduler.TryReserve(out _));
    }
    [Fact] public void SubmittedReservationsCannotBeCancelledAndWrongThreadCannotMutate()
    {
        var scheduler = new FrameScheduler(1);
        scheduler.TryReserve(out var ticket);
        Assert.Equal(0, scheduler.GetSlot(ticket));
        Assert.Equal(RenderStatus.Success, scheduler.Submit(ticket));
        Assert.Equal(RenderStatus.InvalidInput, scheduler.Submit(ticket));
        Assert.Equal(RenderStatus.InvalidInput, scheduler.Cancel(ticket));
        Exception? observed = null;
        var thread = new Thread(() => { try { scheduler.Complete(ticket); } catch(Exception error) { observed = error; } });
        thread.Start(); thread.Join();
        Assert.IsType<InvalidOperationException>(observed);
        Assert.Equal(1, scheduler.InFlight);
        Assert.Equal(RenderStatus.Success, scheduler.Complete(ticket));
        Assert.Equal(-1, scheduler.GetSlot(ticket));
    }
    [Fact] public void BoundedBurstsMatchIndependentCompletionPrefixModel() => Gen.Int[1, 8].Sample(capacity =>
    {
        const int operationSeed = 12042026;
        var random = new Random(operationSeed + capacity);
        var scheduler = new FrameScheduler(capacity);
        var live = new Dictionary<FrameTicket, int>();
        ulong submitted = 0, completed = 0;
        for (int operation = 0; operation < 100; operation++)
        {
            if (live.Count > 0 && random.Next(3) == 0)
            {
                var ticket = live.Keys.ElementAt(random.Next(live.Count));
                var retired = live.Keys.Where(t => t.Serial <= ticket.Serial).ToArray();
                Assert.Equal(RenderStatus.Success, scheduler.Complete(ticket));
                foreach (var item in retired) { live.Remove(item); completed++; }
            }
            else
            {
                var result = scheduler.TryReserve(out var ticket);
                Assert.Equal(live.Count == capacity ? RenderStatus.Busy : RenderStatus.Success, result);
                if (result == RenderStatus.Success)
                {
                    Assert.DoesNotContain(scheduler.GetSlot(ticket), live.Values);
                    if (random.Next(4) == 0) Assert.Equal(RenderStatus.Success, scheduler.Cancel(ticket));
                    else { Assert.Equal(RenderStatus.Success, scheduler.Submit(ticket)); live.Add(ticket, scheduler.GetSlot(ticket)); submitted++; }
                }
            }
            Assert.Equal(live.Count, scheduler.InFlight);
            Assert.Equal(submitted, scheduler.Submitted);
            Assert.Equal(completed, scheduler.Completed);
        }
    }, seed: "5646120400002", iter: 200);
}
