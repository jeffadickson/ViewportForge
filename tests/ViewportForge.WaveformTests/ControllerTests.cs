using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;
public class ControllerTests
{
 [Fact] public void RawTraceBreaksAtUnknownAndKeepsIsolatedSpikes()
 {
  using var source=new UniformAnalogSource([1,double.NaN,5,-2,1]);var index=new AnalogEnvelopeIndex(source);var c=new WaveformController(index);c.Execute(new(ViewportAction.Resize,new(100,100)));
  var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int count));
  var trace=output.Take(count).Where(p=>p.Color==WaveformController.TraceColor).ToArray();
  Assert.Equal(4,trace.Count(p=>p.Parameters.X==1));Assert.Equal(2,trace.Count(p=>p.Parameters.X==2));
  Assert.All(trace,p=>Assert.True(p.IsValid));var before=c.PreparedFrames;Assert.True(c.TryWritePrimitives(output,out _));Assert.Equal(before,c.PreparedFrames);
 }
 [Fact] public void ZoomAnchorPanHistoryAndMalformedCommandsAreAtomic()
 {
  using var source=new UniformAnalogSource(Enumerable.Range(0,100).Select(i=>(double)i).ToArray());var c=new WaveformController(new AnalogEnvelopeIndex(source));
  double t=c.TimeAtPixel(200);Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Zoom,new(200,0),2)));Assert.Equal(t,c.TimeAtPixel(200),12);
  var revision=c.Revision;Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Zoom,default,double.NaN)));Assert.Equal(revision,c.Revision);
  c.Execute(new(ViewportAction.Undo,default));Assert.Equal(100,c.TimeSpan,10);
  c.Execute(new(ViewportAction.MoveCursor,new(1e308,0)));Assert.Null(c.InspectCursor());
 }
 [Fact] public void DenseBinsPreserveSpikeAndUnknownMetadataWithoutConnectingThem()
 {
  var raw=new double[10000];raw[5000]=99;raw[4999]=double.NaN;using var source=new UniformAnalogSource(raw);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(16,100)));
  var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.Contains(output.Take(n),p=>p.Color==WaveformController.UnknownColor);
  Assert.Contains(output.Take(n),p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==2&&p.Geometry.Y!=p.Geometry.W);
  var sentinel=Primitive.Circle(1,1,1,Vector4.One,new(0,0,10,10));Primitive[] small=[sentinel];Assert.False(c.TryWritePrimitives(small,out var count));Assert.Equal(0,count);Assert.Equal(sentinel.Geometry,small[0].Geometry);
 }
 [Fact] public void LargeRepresentableDurationAndDetailedUnknownRemainVisible()
 {
  using var source=new UniformAnalogSource([1,double.NaN,2],5e307);var c=new WaveformController(new AnalogEnvelopeIndex(source));
  Assert.True(double.IsFinite(c.TimeAtPixel(1000)));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out var n));Assert.Contains(output.Take(n),p=>p.Color==WaveformController.UnknownColor);
 }
 [Fact] public void ExtremeVerticalZoomClipsKnownCrossingRatherThanDroppingOverflowedProjection()
 {
  using var source=new UniformAnalogSource([-1,1]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,100)));
  for(int i=0;i<26;i++)Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.BoxZoom,new(0,50-5e-11),End:new(100,50+5e-11))));
  var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out var n));Assert.Contains(output.Take(n),p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==2&&Math.Abs(p.Geometry.W-p.Geometry.Y)>99);
 }
 [Fact] public void CollapsedBoundsAtLargeOffsetsAreRejectedWithoutPublishing()
 {
  using var source=new NonuniformAnalogSource([1e12,1e12+1],[1e12,1e12+1]);var c=new WaveformController(new AnalogEnvelopeIndex(source));
  c.Execute(new(ViewportAction.Resize,new(100,100)));ulong revision=c.Revision;double start=c.TimeStart,span=c.TimeSpan;
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Zoom,new(0,0),1e20)));Assert.Equal(revision,c.Revision);Assert.Equal(start,c.TimeStart);Assert.Equal(span,c.TimeSpan);
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.BoxZoom,new(0,50-7e-15),End:new(100,50+7e-15))));Assert.Equal(revision,c.Revision);
 }
 [Fact] public void UnknownMarkerFitsOnePixelTallViewport()
 {
  using var source=new UniformAnalogSource([double.NaN]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(1,1)));
  var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.Contains(output.Take(n),p=>p.Color==WaveformController.UnknownColor&&p.Geometry.Y>=0&&p.Geometry.Y+p.Geometry.W<=1);
 }
 [Fact] public void DenseRangesEntirelyOutsideVoltageViewDoNotCreateFalseBoundaryTrace()
 {
  using var source=new UniformAnalogSource(new double[1000]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(10,100)));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Pan,new(0,200))));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.DoesNotContain(output.Take(n),p=>p.Color==WaveformController.TraceColor);
 }
}
