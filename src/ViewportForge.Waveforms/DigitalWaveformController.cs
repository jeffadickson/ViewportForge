using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
namespace ViewportForge.Waveforms;

/// <summary>Held four-state value at an exact cursor tick.</summary>
public readonly record struct DigitalInspection(long Tick, DigitalValue Value);
/// <summary>Owner-thread exact integer camera and bounded physical timing geometry. The index/source are borrowed.</summary>
public sealed partial class DigitalWaveformController : IViewportFrameSource
{
 private readonly int owner=Environment.CurrentManagedThreadId;
 private readonly Primitive[] geometry=new Primitive[32768];
 private readonly State[] undo=new State[32],redo=new State[32];
 private int undoCount,redoCount,count;
 private ulong prepared=ulong.MaxValue;
 private State state;
 private long? snappedTick;
 private readonly record struct State(long Start,Int128 Span,long? A=null,long? B=null);
 /// <summary>Constructs a fitted camera, including the last tick.</summary>
 public DigitalWaveformController(DigitalEnvelopeIndex index){ArgumentNullException.ThrowIfNull(index);Index=index;state=Fit();}
 /// <summary>Borrowed reduction index.</summary>
 public DigitalEnvelopeIndex Index{get;private set;}
 /// <summary>Borrowed immutable source.</summary>
 public IDigitalSource Source=>Index.Source;
 /// <summary>Physical width.</summary>
 public int Width{get;private set;}=1280;
 /// <summary>Physical height.</summary>
 public int Height{get;private set;}=720;
 /// <summary>Publication revision.</summary>
 public ulong Revision{get;private set;}
 /// <summary>Actual CPU geometry preparations.</summary>
 public long PreparedFrames{get;private set;}
 /// <summary>CPU preparation duration, excluding GPU work.</summary>
 public double PreparationMilliseconds{get;private set;}
 /// <summary>Exact left tick.</summary>
 public long ViewStart=>state.Start;
 /// <summary>Exact half-open duration, through 2^64 ticks.</summary>
 public Int128 ViewSpan=>state.Span;
 /// <summary>Measurement A.</summary>
 public long? MeasurementCursorA=>state.A;
 /// <summary>Alias for exact measurement A.</summary>
 public long? CursorA=>state.A;
 /// <summary>Alias for exact measurement B.</summary>
 public long? CursorB=>state.B;
 /// <summary>Measurement B.</summary>
 public long? MeasurementCursorB=>state.B;
 /// <summary>Signed exact B minus A.</summary>
 public Int128? MeasurementDelta=>state.A is {} a&&state.B is {} b?(Int128)b-a:null;
 /// <summary>Physical inspection cursor.</summary>
 public WorldPoint CursorPosition{get;private set;}
 /// <summary>Whether the inspection cursor is enabled.</summary>
 public bool CursorVisible{get;private set;}
 /// <summary>Maps an inside physical position after flooring to a 1/1024-pixel grid. No absolute floating timestamp is used.</summary>
 public long PixelToTick(double x){Check();if(!double.IsFinite(x)||Width==0||x<0||x>=Width)throw new ArgumentOutOfRangeException(nameof(x));return checked((long)((Int128)state.Start+Offset(x)));}
 /// <summary>Projects only the exact rebased difference to a physical double.</summary>
 public double TickToPixel(long tick){Check();return (double)((Int128)tick-state.Start)/(double)state.Span*Width;}
 /// <summary>Held source state under an inside cursor; unknown data is retained as X/Z masks.</summary>
 public DigitalInspection? InspectCursor(){Check();if(!CursorVisible||!Inside(CursorPosition))return null;long tick=snappedTick??PixelToTick(CursorPosition.X);return Source.TryGetValue(tick,out var v)?new(tick,v):null;}
 /// <summary>Executes shared commands atomically. Measurement selections participate in bounded undo history.</summary>
 public ViewportOutcome Execute(ViewportCommand command)
 {
  Check();State next=state;var p=command.Position;
  if(command.Action==ViewportAction.Resize){if(!Finite(p)||p.X<0||p.Y<0||p.X>8192||p.Y>8192||p.X!=Math.Truncate(p.X)||p.Y!=Math.Truncate(p.Y))return ViewportOutcome.InvalidInput;if(Width!=(int)p.X||Height!=(int)p.Y){Width=(int)p.X;Height=(int)p.Y;snappedTick=null;Revision++;}return ViewportOutcome.Success;}
  if(command.Action==ViewportAction.ClearCursor){snappedTick=null;if(CursorVisible){CursorVisible=false;Revision++;}return ViewportOutcome.Success;}
  if(command.Action is ViewportAction.Undo or ViewportAction.Redo){var a=command.Action==ViewportAction.Undo?undo:redo;var b=command.Action==ViewportAction.Undo?redo:undo;ref int n=ref(command.Action==ViewportAction.Undo?ref undoCount:ref redoCount);ref int m=ref(command.Action==ViewportAction.Undo?ref redoCount:ref undoCount);if(n==0)return ViewportOutcome.HistoryEmpty;Push(b,ref m,state);State restored=a[--n];if(restored.Start!=state.Start||restored.Span!=state.Span)snappedTick=null;state=restored;Revision++;return ViewportOutcome.Success;}
  if(command.Action is ViewportAction.MoveCursor or ViewportAction.SnapCursor){if(!Finite(p))return ViewportOutcome.InvalidInput;long? exact=null;if(command.Action==ViewportAction.SnapCursor){if(!Inside(p))return ViewportOutcome.InvalidInput;long t=PixelToTick(p.X),i=Source.UpperBound(t);long snapped=i==0?Source.GetEvent(0).Tick:Source.GetEvent(i-1).Tick;if(i<Source.Count&&(Int128)Source.GetEvent(i).Tick-t<=(Int128)t-snapped)snapped=Source.GetEvent(i).Tick;exact=snapped;p=new(Math.Clamp(TickToPixel(snapped),0,Math.BitDecrement((double)Width)),p.Y);}if(!CursorVisible||CursorPosition!=p||snappedTick!=exact){CursorVisible=true;CursorPosition=p;snappedTick=exact;Revision++;}return ViewportOutcome.Success;}
  try{
   switch(command.Action){
    case ViewportAction.Reset:next=Fit();break;
    case ViewportAction.Select:case ViewportAction.ToggleSelect:if(!Inside(p))return ViewportOutcome.InvalidInput;long tick=PixelToTick(p.X);next=command.Action==ViewportAction.Select?state with{A=tick}:state with{B=tick};break;
    case ViewportAction.Pan:if(!Finite(p)||Width==0||Math.Abs(p.X)>16777216)return ViewportOutcome.InvalidInput;next=state with{Start=checked((long)((Int128)state.Start-Offset(p.X)))};break;
    case ViewportAction.Zoom:
     if(!Inside(p)||!double.IsFinite(command.Value)||command.Value<=0)return ViewportOutcome.InvalidInput;
     // Decompose the represented binary64 factor exactly; command work may allocate, frame preparation does not.
     long bits=BitConverter.DoubleToInt64Bits(command.Value);int exponent=(int)((bits>>52)&2047);BigInteger mantissa=(bits&0xfffffffffffffL);int shift=exponent==0?-1074:exponent-1075;if(exponent!=0)mantissa|=BigInteger.One<<52;
     BigInteger numerator=(BigInteger)state.Span,denominator=mantissa;if(shift>=0)denominator<<=shift;else numerator<<=-shift;
     Int128 span=checked((Int128)(numerator/denominator));if(span<1||span>(Int128)ulong.MaxValue+1)return ViewportOutcome.InvalidInput;next=state with{Start=checked((long)((Int128)PixelToTick(p.X)-span*Quantize(p.X)/(Width*1024L))),Span=span};break;
    case ViewportAction.BoxZoom:case ViewportAction.BoxSelect:
     if(command.End is not {} end||!Inside(p)||!Inside(end)||end.X==p.X)return ViewportOutcome.InvalidInput;
     long a=PixelToTick(Math.Min(p.X,end.X)),b=PixelToTick(Math.Max(p.X,end.X));
     if(command.Action==ViewportAction.BoxSelect)next=state with{A=a,B=b};else next=state with{Start=a,Span=(Int128)b-a};break;
    default:return ViewportOutcome.InvalidInput;
   }
  }catch(OverflowException){return ViewportOutcome.InvalidInput;}
  if(next.Span<1||(Int128)next.Start+next.Span>(Int128)Source.LastTick+1||next.Start<Source.FirstTick)return ViewportOutcome.InvalidInput;
  if(next!=state){Push(undo,ref undoCount,state);redoCount=0;
   // Inspection remains tied to physical pointer position after a camera change; measurements keep their exact ticks.
   if(next.Start!=state.Start||next.Span!=state.Span)snappedTick=null;state=next;Revision++;}return ViewportOutcome.Success;
 }
 /// <summary>Copies a complete cached frame; insufficient capacity leaves the destination untouched.</summary>
 public bool TryWritePrimitives(Span<Primitive> output,out int written){Check();written=0;if(prepared!=Revision)Prepare();if(output.Length<count)return false;geometry.AsSpan(0,count).CopyTo(output);written=count;return true;}
 private void Prepare(int budget=32768)
 {
  long started=System.Diagnostics.Stopwatch.GetTimestamp();count=0;
  if(Width>0&&Height>0){var clip=new Vector4(0,0,Width,Height);float low=Height*.75f,high=Height*.25f,mid=Height*.5f;
   Int128 viewEnd=(Int128)state.Start+state.Span;long first=Source.UpperBound(state.Start),last=viewEnd>(Int128)long.MaxValue?Source.Count:Source.UpperBound((long)(viewEnd-1));
   if(last-first<=Math.Min(Width,Math.Min(4094,(budget-7)/6)))Detailed(first,last,viewEnd,clip);
   else {
   // Reserve three primitives for independent measurements and inspection; each bin uses at most four.
   int bins=Math.Min(Width,Math.Min(8191,(budget-3)/4));float step=(float)Width/bins;
   for(int bin=0;bin<bins;bin++){
    float x=bin*step;
    Int128 a=(Int128)state.Start+state.Span*bin/bins,b=(Int128)state.Start+state.Span*(bin+1)/bins;if(b==a) b=a+1;
    var e=Index.Query((long)a,b);if(!e.HasValue)continue;
    long at=Source.UpperBound((long)a)-1;bool boundary=at>0&&Source.GetEvent(at).Tick==a;
    bool activity=boundary||e.TransitionCount>0||((e.SeenZero&e.SeenOne)!=0);
    if(activity)Add(Primitive.Line(x+.5f,high,x+.5f,low,1,new(.2f,.85f,.55f,1),clip));
    else if(Source.Width==1){float y=e.FirstValue.Ones!=0?high:e.FirstValue.Unknown!=0||e.FirstValue.HighImpedance!=0?mid:low;Add(Primitive.Line(x,y,x+step,y,1,Vector4.One,clip));}
    else{Add(Primitive.Line(x,high,x+step,high,1,Vector4.One,clip));Add(Primitive.Line(x,low,x+step,low,1,Vector4.One,clip));}
    if(e.SeenUnknown!=0)Add(Primitive.Rectangle(x,Math.Max(0,mid-3),step,Math.Min(3,Height),new(1,.6f,.1f,1),clip));
    if(e.SeenHighImpedance!=0)Add(Primitive.Rectangle(x,Math.Min(Height-Math.Min(3,Height),mid+1),step,Math.Min(3,Height),new(.3f,.6f,1,1),clip));
   }
   }
   if(state.A is {} ca)Marker(ca,new(1,.8f,0,1),clip);if(state.B is {} cb)Marker(cb,new(1,.3f,.8f,1),clip);
   if(CursorVisible&&Inside(CursorPosition))Add(Primitive.Line((float)CursorPosition.X,0,(float)CursorPosition.X,Height,1,Vector4.One,clip));
  }
  prepared=Revision;PreparedFrames++;PreparationMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
 }
 // Detailed segments are clipped in exact tick units before rebased physical conversion.
 // At most four primitives per held segment and two per transition, plus three overlays.
 private void Detailed(long first,long last,Int128 end,Vector4 clip)
 {
  var value=Source.GetEvent(first-1).Value;Int128 begin=state.Start;
  for(long i=first;i<last;i++){
   var change=Source.GetEvent(i);Held(begin,change.Tick,value,clip);
   float x=Project(change.Tick);
   if(Source.Width==1)Add(Primitive.Line(x,Level(value),x,Level(change.Value),1,Vector4.One,clip));
   else{float radius=Math.Min(2,Math.Min(x,Width-x));Add(Primitive.Line(x-radius,Height*.25f,x+radius,Height*.75f,1,Vector4.One,clip));Add(Primitive.Line(x-radius,Height*.75f,x+radius,Height*.25f,1,Vector4.One,clip));}
   begin=change.Tick;value=change.Value;
  }
  Held(begin,end,value,clip);
 }
 private float Project(Int128 tick)=>(float)((double)(tick-state.Start)/(double)state.Span*Width);
 private float Level(DigitalValue value)=>value.Unknown!=0||value.HighImpedance!=0?Height*.5f:value.Ones!=0?Height*.25f:Height*.75f;
 private void Held(Int128 begin,Int128 end,DigitalValue value,Vector4 clip)
 {
  float a=Project(begin),b=Project(end);
  if(Source.Width==1)Add(Primitive.Line(a,Level(value),b,Level(value),1,value.Unknown!=0?new(1,.6f,.1f,1):value.HighImpedance!=0?new(.3f,.6f,1,1):Vector4.One,clip));
  else {Add(Primitive.Line(a,Height*.25f,b,Height*.25f,1,Vector4.One,clip));Add(Primitive.Line(a,Height*.75f,b,Height*.75f,1,Vector4.One,clip));}
  if(value.Unknown!=0)Add(Primitive.Rectangle(a,Math.Max(0,Height*.5f-3),b-a,Math.Min(3,Height),new(1,.6f,.1f,1),clip));
  if(value.HighImpedance!=0)Add(Primitive.Rectangle(a,Math.Min(Height-Math.Min(3,Height),Height*.5f+1),b-a,Math.Min(3,Height),new(.3f,.6f,1,1),clip));
 } private void Marker(long tick,Vector4 color,Vector4 clip){double x=TickToPixel(tick);if(x>=0&&x<Width)Add(Primitive.Line((float)x,0,(float)x,Height,1,color,clip));}
 private void Add(Primitive p){if(!p.IsValid)throw new InvalidOperationException("Invalid timing primitive.");if(count<geometry.Length)geometry[count++]=p;else throw new InvalidOperationException("Timing geometry bound exhausted.");}
 private State Fit()=>new(Source.FirstTick,(Int128)Source.LastTick-Source.FirstTick+1);
 private static long Quantize(double x)=>(long)Math.Floor(x*1024);
 // Floor division is essential for negative pan deltas; Int128 division otherwise truncates toward zero.
 private Int128 Offset(double x){Int128 n=state.Span*Quantize(x),d=Width*1024L;Int128 q=n/d;return n<0&&n%d!=0?q-1:q;}
 private bool Inside(WorldPoint p)=>Finite(p)&&p.X>=0&&p.X<Width&&p.Y>=0&&p.Y<Height;
 private static bool Finite(WorldPoint p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y);
 private static void Push(State[] items,ref int n,State value){if(n==items.Length){Array.Copy(items,1,items,0,--n);}items[n++]=value;}
 private void Check(){if(Environment.CurrentManagedThreadId!=owner)throw new InvalidOperationException("Timing controller requires its owner thread.");}
}
