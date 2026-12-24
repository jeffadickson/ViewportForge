using ViewportForge.Avalonia;
using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;
namespace ViewportForge.InteractionTests;
public sealed class FrameSourceTests
{
 [Fact] public void NonRectangleSourcePublishesImmutableFramesAndUsesTheSameTypedAdapter()
 {
  IViewportFrameSource source=new FakeSource(); using var pool=new ViewportFramePool();
  Assert.True(pool.TryPrepare(source)); using var frame=pool.Retain()!;
  Assert.Equal(1,frame.Primitives.Length);Assert.Equal(10,frame.Primitives[0].Geometry.Z);
  Assert.Equal(ViewportOutcome.Success,source.Execute(new(ViewportAction.Pan,new(2,0))));
  Assert.True(pool.TryPrepare(source));using var next=pool.Retain()!;
  Assert.Equal(12,next.Primitives[0].Geometry.Z);Assert.Equal(10,frame.Primitives[0].Geometry.Z);
 }
 private sealed class FakeSource:IViewportFrameSource
 {
  private int extent=10; public int Width=>100;public int Height=>100;public ulong Revision{get;private set;}
  public ViewportOutcome Execute(ViewportCommand command){extent+=(int)command.Position.X;Revision++;return ViewportOutcome.Success;}
  public bool TryWritePrimitives(Span<Primitive> output,out int count){count=0;if(output.IsEmpty)return false;output[0]=Primitive.Rectangle(0,0,extent,10,System.Numerics.Vector4.One,new(0,0,100,100));count=1;return true;}
 }
}
