using System.Numerics;
using System.Runtime.InteropServices;
using ViewportForge.Text;
using Xunit;
namespace ViewportForge.GlyphTests;
public sealed class SnapshotTests
{
    [Fact] public void SeededPublishedMasksMatchIndependentCompactBytes()
    {
        var random=new Random(56461205);using var atlas=new GlyphAtlas();
        for(ushort i=1;i<=100;i++)
        {
            int w=random.Next(1,63),h=random.Next(1,63);byte[] expected=new byte[w*h];random.NextBytes(expected);
            Assert.Equal(TextStatus.Success,atlas.TryAdd(new(1,i,12),w,h,-3,7,expected,out var e));
            var snapshot=atlas.CreateSnapshot();byte[] oracle=(byte[])expected.Clone();Array.Fill(expected,(byte)31);
            byte[] fromSource=new byte[w*h],fromSnapshot=new byte[w*h];Assert.True(atlas.TryCopyMask(e,fromSource));Assert.True(snapshot.TryCopyMask(e,fromSnapshot));Assert.Equal(oracle,fromSource);Assert.Equal(oracle,fromSnapshot);
            byte[] cell=new byte[4096];Assert.True(snapshot.TryCopyCell(e.Index,cell));
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)
                Assert.Equal(x>0&&x<=w&&y>0&&y<=h?fromSource[(y-1)*w+x-1]:(byte)0,cell[y*64+x]);
            byte[] shortMask=Enumerable.Repeat((byte)77,w*h-1).ToArray();Assert.False(snapshot.TryCopyMask(e,shortMask));Assert.All(shortMask,b=>Assert.Equal(77,b));
        }
    }
    [Fact] public void SnapshotCopiesOnlyPublishedCellsAndSurvivesDisposal()
    {
        var atlas=new GlyphAtlas(4);
        Assert.Equal(TextStatus.Success,atlas.TryAdd(new(1,1,12),2,2,0,-2,new byte[]{0,64,128,255},out var entry));
        var snapshot=atlas.CreateSnapshot();
        atlas.TryAdd(new(1,2,12),1,1,0,0,new byte[]{99},out _);atlas.Dispose();
        Assert.Equal(1,snapshot.Count);Assert.Equal(4,snapshot.Capacity);Assert.Equal(entry,snapshot.GetEntry(0));
        byte[] mask=new byte[4];Assert.True(snapshot.TryCopyMask(entry,mask));Assert.Equal(new byte[]{0,64,128,255},mask);
        byte[] cell=new byte[4096];Assert.True(snapshot.TryCopyCell(0,cell));Assert.Equal(64,cell[66]);Assert.Equal(255,cell[130]);Assert.Equal(0,cell[0]);
        Assert.Throws<ArgumentOutOfRangeException>(()=>snapshot.GetEntry(1));
        Array.Fill(cell,(byte)77);Assert.False(snapshot.TryCopyCell(1,cell));Assert.All(cell,x=>Assert.Equal(77,x));
        Assert.False(snapshot.TryCopyMask(entry with {Width=1},cell));Assert.All(cell,x=>Assert.Equal(77,x));
        Assert.False(snapshot.TryCopyMask(entry with {AtlasId=entry.AtlasId+1},cell));Assert.All(cell,x=>Assert.Equal(77,x));
        Assert.False(snapshot.TryCopyMask(entry with {Index=snapshot.Count},cell));Assert.All(cell,x=>Assert.Equal(77,x));
        byte[] shortCell=Enumerable.Repeat((byte)77,4095).ToArray();Assert.False(snapshot.TryCopyCell(0,shortCell));Assert.All(shortCell,x=>Assert.Equal(77,x));
    }
    [Fact] public void GlyphWireIsUnmanagedAndValidatesPhysicalContract()
    {
        using var atlas=new GlyphAtlas();atlas.TryAdd(new(1,1,12),2,2,0,0,new byte[4],out var entry);
        var q=GlyphQuad.Create(entry,1,2,Vector4.One,new(0,0,8,8));
        Assert.Equal(64,Marshal.SizeOf<GlyphQuad>());Assert.True(q.IsValid);Assert.Equal(new Vector4(1,2,2,2),q.Geometry);
        Assert.False(GlyphQuad.Create(entry,.5f,2,Vector4.One,new(0,0,8,8)).IsValid);
        Assert.False(GlyphQuad.Create(entry,8193,2,Vector4.One,new(0,0,8,8)).IsValid);
    }
    [Fact] public void GlyphWireRejectsEveryMalformedIntegerAndReservedComponent()
    {
        Vector4 geometry=new(1,2,3,4),clip=new(0,0,8,8);
        for(int component=0;component<4;component++)
        {
            var g=geometry;g[component]=.5f;Assert.False(new GlyphQuad(g,clip,Vector4.One,default).IsValid);
            g[component]=float.NaN;Assert.False(new GlyphQuad(g,clip,Vector4.One,default).IsValid);
        }
        foreach(float index in new[]{-1,256,.5f,float.NaN,float.PositiveInfinity})
            Assert.False(new GlyphQuad(geometry,clip,Vector4.One,new(index,0,0,0)).IsValid);
        for(int component=1;component<4;component++)
        {var p=Vector4.Zero;p[component]=1;Assert.False(new GlyphQuad(geometry,clip,Vector4.One,p).IsValid);}
        Assert.True(new GlyphQuad(new(-8192,8192,62,62),clip,Vector4.One,new(255,0,0,0)).IsValid);
        Assert.False(new GlyphQuad(new(0,0,63,4),clip,Vector4.One,default).IsValid);
        Assert.False(new GlyphQuad(new(0,0,3,63),clip,Vector4.One,default).IsValid);
    }
}
