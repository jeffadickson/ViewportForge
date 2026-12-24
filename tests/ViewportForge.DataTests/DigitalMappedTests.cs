using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ViewportForge.Data;
using Xunit;
namespace ViewportForge.DataTests;
public sealed class DigitalMappedTests
{
    [Fact]
    public void MapsCanonicalLittleEndianAndRejectsBadRecords()
    {
        Assert.Equal(32,Marshal.SizeOf<DigitalEvent>());
        string path=Path.GetTempFileName();
        try {
            var bytes=new byte[64]; BinaryPrimitives.WriteInt64LittleEndian(bytes,-10); BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(32),5); BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40),1); File.WriteAllBytes(path,bytes);
            using(var source=new MappedDigitalSource(path,2,1,10)){Assert.Equal(new DigitalEvent(5,new(1,0,0)),source.GetEvent(1));Assert.Equal(1,source.UpperBound(-10));Assert.True(source.TryGetValue(0,out var v));Assert.Equal(default,v);}
            bytes[40]=0;File.WriteAllBytes(path,bytes);Assert.Throws<ArgumentException>(()=>new MappedDigitalSource(path,2,1,10));
        } finally {File.Delete(path);}
    }
}
