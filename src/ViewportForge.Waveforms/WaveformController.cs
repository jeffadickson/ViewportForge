using System.Numerics;
using ViewportForge.Core;
using ViewportForge.Data;
using ViewportForge.Interaction;
namespace ViewportForge.Waveforms;

/// <summary>Nearest immutable sample under a cursor. NaN Value remains explicitly unknown.</summary>
public readonly record struct SampleInspection(long Index,double Offset,double Value);
/// <summary>Single-owner waveform interaction and bounded physical geometry. Borrowed snapshots must outlive this controller.</summary>
public sealed class WaveformController : IViewportFrameSource
{
 private readonly int owner=Environment.CurrentManagedThreadId;
 private IAnalogEnvelope envelope;
 private readonly Primitive[] geometry=new Primitive[32768];
 private readonly double[] raw=new double[8194];
 private readonly State[] undo=new State[32],redo=new State[32];
 private int undoCount,redoCount,preparedCount;
 private ulong preparedRevision=ulong.MaxValue;
 private bool follow=true;
 private State state;
 private readonly record struct State(double Start,double Span,double Center,double VoltageSpan,double? SelectionStart=null,double? SelectionEnd=null);
 /// <summary>Known trace color; envelope bars are ranges, not connections across time gaps.</summary>
 public static readonly Vector4 TraceColor=new(.2f,.85f,.55f,1);
 /// <summary>Unknown-data marker color.</summary>
 public static readonly Vector4 UnknownColor=new(1,.65f,.1f,1);
 /// <summary>Creates a controller over an immutable borrowed reduction view.</summary>
 public WaveformController(IAnalogEnvelope envelope){ArgumentNullException.ThrowIfNull(envelope);this.envelope=envelope;state=Fit(envelope);}
 /// <summary>Borrowed data and exact reductions.</summary>
 public IAnalogEnvelope Envelope=>envelope;
 /// <summary>Physical width.</summary>
 public int Width{get;private set;}=1280;
 /// <summary>Physical height.</summary>
 public int Height{get;private set;}=720;
 /// <summary>Authoritative geometry generation.</summary>
 public ulong Revision{get;private set;}
 /// <summary>Number of actual geometry preparations, excluding cache reuse.</summary>
 public long PreparedFrames{get;private set;}
 /// <summary>Last geometry preparation CPU time; excludes rendering and display.</summary>
 public double PreparationMilliseconds{get;private set;}
 /// <summary>Visible relative offset at the left edge.</summary>
 public double TimeStart=>state.Start;
 /// <summary>Visible time duration; independent of voltage scaling.</summary>
 public double TimeSpan=>state.Span;
 /// <summary>World voltage at vertical midpoint.</summary>
 public double VoltageCenter=>state.Center;
 /// <summary>Visible voltage range.</summary>
 public double VoltageSpan=>state.VoltageSpan;
 /// <summary>Selected interval start as a relative time offset; null means no measurement selection.</summary>
 public double? SelectionStart=>state.SelectionStart;
 /// <summary>Selected interval exclusive end as a relative time offset.</summary>
 public double? SelectionEnd=>state.SelectionEnd;
 /// <summary>Physical cursor position; conversions are restricted to the viewport.</summary>
 public WorldPoint CursorPosition{get;private set;}
 /// <summary>Whether cursor rendering is enabled.</summary>
 public bool CursorVisible{get;private set;}
 /// <summary>Whether incoming snapshots are automatically fitted. Pan/zoom suspend follow; Reset resumes it.</summary>
 public bool Following=>follow;
 /// <summary>Maps physical X to a relative time offset.</summary>
 public double TimeAtPixel(double x)=>state.Start+(x/Math.Max(1,Width))*state.Span;
 /// <summary>Replaces an immutable snapshot atomically; fit failures preserve the previous view.</summary>
 public ViewportOutcome ReplaceEnvelope(IAnalogEnvelope replacement)
 {
  Check();ArgumentNullException.ThrowIfNull(replacement);State next=state;
  if(follow){try{next=Fit(replacement);}catch(ArgumentOutOfRangeException){return ViewportOutcome.InvalidInput;}}
  envelope=replacement;state=next;Revision++;return ViewportOutcome.Success;
 }
 /// <summary>Returns a nearest sample only when the physical cursor is inside the viewport.</summary>
 public SampleInspection? InspectCursor()
 {
  Check();if(!CursorVisible||!Inside(CursorPosition)||envelope.Source.Count==0)return null;
  var source=envelope.Source;double time=TimeAtPixel(CursorPosition.X);long i=source.LowerBound(time);
  if(i==source.Count)i--;else if(i>0&&IsLeftNearest(source.GetTimeOffset(i-1),source.GetTimeOffset(i),time))i--;
  return new(i,source.GetTimeOffset(i),source.Read(i));
 }
 /// <summary>Executes shared pointer/keyboard operations without a UI dependency.</summary>
 public ViewportOutcome Execute(ViewportCommand command)
 {
  Check();var next=state;
  if(command.Action==ViewportAction.Resize){var p=command.Position;if(!Finite(p)||p.X<0||p.Y<0||p.X>8192||p.Y>8192||p.X!=Math.Truncate(p.X)||p.Y!=Math.Truncate(p.Y))return ViewportOutcome.InvalidInput;if(Width!=(int)p.X||Height!=(int)p.Y){Width=(int)p.X;Height=(int)p.Y;Revision++;}return ViewportOutcome.Success;}
  if(command.Action==ViewportAction.ClearCursor){if(CursorVisible){CursorVisible=false;Revision++;}return ViewportOutcome.Success;}
  if(command.Action is ViewportAction.MoveCursor or ViewportAction.SnapCursor or ViewportAction.Select or ViewportAction.ToggleSelect){if(!Finite(command.Position))return ViewportOutcome.InvalidInput;var p=command.Position;if(command.Action==ViewportAction.ToggleSelect&&CursorVisible){CursorVisible=false;Revision++;return ViewportOutcome.Success;}if(command.Action==ViewportAction.SnapCursor&&Inside(p)&&envelope.Source.Count>0){long i=envelope.Source.LowerBound(TimeAtPixel(p.X));i=Math.Min(i,envelope.Source.Count-1);if(i>0&&IsLeftNearest(envelope.Source.GetTimeOffset(i-1),envelope.Source.GetTimeOffset(i),TimeAtPixel(p.X)))i--;p=new(ProjectX(envelope.Source.GetTimeOffset(i)),p.Y);if(!Finite(p))return ViewportOutcome.InvalidInput;}if(!CursorVisible||p!=CursorPosition){CursorVisible=true;CursorPosition=p;Revision++;}return ViewportOutcome.Success;}
  if(command.Action is ViewportAction.Undo or ViewportAction.Redo){var from=command.Action==ViewportAction.Undo?undo:redo;var to=command.Action==ViewportAction.Undo?redo:undo;ref int n=ref(command.Action==ViewportAction.Undo?ref undoCount:ref redoCount);ref int m=ref(command.Action==ViewportAction.Undo?ref redoCount:ref undoCount);if(n==0)return ViewportOutcome.HistoryEmpty;Push(to,ref m,state);state=from[--n];follow=false;Revision++;return ViewportOutcome.Success;}
  switch(command.Action){
   case ViewportAction.Reset:try{next=Fit(envelope);}catch(ArgumentOutOfRangeException){return ViewportOutcome.InvalidInput;}follow=true;break;
   case ViewportAction.Pan:if(!Finite(command.Position))return ViewportOutcome.InvalidInput;next=state with{Start=state.Start-(command.Position.X/Math.Max(1,Width))*state.Span,Center=state.Center+(command.Position.Y/Math.Max(1,Height))*state.VoltageSpan};break;
   case ViewportAction.Zoom:if(!Finite(command.Position)||!double.IsFinite(command.Value)||command.Value<=0)return ViewportOutcome.InvalidInput;double span=state.Span/command.Value;next=state with{Start=TimeAtPixel(command.Position.X)-(command.Position.X/Math.Max(1,Width))*span,Span=span};break;
   case ViewportAction.BoxZoom:case ViewportAction.BoxSelect:
    if(command.End is not {} end||!Finite(command.Position)||!Finite(end)||Width==0||Height==0)return ViewportOutcome.InvalidInput;
    double left=Math.Min(command.Position.X,end.X),right=Math.Max(command.Position.X,end.X),top=Math.Min(command.Position.Y,end.Y),bottom=Math.Max(command.Position.Y,end.Y);
    if(right<=left||bottom<=top)return ViewportOutcome.InvalidInput;
    if(command.Action==ViewportAction.BoxSelect)next=state with{SelectionStart=TimeAtPixel(left),SelectionEnd=TimeAtPixel(right)};
    else next=state with{Start=TimeAtPixel(left),Span=((right-left)/Width)*state.Span,Center=state.Center+((Height/2.0-(top+bottom)/2)/Height)*state.VoltageSpan,VoltageSpan=((bottom-top)/Height)*state.VoltageSpan};break;
   default:return ViewportOutcome.InvalidInput;
  }
  if(!Valid(next))return ViewportOutcome.InvalidInput;
  if(next!=state){Push(undo,ref undoCount,state);redoCount=0;state=next;Revision++;}if(command.Action!=ViewportAction.Reset)follow=false;return ViewportOutcome.Success;
 }
 /// <summary>Copies a complete cached publication; insufficient output stays untouched.</summary>
 public bool TryWritePrimitives(Span<Primitive> output,out int count)
 {
  Check();count=0;if(preparedRevision!=Revision)Prepare();if(output.Length<preparedCount)return false;geometry.AsSpan(0,preparedCount).CopyTo(output);count=preparedCount;return true;
 }
 private void Prepare()
 {
  long started=System.Diagnostics.Stopwatch.GetTimestamp();preparedCount=0;
  if(Width>0&&Height>0){var clip=new Vector4(0,0,Width,Height);for(int x=0;x<Width;x+=64)Add(Primitive.Line(x,0,x,Height,1,new(.12f,.15f,.19f,1),clip));for(int y=0;y<Height;y+=64)Add(Primitive.Line(0,y,Width,y,1,new(.12f,.15f,.19f,1),clip));
   var source=envelope.Source;long start=source.LowerBound(state.Start),end=source.LowerBound(state.Start+state.Span);long first=Math.Max(0,start-1),last=Math.Min(source.Count,end+1);
   if(last-first<=Width&&last>first){int n=(int)(last-first);source.CopySamples(first,raw.AsSpan(0,n));for(int i=0;i<n;i++){if(double.IsNaN(raw[i])){double unknownX=ProjectX(source.GetTimeOffset(first+i));if(unknownX>=0&&unknownX<Width)Add(Primitive.Rectangle((float)unknownX,Math.Max(0,Height-4),1,Math.Min(4,Height),UnknownColor,clip));continue;}double x=ProjectX(source.GetTimeOffset(first+i)),y=ProjectY(raw[i]);if(x>=0&&x<Width&&y>=0&&y<Height)Add(Primitive.Circle((float)x,(float)y,.65f,TraceColor,clip));if(i>0&&!double.IsNaN(raw[i-1]))WorldLine(source.GetTimeOffset(first+i-1),raw[i-1],source.GetTimeOffset(first+i),raw[i],clip);}}
   else for(int x=0;x<Width;x++){long a=source.LowerBound(TimeAtPixel(x)),b=source.LowerBound(TimeAtPixel(x+1));if(b<=a)continue;var bucket=envelope.Query(a,b);if(!double.IsNaN(bucket.Minimum)&&bucket.Maximum>=state.Center-state.VoltageSpan/2&&bucket.Minimum<=state.Center+state.VoltageSpan/2){double low=ProjectY(Math.Clamp(bucket.Minimum,state.Center-state.VoltageSpan/2,state.Center+state.VoltageSpan/2)),high=ProjectY(Math.Clamp(bucket.Maximum,state.Center-state.VoltageSpan/2,state.Center+state.VoltageSpan/2));Line(x+.5,low,x+.5,high,TraceColor,clip);}if(bucket.UnknownCount>0)Add(Primitive.Rectangle(x,Math.Max(0,Height-4),1,Math.Min(4,Height),UnknownColor,clip));}
   if(state.SelectionStart is {} sa&&state.SelectionEnd is {} sb){double x1=Math.Clamp(ProjectX(sa),0,Width),x2=Math.Clamp(ProjectX(sb),0,Width);Add(Primitive.Rectangle((float)x1,0,(float)Math.Max(0,x2-x1),Height,new(1,.8f,0,.12f),clip));}
   if(CursorVisible&&Inside(CursorPosition)){Add(Primitive.Line((float)CursorPosition.X,0,(float)CursorPosition.X,Height,1,Vector4.One,clip));Add(Primitive.Line(0,(float)CursorPosition.Y,Width,(float)CursorPosition.Y,1,Vector4.One,clip));}
  }
  preparedRevision=Revision;PreparedFrames++;PreparationMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
 }
 private void WorldLine(double x0,double y0,double x1,double y1,Vector4 clip)
 {
  // Clip in world space before division by a potentially tiny view span. Boundary
  // coordinates are assigned exactly, avoiding cancellation of nearly equal t values.
  double left=state.Start,right=state.Start+state.Span,low=state.Center-state.VoltageSpan/2,high=state.Center+state.VoltageSpan/2;
  for(int attempt=0;attempt<8;attempt++)
  {
   int a=OutCode(x0,y0,left,right,low,high),b=OutCode(x1,y1,left,right,low,high);
   if((a|b)==0){Line(ProjectX(x0),ProjectY(y0),ProjectX(x1),ProjectY(y1),TraceColor,clip);return;}
   if((a&b)!=0)return;
   int code=a!=0?a:b;double x,y;
   if((code&8)!=0){y=high;x=Interpolate(x0,x1,Fraction(y0,y1,high));}
   else if((code&4)!=0){y=low;x=Interpolate(x0,x1,Fraction(y0,y1,low));}
   else if((code&2)!=0){x=right;y=Interpolate(y0,y1,Fraction(x0,x1,right));}
   else{x=left;y=Interpolate(y0,y1,Fraction(x0,x1,left));}
   if(!double.IsFinite(x)||!double.IsFinite(y))throw new InvalidOperationException("Unrepresentable clipped segment.");
   if(a!=0){x0=x;y0=y;}else{x1=x;y1=y;}
  }
  throw new InvalidOperationException("Waveform clipping failed to progress.");
 }
 // Halving only overflowed differences preserves tiny spans on the ordinary path.
 // Compare with the exact real midpoint of represented binary64 endpoints. Magnitude-ordered FastTwoSum
 // retains the rounding residual, including an odd subnormal sum halved between
 // representable values. A query exactly on the true midpoint selects the right.
 private static bool IsLeftNearest(double a,double b,double query)
 {
  var(midpoint,residual)=NearestMidpoint(a,b);
  return query<midpoint||(query==midpoint&&residual>0);
 }
 // For finite endpoints, returns m and r such that a+b = 2*m+r in exact real arithmetic.
 // This private numeric contract is independently checked with integer dyadic units.
 private static (double Midpoint,double Residual) NearestMidpoint(double a,double b)
 {
  double sum=a+b,midpoint,residual;
  if(double.IsFinite(sum))
  {
   double error=SumResidual(a,b,sum);
   midpoint=sum/2;
   residual=((sum-midpoint)-midpoint)+error;
  }
  else
  {
   // Overflow requires same-sign large endpoints, so both halves are exact normal values.
   double halfA=a/2,halfB=b/2;midpoint=halfA+halfB;
   residual=2*SumResidual(halfA,halfB,midpoint);
  }
  return(midpoint,residual);
 }
 // FastTwoSum requires magnitude ordering. Unlike unrestricted TwoSum it cannot
 // spuriously overflow after a finite first sum (Boldo et al., TOMS44(1), Theorem5.1).
 private static double SumResidual(double a,double b,double sum)
  =>Math.Abs(a)>=Math.Abs(b)?b-(sum-a):a-(sum-b);
 // Halving only overflowed differences preserves tiny spans on the ordinary path.
 private static double Fraction(double a,double b,double boundary) => double.IsFinite(b-a) ? (boundary-a)/(b-a) : (boundary/2-a/2)/(b/2-a/2);
 private static double Interpolate(double a,double b,double t) => double.IsFinite(b-a) ? a+(b-a)*t : a*(1-t)+b*t;
 private static int OutCode(double x,double y,double left,double right,double low,double high)
  =>(x<left?1:x>right?2:0)|(y<low?4:y>high?8:0);
 private void Line(double x0,double y0,double x1,double y1,Vector4 color,Vector4 clip)
 {
  // Liang-Barsky in rebased doubles; only the clipped segment enters the float wire format.
  if(!double.IsFinite(x0)||!double.IsFinite(y0)||!double.IsFinite(x1)||!double.IsFinite(y1))return;
  double dx=x1-x0,dy=y1-y0,t0=0,t1=1;
  if(!Edge(-dx,x0,ref t0,ref t1)||!Edge(dx,Width-x0,ref t0,ref t1)||!Edge(-dy,y0,ref t0,ref t1)||!Edge(dy,Height-y0,ref t0,ref t1))return;
  Add(Primitive.Line((float)(x0+t0*dx),(float)(y0+t0*dy),(float)(x0+t1*dx),(float)(y0+t1*dy),1,color,clip));
 }
 private static bool Edge(double p,double q,ref double a,ref double b){if(p==0)return q>=0;double r=q/p;if(p<0){if(r>b)return false;a=Math.Max(a,r);}else{if(r<a)return false;b=Math.Min(b,r);}return true;}
 private double ProjectX(double offset)=>(offset-state.Start)/state.Span*Width;
 private double ProjectY(double value)=>(state.Center-value)/state.VoltageSpan*Height+Height/2.0;
 private bool Inside(WorldPoint p)=>p.X>=0&&p.Y>=0&&p.X<Width&&p.Y<Height;
 private static bool Finite(WorldPoint p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y);
 private static bool Valid(State s)=>double.IsFinite(s.Start)&&double.IsFinite(s.Span)&&s.Span>0&&double.IsFinite(s.Start+s.Span)&&s.Start+s.Span>s.Start&&double.IsFinite(s.Center)&&double.IsFinite(s.VoltageSpan)&&s.VoltageSpan>0&&double.IsFinite(s.Center-s.VoltageSpan/2)&&double.IsFinite(s.Center+s.VoltageSpan/2)&&s.Center+s.VoltageSpan/2>s.Center-s.VoltageSpan/2&&(!s.SelectionStart.HasValue||double.IsFinite(s.SelectionStart.Value))&&(!s.SelectionEnd.HasValue||double.IsFinite(s.SelectionEnd.Value));
 private static State Fit(IAnalogEnvelope data)
 {
  var source=data.Source;if(source.Count==0)return new(0,1,0,2);
  double start=source.GetTimeOffset(0),last=source.GetTimeOffset(source.Count-1);
  double step=source.Count>1?(last-start)/(source.Count-1):1;
  double span=last-start+(step>0?step:1);
  var extrema=data.Query(0,source.Count);double center=0,range=2;
  if(!double.IsNaN(extrema.Minimum))
  {
   double actualRange=extrema.Maximum-extrema.Minimum;
   center=actualRange==0?extrema.Minimum:NearestMidpoint(extrema.Minimum,extrema.Maximum).Midpoint;
   if(actualRange>0)
   {
    // Nonconstant signals use their measured range, independent of absolute DC level.
    // Preserve padding when the rounded center is an endpoint; isolated samples
    // must stay inside the half-open physical viewport, including subnormal data.
    double required=2*Math.Max(center-extrema.Minimum,extrema.Maximum-center);
    double paddedRequired=required*1.1;
    if(paddedRequired<=required)paddedRequired=Math.BitIncrement(required);
    range=Math.Max(actualRange*1.1,Math.Max(2*double.Epsilon,paddedRequired));
   }
   else range=center==0?2:Math.Max(Math.Abs(center)*.1,2*double.Epsilon);
  }
  // Overflowing padding or unrepresentable time extents are rejected atomically by callers.
  var result=new State(start,span,center,range);
  if(!Valid(result))throw new ArgumentOutOfRangeException(nameof(data),"Extents cannot be represented by a finite double camera.");
  return result;
 }
 private void Add(Primitive primitive){if(!primitive.IsValid)throw new InvalidOperationException("Invalid prepared waveform geometry.");if(preparedCount==geometry.Length)throw new InvalidOperationException("Bounded waveform geometry exhausted.");geometry[preparedCount++]=primitive;}
 private static void Push(State[] stack,ref int count,State item){if(count==stack.Length){Array.Copy(stack,1,stack,0,--count);}stack[count++]=item;}
 private void Check(){if(Environment.CurrentManagedThreadId!=owner)throw new InvalidOperationException("Waveform controller requires its owner thread.");}
}
