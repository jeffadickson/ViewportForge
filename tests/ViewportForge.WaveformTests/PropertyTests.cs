using System.Runtime.CompilerServices;
using System.Numerics;
using CsCheck;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
using ViewportForge.Waveforms;
using Xunit;
namespace ViewportForge.WaveformTests;
/// <summary>Independent simulated numerical/verification review: reproducible boundary and command campaigns.</summary>
public sealed class PropertyTests
{
    [Theory] [InlineData(1e12)] [InlineData(-1e12)] [InlineData(0d)]
    public void InitialFitKeepsBothIsolatedAdjacentValuesVisibleAcrossAnUnknownGap(double origin)
    {
        double lower=origin==0?double.Epsilon:Math.BitIncrement(origin),upper=Math.BitIncrement(lower);using var source=new UniformAnalogSource([lower,double.NaN,upper]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,100)));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));var trace=output.Take(n).Where(p=>p.Color==WaveformController.TraceColor).ToArray();Assert.Equal(2,trace.Count(p=>p.Parameters.X==1));Assert.DoesNotContain(trace,p=>p.Parameters.X==2);Assert.All(trace,p=>Assert.InRange(p.Geometry.Y+p.Geometry.W/2,0f,MathF.BitDecrement(100f)));Assert.Contains(output.Take(n),p=>p.Color==WaveformController.UnknownColor);
    }
    [Fact] public void DuplicateOffsetsFitAUsableViewAndRetainBothKnownSamples()
    {
        using var source=new NonuniformAnalogSource([5,5],[-1,1]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,100)));Assert.True(c.TimeSpan>0&&double.IsFinite(c.TimeSpan));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));var dots=output.Take(n).Where(p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==1).ToArray();Assert.Equal(2,dots.Length);Assert.All(dots,p=>Assert.Equal(0,p.Geometry.X+p.Geometry.Z/2));c.Execute(new(ViewportAction.MoveCursor,new(0,50)));Assert.Equal(0,c.InspectCursor()!.Value.Index);Assert.Equal(-1,c.InspectCursor()!.Value.Value);
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void UnrepresentableFitRejectsConstructorReplacementAndResetAtomically(bool timeOverflow)
    {
        using var initial=new UniformAnalogSource([-1,1]);using var invalid=new NonuniformAnalogSource(timeOverflow?[-double.MaxValue,double.MaxValue]:[0,1],timeOverflow?[-1,1]:[-double.MaxValue,double.MaxValue]);var good=new AnalogEnvelopeIndex(initial);var bad=new AnalogEnvelopeIndex(invalid);Assert.Throws<ArgumentOutOfRangeException>(()=>new WaveformController(bad));var c=new WaveformController(good);var before=Capture(c);Assert.Equal(ViewportOutcome.InvalidInput,c.ReplaceEnvelope(bad));Assert.Equal(before,Capture(c));c.Execute(new(ViewportAction.Pan,default));Assert.False(c.Following);Assert.Equal(ViewportOutcome.Success,c.ReplaceEnvelope(bad));before=Capture(c);Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.Reset,default)));Assert.Equal(before,Capture(c));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.All(output.Take(n),p=>Assert.True(p.IsValid));
    }
    [Theory] [InlineData(1e-300)] [InlineData(1e-100)] [InlineData(1e-10)]
    public void InitialFitShowsNonconstantTinyAmplitudeAcrossMostOfTheViewport(double amplitude)
    {
        using var source=new UniformAnalogSource([-amplitude,amplitude]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,100)));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));var trace=Assert.Single(output.Take(n),p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==2);Assert.True(Math.Abs(trace.Geometry.W-trace.Geometry.Y)>90,$"amplitude={amplitude:R};span={c.VoltageSpan:R};height={Math.Abs(trace.Geometry.W-trace.Geometry.Y):R}");
    }
    [Fact] public void InitialFitPreservesSmallVariationOnLargeDcOffset()
    {
        using var source=new UniformAnalogSource([1e12,1e12+1]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(100,100)));var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));var trace=Assert.Single(output.Take(n),p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==2);Assert.True(Math.Abs(trace.Geometry.W-trace.Geometry.Y)>90);
    }
    [Theory] [InlineData(0d)] [InlineData(double.Epsilon)] [InlineData(-double.Epsilon)] [InlineData(1e-300)] [InlineData(1e300)]
    public void ConstantInitialFitKeepsRepresentableBoundsAndCentersTheKnownSample(double value)
    {
        using var source=new UniformAnalogSource([value]);var c=new WaveformController(new AnalogEnvelopeIndex(source));Assert.Equal(value,c.VoltageCenter);Assert.True(c.VoltageSpan>0&&double.IsFinite(c.VoltageSpan));Assert.True(c.VoltageCenter+c.VoltageSpan/2>c.VoltageCenter-c.VoltageSpan/2);var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));Assert.Contains(output.Take(n),p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==1&&p.Geometry.Y+p.Geometry.W/2==c.Height/2f);
    }
    [Fact] public void MidpointResidualRemainsFiniteAndExactAtLargestOperandAndSubnormalEdges()
    {
        double ulp=double.MaxValue-Math.BitDecrement(double.MaxValue);
        var method=typeof(WaveformController).GetMethod("NearestMidpoint",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!;
        foreach(var(a,b)in new[]{(-1.5*ulp,double.MaxValue),(-double.MaxValue,1.5*ulp),(.75*double.MaxValue,double.MaxValue),(-double.MaxValue,-.75*double.MaxValue),(double.Epsilon,6*double.Epsilon)})
        {
            // Exercise the documented private numerical contract without adding a production test API.
            var(midpoint,residual)=((double,double))method.Invoke(null,[a,b])!;Assert.True(double.IsFinite(midpoint));Assert.True(double.IsFinite(residual));Assert.Equal(Dyadic(a)+Dyadic(b),2*Dyadic(midpoint)+Dyadic(residual));
        }
    }
    [Fact] public void RoundedSubnormalMidpointDoesNotTurnStrictlyCloserLeftIntoTie()
    {
        using var source=new NonuniformAnalogSource([double.Epsilon,6*double.Epsilon],[double.NaN,1]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.MoveCursor,new(256,100)));Assert.Equal(3*double.Epsilon,c.TimeAtPixel(256));Assert.Equal(0,c.InspectCursor()!.Value.Index);Assert.True(double.IsNaN(c.InspectCursor()!.Value.Value));Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.SnapCursor,new(256,100))));Assert.Equal(0,c.CursorPosition.X);
    }
    [Fact] public void ExactDyadicDistanceOracleChecksInspectionAndSnappingAcrossFiniteBitPatterns()
    {
        foreach(var item in new (double a,double q,double b)[]{(-double.MaxValue,-.5,double.MaxValue),(-double.MaxValue,.5,double.MaxValue),(double.Epsilon,3*double.Epsilon,6*double.Epsilon),(-6*double.Epsilon,-3*double.Epsilon,-double.Epsilon),(0,2*double.Epsilon,4*double.Epsilon),(1,Math.BitIncrement(Math.BitIncrement(1)),Math.BitIncrement(Math.BitIncrement(Math.BitIncrement(Math.BitIncrement(Math.BitIncrement(1))))))})CheckNearest(item.a,item.q,item.b);
        Gen.Int[1,int.MaxValue].Sample(seed:"564612051300",iter:160,threads:1,assert:seed=>{var rng=new Random(seed);double[] values=new double[3];for(int i=0;i<3;i++){ulong bits=(ulong)rng.NextInt64()|((ulong)rng.Next(2)<<63);bits&=0xffefffffffffffffUL;values[i]=BitConverter.UInt64BitsToDouble(bits);}Array.Sort(values);if(values[0]<values[1]&&values[1]<values[2])CheckNearest(values[0],values[1],values[2]);});        Gen.Int[1,int.MaxValue].Sample(seed:"564612051301",iter:100,threads:1,assert:seed=>{var rng=new Random(seed);ulong x=((ulong)rng.NextInt64()|((ulong)rng.Next(2)<<63))&0xffefffffffffffffUL,y=((ulong)rng.NextInt64()|((ulong)rng.Next(2)<<63))&0xffefffffffffffffUL;double a=BitConverter.UInt64BitsToDouble(x),b=BitConverter.UInt64BitsToDouble(y);if(a>b)(a,b)=(b,a);double sum=a+b,midpoint=double.IsFinite(sum)?sum/2:a/2+b/2;foreach(double q in new[]{Math.BitDecrement(midpoint),midpoint,Math.BitIncrement(midpoint)})if(a<q&&q<b)CheckNearest(a,q,b);});
    }
    private static void CheckNearest(double a,double q,double b)
    {
        using var initial=new NonuniformAnalogSource([Math.BitDecrement(q),q],[0,1]);using var source=new NonuniformAnalogSource([a,b],[double.NaN,1]);var c=new WaveformController(new AnalogEnvelopeIndex(initial));c.Execute(new(ViewportAction.Pan,default));c.ReplaceEnvelope(new AnalogEnvelopeIndex(source));double x=c.Width/2d,y=c.Height/2d;Assert.Equal(q,c.TimeAtPixel(x));c.Execute(new(ViewportAction.MoveCursor,new(x,y)));
        // Every finite binary64 is an exact integer multiple of 2^-1074. No floating subtraction occurs in this oracle.
        int winner=BigInteger.Abs(Dyadic(q)-Dyadic(a))<BigInteger.Abs(Dyadic(b)-Dyadic(q))?0:1;var actual=c.InspectCursor();Assert.NotNull(actual);Assert.Equal(winner,actual.Value.Index);if(winner==0)Assert.True(double.IsNaN(actual.Value.Value));else Assert.Equal(1,actual.Value.Value);
        double expectedX=((winner==0?a:b)-c.TimeStart)/c.TimeSpan*c.Width;var before=Capture(c);var outcome=c.Execute(new(ViewportAction.SnapCursor,new(x,y)));if(!double.IsFinite(expectedX)){Assert.Equal(ViewportOutcome.InvalidInput,outcome);Assert.Equal(before,Capture(c));}else{Assert.Equal(ViewportOutcome.Success,outcome);Assert.Equal(expectedX,c.CursorPosition.X);}
    }
    private static BigInteger Dyadic(double value)
    {
        ulong bits=BitConverter.DoubleToUInt64Bits(value);int exponent=(int)((bits>>52)&0x7ff);BigInteger significand=bits&0x000fffffffffffffUL;if(exponent!=0){significand+=BigInteger.One<<52;significand<<=exponent-1;}return (bits>>63)!=0?-significand:significand;
    }
    [Fact] public void NearestSampleUsesStableMidpointWhenExtremeDistancesRoundEqual()
    {
        using var initial=new UniformAnalogSource([-1,1]);using var extremes=new NonuniformAnalogSource([-double.MaxValue,double.MaxValue],[-1,1]);var c=new WaveformController(new AnalogEnvelopeIndex(initial));c.Execute(new(ViewportAction.Pan,new(c.Width/2d,0)));Assert.Equal(-1,c.TimeStart);c.ReplaceEnvelope(new AnalogEnvelopeIndex(extremes));c.Execute(new(ViewportAction.MoveCursor,new(c.Width/4d,c.Height/2d)));var sample=c.InspectCursor();Assert.NotNull(sample);
        // Symmetric endpoints have midpoint zero; every negative query is strictly nearer the left endpoint.
        Assert.Equal(0,sample.Value.Index);Assert.Equal(-1,sample.Value.Value);
    }
    [Fact] public void RetainedCameraClipsOppositeFiniteTimeExtremesWithoutOverflowingSlope()
    {
        using var initial=new UniformAnalogSource([-1,1]);using var extremes=new NonuniformAnalogSource([-double.MaxValue,double.MaxValue],[-1,1]);var c=new WaveformController(new AnalogEnvelopeIndex(initial));c.Execute(new(ViewportAction.Resize,new(100,100)));c.Execute(new(ViewportAction.Pan,default));Assert.False(c.Following);Assert.Equal(ViewportOutcome.Success,c.ReplaceEnvelope(new AnalogEnvelopeIndex(extremes)));
        var output=new Primitive[32768];Assert.True(c.TryWritePrimitives(output,out int n));var lines=output.Take(n).Where(p=>p.Color==WaveformController.TraceColor&&p.Parameters.X==2).ToArray();Assert.Single(lines);
        // Independent symmetric linear interpolation: near time zero the trace voltage rounds to zero.
        Assert.InRange(lines[0].Geometry.Y,49.999f,50.001f);Assert.InRange(lines[0].Geometry.W,49.999f,50.001f);
    }
    [Fact] public void SnapOverflowCannotPublishNonfiniteCursor()
    {
        using var source=new NonuniformAnalogSource([1,2],[0,1]);var c=new WaveformController(new AnalogEnvelopeIndex(source));
        Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Pan,new(c.Width/2d,0))));
        Assert.Equal(0,c.TimeStart);Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Zoom,new(0,0),1e308)));
        var before=Capture(c);var outcome=c.Execute(new(ViewportAction.SnapCursor,new(0,0)));
        if(outcome==ViewportOutcome.InvalidInput)Assert.Equal(before,Capture(c));
        else {Assert.Equal(ViewportOutcome.Success,outcome);Assert.True(double.IsFinite(c.CursorPosition.X));Assert.True(double.IsFinite(c.CursorPosition.Y));}
    }
    [Fact] public void NearestInspectionPreservesUnknownAndStableDuplicateOrder()
    {
        using var source=new NonuniformAnalogSource([0,2,2,9],[1,double.NaN,7,-3]);var c=new WaveformController(new AnalogEnvelopeIndex(source));
        Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Resize,new(1200,100))));
        foreach(double time in new[]{0d,.5,1,1.5,2,3,5.5,8,9,10}){
            double x=(time-c.TimeStart)/c.TimeSpan*c.Width;c.Execute(new(ViewportAction.MoveCursor,new(x,50)));var inspection=c.InspectCursor();Assert.NotNull(inspection);
            long expected=source.LowerBound(time);if(expected==source.Count)expected--;else if(expected>0&&time-source.GetTimeOffset(expected-1)<source.GetTimeOffset(expected)-time)expected--;
            Assert.Equal(expected,inspection.Value.Index);Assert.Equal(source.GetTimeOffset(expected),inspection.Value.Offset);if(double.IsNaN(source.Read(expected)))Assert.True(double.IsNaN(inspection.Value.Value));else Assert.Equal(source.Read(expected),inspection.Value.Value);
        }
        c.Execute(new(ViewportAction.MoveCursor,new(-1,50)));Assert.Null(c.InspectCursor());c.Execute(new(ViewportAction.ClearCursor,default));Assert.Null(c.InspectCursor());
    }
    [Fact] public void ReplacingSnapshotFitsOnlyWhileFollowingAndResetResumesFollow()
    {
        using var first=new UniformAnalogSource([0,1,2]);using var second=new UniformAnalogSource([5,6,7,8,9],2);var a=new AnalogEnvelopeIndex(first);var b=new AnalogEnvelopeIndex(second);var c=new WaveformController(a);
        Assert.True(c.Following);Assert.Equal(ViewportOutcome.Success,c.ReplaceEnvelope(b));Assert.Same(b,c.Envelope);Assert.Equal(10,c.TimeSpan);
        c.Execute(new(ViewportAction.Pan,new(31,12)));var camera=(c.TimeStart,c.TimeSpan,c.VoltageCenter,c.VoltageSpan);Assert.False(c.Following);c.ReplaceEnvelope(a);Assert.Equal(camera,(c.TimeStart,c.TimeSpan,c.VoltageCenter,c.VoltageSpan));
        c.Execute(new(ViewportAction.Reset,default));Assert.True(c.Following);Assert.Equal(3,c.TimeSpan);c.ReplaceEnvelope(b);Assert.Equal(10,c.TimeSpan);
        var geometry=new Primitive[32768];Assert.True(c.TryWritePrimitives(geometry,out var n));Assert.All(geometry.Take(n),p=>Assert.True(p.IsValid));
    }
    [Fact] public async Task OwnerChecksApplyToAllMutatingOrPreparingOperations()
    {
        using var source=new UniformAnalogSource([0,1]);var index=new AnalogEnvelopeIndex(source);var c=new WaveformController(index);int ownerId=Environment.CurrentManagedThreadId;
        var completed=new TaskCompletionSource<(int ThreadId,Exception?[] Errors)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new Thread(()=>
        {
            try{completed.SetResult((Environment.CurrentManagedThreadId,[Record.Exception(()=>c.Execute(new(ViewportAction.Reset,default))),Record.Exception(()=>c.ReplaceEnvelope(index)),Record.Exception(()=>c.InspectCursor()),Record.Exception(()=>c.TryWritePrimitives(new Primitive[32768],out _))]));}
            catch(Exception error){completed.SetException(error);}
        }){IsBackground=true};worker.Start();
        var result=await completed.Task;Assert.NotEqual(ownerId,result.ThreadId);Assert.All(result.Errors,e=>Assert.IsType<InvalidOperationException>(e));
    }
    [Fact] public void MalformedCommandsPreserveAuthoritativeStateAndHistory()
    {
        using var source=new UniformAnalogSource([0,1,2]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Pan,new(10,5)));var state=Capture(c);
        ViewportCommand[] invalid=[new(ViewportAction.Zoom,default,double.NaN),new(ViewportAction.Zoom,default,0),new(ViewportAction.Resize,new(1.5,4)),new(ViewportAction.Resize,new(-1,2)),new(ViewportAction.Pan,new(double.PositiveInfinity,1)),new(ViewportAction.BoxZoom,default,End:new(0,1)),new(ViewportAction.BoxSelect,default),new((ViewportAction)int.MaxValue,default),new(ViewportAction.MoveCursor,new(double.NaN,1))];
        foreach(var command in invalid){Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(command));Assert.Equal(state,Capture(c));}
        Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Undo,default)));Assert.Equal(0,c.TimeStart);Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Undo,default)));
    }
    [Fact] public void SeededCommandsKeepAcceptedCamerasAndGeometryFinite()
    {
        Gen.Int[1,100000].Sample(seed:"564612051210",iter:75,threads:1,assert:seed=>{
            var rng=new Random(seed);double[] values=Enumerable.Range(0,300).Select(i=>i%23==0?double.NaN:Math.Sin(i*.1)*10).ToArray();using var source=new UniformAnalogSource(values);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(64,64)));var output=new Primitive[32768];
            for(int step=0;step<60;step++){
                var before=Capture(c);var command=rng.Next(6) switch {0=>new ViewportCommand(ViewportAction.Pan,new(rng.Next(-500,501),rng.Next(-500,501))),1=>new(ViewportAction.Zoom,new(rng.Next(-64,129),0),Math.Pow(10,rng.Next(-3,4))),2=>new(ViewportAction.Reset,default),3=>new(ViewportAction.BoxZoom,new(0,0),End:new(rng.Next(1,65),rng.Next(1,65))),4=>new(ViewportAction.MoveCursor,new(rng.Next(-5,70),rng.Next(-5,70))),_=>new(ViewportAction.Zoom,new(double.MaxValue,0),double.MaxValue)};
                var result=c.Execute(command);if(result==ViewportOutcome.InvalidInput)Assert.Equal(before,Capture(c));else{
                    Assert.True(double.IsFinite(c.TimeStart)&&double.IsFinite(c.TimeSpan)&&c.TimeSpan>0&&c.TimeStart+c.TimeSpan>c.TimeStart);Assert.True(double.IsFinite(c.VoltageCenter)&&double.IsFinite(c.VoltageSpan)&&c.VoltageSpan>0);
                    Assert.True(c.TryWritePrimitives(output,out int n));Assert.InRange(n,0,32768);for(int i=0;i<n;i++)Assert.True(output[i].IsValid,$"seed={seed}, step={step}, primitive={i}");
                }
            }
        });
    }
    [Fact] public void FiniteExtremeVoltagesRemainDrawableAcrossAcceptedCameraChanges()
    {
        foreach(double amplitude in new[]{double.Epsilon,1e-300,1d,1e100,8e307})
        {
            using var source=new UniformAnalogSource([-amplitude,amplitude,double.NaN,-amplitude,amplitude]);var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(64,64)));var output=new Primitive[32768];
            for(int step=0;step<18;step++)
            {
                var result=c.Execute(new(ViewportAction.BoxZoom,new(0,31.99999),End:new(64,32.00001)));Assert.True(result is ViewportOutcome.Success or ViewportOutcome.InvalidInput);Assert.True(c.TryWritePrimitives(output,out int n));for(int i=0;i<n;i++)Assert.True(output[i].IsValid,$"amplitude={amplitude:R},step={step},primitive={i}");
            }
        }
    }
    [Fact] public void WarmedDenseAndRawPreparationAllocateZeroWithEscapingControl()
    {
        foreach(int samples in new[]{32,100000}){
            using var source=new UniformAnalogSource(Enumerable.Range(0,samples).Select(i=>i%37==0?double.NaN:Math.Sin(i*.01)).ToArray());var c=new WaveformController(new AnalogEnvelopeIndex(source));c.Execute(new(ViewportAction.Resize,new(128,128)));var output=new Primitive[32768];
            _=Measure(c,output,256);long prepared=c.PreparedFrames;long bytes=Measure(c,output,100);Assert.Equal(0,bytes);Assert.Equal(100,c.PreparedFrames-prepared);
        }
        Assert.True(AllocationControl()>0);
    }
    [MethodImpl(MethodImplOptions.NoInlining)] private static long Measure(WaveformController c,Primitive[] output,int iterations)
    {
        long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<iterations;i++){c.Execute(new(ViewportAction.MoveCursor,new(i%127,50)));c.TryWritePrimitives(output,out _);}return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    [MethodImpl(MethodImplOptions.NoInlining)] private static long AllocationControl(){long before=GC.GetAllocatedBytesForCurrentThread();var escaping=new byte[32];GC.KeepAlive(escaping);return GC.GetAllocatedBytesForCurrentThread()-before;}
    private static object Capture(WaveformController c)=>(c.TimeStart,c.TimeSpan,c.VoltageCenter,c.VoltageSpan,c.Width,c.Height,c.Revision,c.CursorPosition,c.CursorVisible,c.Following,c.Envelope);
}
