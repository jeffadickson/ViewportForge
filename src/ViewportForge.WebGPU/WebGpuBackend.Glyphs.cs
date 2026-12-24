using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Rendering;
using ViewportForge.Text;
using WebGpuSharp;
using WebGpuSharp.FFI;
namespace ViewportForge.WebGPU;
public sealed unsafe partial class WebGpuBackend
{
    private TextureHandle glyphTexture;
    private TextureViewHandle glyphView;
    private SamplerHandle glyphSampler;
    private BindGroupHandle glyphGroup;
    private RenderPipelineHandle glyphPipeline;
    private BufferHandle glyphVertices;
    private ulong residentAtlas;
    private int residentCells;
    /// <summary>Submits up to 256 ordered geometry/text batches. Masks are immutable append-only snapshots.</summary>
    public RenderStatus TryRender(ReadOnlySpan<Primitive> primitives, GlyphAtlasSnapshot snapshot,
        ReadOnlySpan<GlyphQuad> glyphs, ReadOnlySpan<DrawRange> ranges, Vector4 clearColor, out FrameTicket ticket)
    {
        ticket=default;var state=State();if(state!=RenderStatus.Success)return state;
        if(snapshot is null || primitives.Length>capacity || glyphs.Length>capacity || ranges.Length>256 || !ValidColor(clearColor))return RenderStatus.InvalidInput;
        foreach(var p in primitives)if(!p.IsValid)return RenderStatus.InvalidInput;
        foreach(var g in glyphs)
        {
            if(!g.IsValid || g.Parameters.X>=snapshot.Count)return RenderStatus.InvalidInput;
            var entry=snapshot.GetEntry((int)g.Parameters.X);
            if(g.Geometry.Z!=entry.Width || g.Geometry.W!=entry.Height)return RenderStatus.InvalidInput;
        }
        foreach(var r in ranges)
        {
            int length=r.Kind==RenderBatchKind.Primitives?primitives.Length:r.Kind==RenderBatchKind.Glyphs?glyphs.Length:-1;
            if(length<0 || r.First<0 || r.Count<0 || r.First>length || r.Count>length-r.First)return RenderStatus.InvalidInput;
        }
        if(Width==0 || Height==0)return RenderStatus.Suspended;
        if(residentAtlas!=snapshot.AtlasId && scheduler.InFlight!=0)return RenderStatus.Busy;
        int slot=Array.IndexOf(occupied,false);if(slot<0)return RenderStatus.Busy;
        state=scheduler.TryReserve(out ticket);if(state!=RenderStatus.Success)return state;
        CommandEncoderHandle encoder=default;RenderPassEncoderHandle pass=default;CommandBufferHandle command=default;bool submitted=false;
        try
        {
            Inject(BackendFault.PreEncode);EnsureGlyphResources();
            if(residentAtlas!=snapshot.AtlasId){residentAtlas=snapshot.AtlasId;residentCells=0;}
            // Queue writes precede the same queue's draw; unchanged cells are never overwritten.
            byte* cell=stackalloc byte[4096];
            while(residentCells<snapshot.Count)
            {
                snapshot.TryCopyCell(residentCells,new Span<byte>(cell,4096));
                var to=new TexelCopyTextureInfoFFI{Texture=glyphTexture,Origin=new((uint)(residentCells%16*64),(uint)(residentCells/16*64),0)};
                var layout=new TexelCopyBufferLayout{BytesPerRow=64,RowsPerImage=64};var size=new Extent3D(64,64,1);
                queue.WriteTexture(&to,cell,4096,&layout,&size);uploads+=4096;residentCells++;
            }
            encoder=Own(device.CreateCommandEncoder(null));
            if(PrimitiveProducer is {} producer)
                uploads+=producer.Encode(device,queue,encoder,vertices,(ulong)(slot*capacity*64),primitives);
            else
            {
                if(!primitives.IsEmpty)fixed(Primitive* data=primitives)queue.WriteBuffer(vertices,(ulong)(slot*capacity*64),data,(nuint)(primitives.Length*64));
                uploads+=(ulong)primitives.Length*64;
            }
            if(!glyphs.IsEmpty)fixed(GlyphQuad* data=glyphs)queue.WriteBuffer(glyphVertices,(ulong)(slot*capacity*64),data,(nuint)(glyphs.Length*64));
            uploads+=(ulong)glyphs.Length*64;
            var color=new RenderPassColorAttachmentFFI{View=view,LoadOp=LoadOp.Clear,StoreOp=StoreOp.Store,ClearValue=new(clearColor.X*clearColor.W,clearColor.Y*clearColor.W,clearColor.Z*clearColor.W,clearColor.W)};
            var pd=new RenderPassDescriptorFFI{ColorAttachmentCount=1,ColorAttachments=&color};pass=Own(encoder.BeginRenderPass(&pd));Inject(BackendFault.Pass);
            ulong calls=0;
            foreach(var r in ranges)
            {
                if(r.Count==0)continue;
                bool text=r.Kind==RenderBatchKind.Glyphs;pass.SetPipeline(text?glyphPipeline:pipeline);
                if(text)pass.SetBindGroup(0,glyphGroup);
                pass.SetVertexBuffer(0,text?glyphVertices:vertices,(ulong)((slot*capacity+r.First)*64),(ulong)(r.Count*64));
                pass.Draw(6,(uint)r.Count,0,0);calls++;
            }
            pass.End();Inject(BackendFault.Finish);command=Own(encoder.Finish(null));queue.Submit(command);submitted=true;draws+=calls;
            scheduler.Submit(ticket);occupied[slot]=true;tickets[slot]=ticket;Inject(BackendFault.PostSubmit);
            futures[slot]=queue.OnSubmittedWorkDone(new(){Mode=CallbackMode.WaitAnyOnly,Callback=&QueueReady,Userdata1=completions[slot].Begin()});
            return IsLost()?RenderStatus.DeviceLost:RenderStatus.Success;
        }
        catch(Exception error) when(error is not OutOfMemoryException and not AccessViolationException)
        {RecordFailure(error);if(submitted)Lose();else scheduler.Cancel(ticket);ticket=default;return submitted||IsLost()?RenderStatus.DeviceLost:RenderStatus.Busy;}
        catch {if(submitted)Lose();else scheduler.Cancel(ticket);ticket=default;throw;}
        finally{Release(ref command);Release(ref pass);Release(ref encoder);}
    }
    private void EnsureGlyphResources()
    {
        if(glyphPipeline!=RenderPipelineHandle.Null)return;
        try
        {
            glyphTexture=Own(device.CreateTexture(new TextureDescriptor{Size=new(1024,1024,1),Format=TextureFormat.R8Unorm,Usage=TextureUsage.TextureBinding|TextureUsage.CopyDst,Dimension=TextureDimension.D2}));
            glyphView=Own(glyphTexture.CreateView(null));
            glyphSampler=Own(device.CreateSampler(new SamplerDescriptor{AddressModeU=AddressMode.ClampToEdge,AddressModeV=AddressMode.ClampToEdge,AddressModeW=AddressMode.ClampToEdge,MagFilter=FilterMode.Nearest,MinFilter=FilterMode.Nearest,MipmapFilter=MipmapFilterMode.Nearest,MaxAnisotropy=1}));
            var bd=new BufferDescriptorFFI{Size=(ulong)(capacity*64*3),Usage=BufferUsage.Vertex|BufferUsage.CopyDst};glyphVertices=Own(device.CreateBuffer(&bd));
            glyphPipeline=CreatePipeline(Width,Height,GlyphShader);glyphGroup=CreateGlyphGroup(glyphPipeline);
        }
        catch{ReleaseGlyphResources();throw;}
    }
    private BindGroupHandle CreateGlyphGroup(RenderPipelineHandle forPipeline)
    {
        var layout=Own(forPipeline.GetBindGroupLayout(0));
        try
        {
            BindGroupEntryFFI* entries=stackalloc BindGroupEntryFFI[2];entries[0]=new(){Binding=0,TextureView=glyphView};entries[1]=new(){Binding=1,Sampler=glyphSampler};
            var descriptor=new BindGroupDescriptorFFI{Layout=layout,EntryCount=2,Entries=entries};return Own(device.CreateBindGroup(&descriptor));
        }
        finally{Release(ref layout);}
    }
    private void ReleaseGlyphResources()
    {
        Release(ref glyphGroup);Release(ref glyphPipeline);Release(ref glyphVertices);Release(ref glyphSampler);Release(ref glyphView);Release(ref glyphTexture);residentAtlas=0;residentCells=0;
    }
    private const string GlyphShader="""
@group(0) @binding(0) var atlas:texture_2d<f32>;
@group(0) @binding(1) var nearest:sampler;
struct Out { @builtin(position) position:vec4f, @location(0) geometry:vec4f, @location(1) clip:vec4f, @location(2) color:vec4f, @location(3) parameters:vec4f };
@vertex fn vs(@builtin(vertex_index) index:u32,@location(0) g:vec4f,@location(1) clip:vec4f,@location(2) color:vec4f,@location(3) p:vec4f)->Out {
 let corners=array<vec2f,6>(vec2f(0,0),vec2f(1,0),vec2f(0,1),vec2f(0,1),vec2f(1,0),vec2f(1,1));
 let pixel=g.xy+g.zw*corners[index];var out:Out;
 out.position=vec4f(pixel.x/TARGET_WIDTH*2.0-1.0,1.0-pixel.y/TARGET_HEIGHT*2.0,0,1);
 out.geometry=g;out.clip=clip;out.color=color;out.parameters=p;return out;
}
@fragment fn fs(in:Out)->@location(0) vec4f {
 let q=in.position.xy;
 if(q.x<in.clip.x || q.y<in.clip.y || q.x>=in.clip.x+in.clip.z || q.y>=in.clip.y+in.clip.w){discard;}
 let cell=u32(in.parameters.x);let origin=vec2f(f32(cell%16u)*64.0+1.0,f32(cell/16u)*64.0+1.0);
 let uv=(origin+q-in.geometry.xy)/1024.0;
 let alpha=textureSampleLevel(atlas,nearest,uv,0.0).r*in.color.a;
 return vec4f(in.color.rgb*alpha,alpha);
}
""";
}
