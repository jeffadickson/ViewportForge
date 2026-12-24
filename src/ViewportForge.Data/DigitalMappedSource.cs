using System.IO.MemoryMappedFiles;
namespace ViewportForge.Data;
/// <summary>Read-only canonical 32-byte little-endian records. A disposal gate protects every native borrow.</summary>
public sealed unsafe class MappedDigitalSource : IDigitalSource
{
    private readonly ReaderWriterLockSlim gate=new();
    private MemoryMappedFile? map;private MemoryMappedViewAccessor? view;private byte* pointer;private bool disposed;
    /// <summary>Validates exact file length, strictly ascending ticks, distinct adjacent values and masks. Writers are excluded.</summary>
    public MappedDigitalSource(string path,long count,int width,long lastTick)
    {
        DigitalValidation.Metadata(count,width);if(!BitConverter.IsLittleEndian)throw new PlatformNotSupportedException("Little-endian host required.");Count=count;Width=width;LastTick=lastTick;
        FileStream? stream=null;
        try {
            stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(stream.Length!=StorageBytes)throw new ArgumentException("File length must equal count * 32.",nameof(path));
            map=MemoryMappedFile.CreateFromFile(stream,null,0,MemoryMappedFileAccess.Read,HandleInheritability.None,false);stream=null;
            view=map.CreateViewAccessor(0,StorageBytes,MemoryMappedFileAccess.Read);byte* raw=null;view.SafeMemoryMappedViewHandle.AcquirePointer(ref raw);pointer=raw+view.PointerOffset;
            DigitalEvent previous=default;
            // Scan bounded native spans without acquiring a per-record lock during unpublished construction.
            for(long start=0;start<count;start+=4096){var records=new ReadOnlySpan<DigitalEvent>((DigitalEvent*)pointer+start,(int)Math.Min(4096,count-start));for(int i=0;i<records.Length;i++){var item=records[i];if(!item.Value.IsValid(width)||(start+i>0&&(item.Tick<=previous.Tick||item.Value==previous.Value)))throw new ArgumentException("Mapped records must be canonical.",nameof(path));previous=item;}}
            FirstTick=((DigitalEvent*)pointer)[0].Tick;if(lastTick<previous.Tick)throw new ArgumentOutOfRangeException(nameof(lastTick));
        }catch{stream?.Dispose();Release();throw;}finally{GC.KeepAlive(this);}
    }
    /// <inheritdoc/>
    public long Count {get;}
    /// <inheritdoc/>
    public int Width {get;}
    /// <inheritdoc/>
    public long FirstTick {get;}
    /// <inheritdoc/>
    public long LastTick {get;}
    /// <summary>Mapped payload bytes, excluding native metadata and resident-page accounting.</summary>
    public long StorageBytes=>Count*32;
    private void Check()=>ObjectDisposedException.ThrowIf(disposed,this);
    private long Bound(long tick){long lo=0,hi=Count;while(lo<hi){long mid=lo+(hi-lo)/2;if(((DigitalEvent*)pointer)[mid].Tick<=tick)lo=mid+1;else hi=mid;}return lo;}
    /// <inheritdoc/>
    public DigitalEvent GetEvent(long index){gate.EnterReadLock();try{Check();DigitalValidation.Range(Count,index,1);return ((DigitalEvent*)pointer)[index];}finally{gate.ExitReadLock();GC.KeepAlive(this);}}
    /// <inheritdoc/>
    public void CopyEvents(long start,Span<DigitalEvent> destination){gate.EnterReadLock();try{Check();DigitalValidation.Range(Count,start,destination.Length);new ReadOnlySpan<DigitalEvent>((DigitalEvent*)pointer+start,destination.Length).CopyTo(destination);}finally{gate.ExitReadLock();GC.KeepAlive(this);}}
    /// <inheritdoc/>
    public long UpperBound(long tick){gate.EnterReadLock();try{Check();return Bound(tick);}finally{gate.ExitReadLock();GC.KeepAlive(this);}}
    /// <inheritdoc/>
    public bool TryGetValue(long tick,out DigitalValue value){gate.EnterReadLock();try{Check();value=default;if(tick<FirstTick||tick>LastTick)return false;value=((DigitalEvent*)pointer)[Bound(tick)-1].Value;return true;}finally{gate.ExitReadLock();GC.KeepAlive(this);}}
    /// <summary>Releases the pointer reference if explicit disposal was omitted.</summary>
    ~MappedDigitalSource()=>Release();
    private void Release(){if(pointer!=null){view!.SafeMemoryMappedViewHandle.ReleasePointer();pointer=null;}view?.Dispose();map?.Dispose();}
    /// <summary>Waits for native borrowers; late callers retain a live gate and receive ObjectDisposedException.</summary>
    public void Dispose(){gate.EnterWriteLock();try{if(disposed)return;disposed=true;Release();GC.SuppressFinalize(this);}finally{gate.ExitWriteLock();}}
}
