using System.Runtime.InteropServices;
using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public sealed class DigitalMappedBoundaryTests
{
    private static string Write(DigitalEvent[] events){string path=Path.GetTempFileName();File.WriteAllBytes(path,MemoryMarshal.AsBytes(events.AsSpan()).ToArray());return path;}
    [Fact]
    public void MappedRangesMasksOrderingAndExtentAreValidated()
    {
        string path=Write([new(long.MinValue,new(1UL<<63,0,0)),new(long.MaxValue,new(0,0,1UL<<63))]);
        try {
            using(var source=new MappedDigitalSource(path,2,64,long.MaxValue)){
                Assert.Equal(long.MinValue,source.FirstTick);Assert.Equal(long.MaxValue,source.LastTick);Assert.Equal(64,source.StorageBytes);Assert.Equal(64,source.Width);
                Assert.Equal(0,source.UpperBound(long.MinValue+0)-1);Assert.Equal(2,source.UpperBound(long.MaxValue));
                var copy=new DigitalEvent[2];source.CopyEvents(0,copy);Assert.Equal(new DigitalValue(0,0,1UL<<63),copy[1].Value);source.CopyEvents(2,[]);
                Assert.Throws<ArgumentOutOfRangeException>(()=>source.GetEvent(2));Assert.Throws<ArgumentOutOfRangeException>(()=>source.CopyEvents(long.MaxValue,copy));
                var e=new DigitalEnvelopeIndex(source).Query(long.MinValue,(Int128)long.MaxValue+1);Assert.Equal(1,e.TransitionCount);Assert.Equal(1UL<<63,e.SeenHighImpedance);
                source.Dispose();source.Dispose();Assert.Throws<ObjectDisposedException>(()=>source.GetEvent(0));Assert.Throws<ObjectDisposedException>(()=>source.CopyEvents(0,copy));Assert.Throws<ObjectDisposedException>(()=>source.UpperBound(0));Assert.Throws<ObjectDisposedException>(()=>source.TryGetValue(0,out _));
            }
            Assert.Throws<ArgumentException>(()=>new MappedDigitalSource(path,1,64,long.MaxValue));
            Assert.Throws<ArgumentException>(()=>new MappedDigitalSource(path,2,63,long.MaxValue));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new MappedDigitalSource(path,2,64,0));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new MappedDigitalSource(path,0,1,0));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new MappedDigitalSource(path,1_000_000_001,1,0));
            foreach(var records in new DigitalEvent[][]{[new(0,default),new(0,new(1,0,0))],[new(1,default),new(0,new(1,0,0))],[new(0,new(1,1,0)),new(1,default)]}){
                File.WriteAllBytes(path,MemoryMarshal.AsBytes(records.AsSpan()).ToArray());Assert.Throws<ArgumentException>(()=>new MappedDigitalSource(path,2,1,2));
            }
        }finally{File.Delete(path);}
    }
    [Fact]
    public async Task DisposalRacesNativeBulkReadsWithoutInvalidatingBorrowers()
    {
        var expected=Enumerable.Range(0,8192).Select(i=>new DigitalEvent(i,new((ulong)(i%2),0,0))).ToArray();string path=Write(expected);
        try {
            using var source=new MappedDigitalSource(path,expected.Length,1,9000);Assert.False(source.TryGetValue(-1,out _));Assert.False(source.TryGetValue(9001,out _));Assert.True(source.TryGetValue(9000,out var held));Assert.Equal(1UL,held.Ones);
            var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var task=Task.Run(()=>{var copy=new DigitalEvent[expected.Length];source.CopyEvents(0,copy);Assert.Equal(expected,copy);ready.SetResult();for(int i=0;i<1000;i++){try{source.CopyEvents(0,copy);Assert.Equal(expected,copy);}catch(ObjectDisposedException){return;}}});
            await ready.Task;source.Dispose();await task;
        }finally{File.Delete(path);}
    }
}
