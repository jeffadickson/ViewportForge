using System.Runtime.InteropServices;
using ViewportForge.Data;
using Xunit;

namespace ViewportForge.DataTests;

/// <summary>Independent first-match and payload oracles challenge source boundaries exposed by mutation testing.</summary>
public sealed class BoundaryContractTests
{
    [Theory]
    [InlineData(.5)]
    [InlineData(.1)]
    [InlineData(double.Epsilon)]
    [InlineData(1e-300)]
    [InlineData(1e100)]
    public void LowerBoundReturnsFirstRepresentedOffsetAtOrAboveEveryBoundary(double interval)
    {
        double[] values=Enumerable.Range(0,130).Select(i=>i==65?double.NaN:i+.25).ToArray();
        double[] offsets=Enumerable.Range(0,values.Length).Select(i=>i*interval).ToArray();
        double[] duplicates=Enumerable.Range(0,values.Length).Select(i=>(i/2)*interval).ToArray();
        string path=CreateFile(values);
        try
        {
            using var uniform=new UniformAnalogSource(values,interval,1e15);
            using var mapped=new MappedAnalogSource(path,values.Length,interval,1e15);
            using var nonuniform=new NonuniformAnalogSource(duplicates,values,1e15);
            CheckSearch(uniform,offsets);CheckSearch(mapped,offsets);CheckSearch(nonuniform,duplicates);
            Assert.Equal(values.Length*8L,mapped.StorageBytes);
            // Every representation must copy the requested payload, including unknown samples.
            foreach(IAnalogSource source in new IAnalogSource[]{uniform,mapped,nonuniform})
            foreach(int start in new[]{1,63,64,65,127})
            {
                double[] copied=new double[Math.Min(3,values.Length-start)];source.CopySamples(start,copied);
                for(int i=0;i<copied.Length;i++)Assert.Equal(BitConverter.DoubleToInt64Bits(values[start+i]),BitConverter.DoubleToInt64Bits(copied[i]));
            }
        }
        finally { File.Delete(path); }
    }

    private static void CheckSearch(IAnalogSource source,double[] offsets)
    {
        Assert.Equal(1e15,source.TimeOrigin);
        foreach(double offset in offsets)
            foreach(double query in new[]{Math.BitDecrement(offset),offset,Math.BitIncrement(offset)})
            {
                int first=Array.FindIndex(offsets,t=>t>=query);long expected=first<0?offsets.Length:first;
                Assert.Equal(expected,source.LowerBound(query));
            }
        Assert.Equal(0,source.LowerBound(-double.MaxValue));Assert.Equal(offsets.Length,source.LowerBound(double.MaxValue));
        for(int i=0;i<offsets.Length;i++)Assert.Equal(offsets[i],source.GetTimeOffset(i));
    }

    [Fact]
    public void EverySourceRejectsInvalidNativeOrManagedBorrowsBeforeChangingOutput()
    {
        string path=CreateFile([10,20,30]);
        try
        {
            using var uniform=new UniformAnalogSource([10,20,30]);using var mapped=new MappedAnalogSource(path,3);
            using var nonuniform=new NonuniformAnalogSource([0,1,2],[10,20,30]);
            foreach(IAnalogSource source in new IAnalogSource[]{uniform,mapped,nonuniform})
            {
                // 2^32 would alias index zero if a long were cast before range validation.
                foreach(long bad in new[]{-1L,source.Count,1L<<32,long.MaxValue})
                {
                    Assert.Throws<ArgumentOutOfRangeException>(()=>source.Read(bad));
                    Assert.Throws<ArgumentOutOfRangeException>(()=>source.GetTimeOffset(bad));
                    double[] untouched=[9876];Assert.Throws<ArgumentOutOfRangeException>(()=>source.CopySamples(bad,untouched));Assert.Equal(9876,untouched[0]);
                }
                foreach(double bad in new[]{double.NaN,double.NegativeInfinity,double.PositiveInfinity})Assert.Throws<ArgumentOutOfRangeException>(()=>source.LowerBound(bad));
                source.CopySamples(source.Count,[]);
                source.Dispose();
                Assert.Throws<ObjectDisposedException>(()=>source.Read(0));Assert.Throws<ObjectDisposedException>(()=>source.GetTimeOffset(0));
                Assert.Throws<ObjectDisposedException>(()=>source.CopySamples(0,Array.Empty<double>()));Assert.Throws<ObjectDisposedException>(()=>source.LowerBound(0));
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task MaximumMetadataLimitsAndOneSampleMaximumSpacingRemainValid()
    {
        string path=CreateFile([42]);
        try
        {
            using var uniform=new UniformAnalogSource([42],double.MaxValue);
            using var mapped=new MappedAnalogSource(path,1,double.MaxValue);
            foreach(IAnalogSource source in new IAnalogSource[]{uniform,mapped})
            {Assert.Equal(0,source.GetTimeOffset(0));Assert.Equal(0,source.LowerBound(0));Assert.Equal(1,source.LowerBound(double.MaxValue));}
            // The sample-count upper boundary is valid: the file-length error follows it.
            Assert.Throws<ArgumentException>(()=>new MappedAnalogSource(path,1_000_000_000));
            Assert.Throws<ArgumentOutOfRangeException>(()=>new MappedAnalogSource(path,1_000_000_001));
            await using var stream=new AnalogStream(1,1_000_000_000,maxQueuedBlocks:65536,maxRetainedBlocks:65536);
            Assert.True(stream.TryEnqueue([42],default,out var appended));Assert.Equal(AppendOutcome.Success,await appended);
        }
        finally { File.Delete(path); }
    }

    private static string CreateFile(ReadOnlySpan<double> values)
    {
        if(!Directory.Exists(Path.GetTempPath()))throw new DirectoryNotFoundException("Test temporary parent is missing.");
        if(!BitConverter.IsLittleEndian)throw new PlatformNotSupportedException("The mapped format is little-endian.");
        string path=Path.GetTempFileName();File.WriteAllBytes(path,MemoryMarshal.AsBytes(values).ToArray());return path;
    }
}
