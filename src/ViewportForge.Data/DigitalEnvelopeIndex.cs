namespace ViewportForge.Data;
/// <summary>Exact state-presence union over a half-open tick range; empty ranges have no value.</summary>
public readonly record struct DigitalEnvelope(bool HasValue, DigitalValue FirstValue, long TransitionCount, ulong SeenZero, ulong SeenOne, ulong SeenUnknown, ulong SeenHighImpedance);
/// <summary>Immutable 64-event leaf tree borrowing its source. Keep the source alive and undisposed.</summary>
public sealed class DigitalEnvelopeIndex
{
    private readonly Presence[] tree; private readonly int leafBase;
    private readonly record struct Presence(ulong Zero,ulong One,ulong Unknown,ulong Z)
    {
        public static Presence operator |(Presence a,Presence b)=>new(a.Zero|b.Zero,a.One|b.One,a.Unknown|b.Unknown,a.Z|b.Z);
    }
    private Presence Of(DigitalValue v)=>new(DigitalValidation.Mask(Source.Width)&~(v.Ones|v.Unknown|v.HighImpedance),v.Ones,v.Unknown,v.HighImpedance);
    /// <summary>Builds state summaries using bounded bulk source reads.</summary>
    public DigitalEnvelopeIndex(IDigitalSource source)
    {
        ArgumentNullException.ThrowIfNull(source); Source=source;
        DigitalValidation.Metadata(source.Count,source.Width);
        long leaves=(source.Count+63)/64; leafBase=1;while(leafBase<leaves)leafBase*=2;tree=new Presence[leafBase*2];
        if(source is IDigitalLeafSource packed)
        {
            // Only opt-in immutable sources permit concurrent reads. Each
            // partition owns disjoint leaves. Join before reducing parents.
            void Fill(int block)
            {
                int end=(int)Math.Min(leaves,(block+1L)*1024);
                for(int i=block*1024;i<end;i++)
                {
                    var p=packed.Presence64(i);
                    tree[leafBase+i]=new(p.Zero,p.One,p.Unknown,p.Z);
                }
            }
            int blocks=(int)((leaves+1023)/1024);
            if(blocks<8) for(int b=0;b<blocks;b++) Fill(b);
            else Parallel.For(0,blocks,new ParallelOptions{MaxDegreeOfParallelism=4},Fill);
        }
        else
        {
        var buffer=new DigitalEvent[4096];
        for(long start=0;start<source.Count;start+=buffer.Length){int count=(int)Math.Min(buffer.Length,source.Count-start);source.CopyEvents(start,buffer.AsSpan(0,count));for(int i=0;i<count;i++)tree[leafBase+(int)((start+i)/64)]|=Of(buffer[i].Value);}
        }
        for(int i=leafBase-1;i>0;i--)tree[i]=tree[i*2]|tree[i*2+1];
    }
    /// <summary>Borrowed source; ownership is retained by the caller.</summary>
    public IDigitalSource Source {get;}
    /// <summary>Managed summary payload bytes, excluding array headers and the borrowed source.</summary>
    public long StorageBytes=>tree.LongLength*32;
    /// <summary>Includes held start state and transitions strictly inside the requested range.</summary>
    public DigitalEnvelope Query(long start,Int128 endExclusive)
    {
        if(start<Source.FirstTick || (Int128)start>(Int128)Source.LastTick+1 || endExclusive<start || endExclusive>(Int128)Source.LastTick+1)throw new ArgumentOutOfRangeException(nameof(start));
        // Even an empty query must reject an already disposed source.
        long first=Source.UpperBound(start);
        if(endExclusive==start)return default;
        DigitalValue value=Source.GetEvent(first-1).Value;Presence result=Of(value);
        long end=endExclusive>(Int128)long.MaxValue?Source.Count:Source.UpperBound((long)endExclusive-1);
        long lo=first,hi=end;
        while(lo<hi && lo%64!=0)result|=Of(Source.GetEvent(lo++).Value);
        while(lo<hi && hi%64!=0)result|=Of(Source.GetEvent(--hi).Value);
        int left=leafBase+(int)(lo/64),right=leafBase+(int)(hi/64);
        while(left<right){if((left&1)!=0)result|=tree[left++];if((right&1)!=0)result|=tree[--right];left/=2;right/=2;}
        return new(true,value,end-first,result.Zero,result.One,result.Unknown,result.Z);
    }
}

/// <summary>Immutable sources with thread-safe exact leaf summaries.</summary>
public interface IDigitalLeafSource : IDigitalSource
{
    /// <summary>Union of states at ordinals [64*leaf, min(Count, 64*leaf+64)).</summary>
    (ulong Zero, ulong One, ulong Unknown, ulong Z) Presence64(int leaf);
}
