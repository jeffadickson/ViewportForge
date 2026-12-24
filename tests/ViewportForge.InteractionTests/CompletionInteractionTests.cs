using CsCheck;
using ViewportForge.Core;
using ViewportForge.Interaction;
using Xunit;
namespace ViewportForge.InteractionTests;
public sealed class CompletionInteractionTests
{
 [Fact] public void BoxSelectionAndToggleRestoreAllBitsThroughHistory()
 {
  var c = new ViewportController([new(10,10,10,10,10),new(20,30,30,10,10)],new(default,1));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.BoxSelect,new(0,0),End:new(40,40))));
  Assert.Equal(2,c.SelectedCount); Assert.Equal(20,c.SelectedId);
  int[] ids=[-9]; Assert.False(c.TryCopySelectedIds(ids,out var count)); Assert.Equal(0,count); Assert.Equal(-9,ids[0]);
  c.Execute(new(ViewportAction.ToggleSelect,new(15,15))); Assert.Equal(1,c.SelectedCount);
  c.Execute(new(ViewportAction.Undo,default)); Assert.Equal(2,c.SelectedCount);
  ids=new int[2]; Assert.True(c.TryCopySelectedIds(ids,out count)); Assert.Equal(new[]{10,20},ids);
  c.Execute(new(ViewportAction.Redo,default)); Assert.Equal(1,c.SelectedCount);
 }
 [Fact] public void BoxZoomCentersAndPreservesAspect()
 {
  var c=new ViewportController([],new(default,1)); c.Execute(new(ViewportAction.Resize,new(200,100)));
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.BoxZoom,new(10,10),End:new(30,30))));
  Assert.Equal(5,c.Camera.Scale); Assert.Equal(new WorldPoint(0,10),c.Camera.Origin);
  var revision=c.Revision;
  Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(new(ViewportAction.BoxZoom,new(10,10),End:new(10,30))));
  Assert.Equal(revision,c.Revision); c.Execute(new(ViewportAction.Undo,default)); Assert.Equal(1,c.Camera.Scale);
 }
 [Fact] public void CursorSnapsAtInclusiveRadiusAndStaysOutsideHistory()
 {
  var c=new ViewportController([new(1,20,20,20,20)],new(default,1));
  c.Execute(new(ViewportAction.SnapCursor,new(8,20))); Assert.Equal(new WorldPoint(20,20),c.CursorPosition); Assert.True(c.CursorVisible);
  Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Undo,default)));
  c.Execute(new(ViewportAction.SnapCursor,new(7,20))); Assert.Equal(new WorldPoint(7,20),c.CursorPosition);
  c.Execute(new(ViewportAction.ClearCursor,default)); Assert.False(c.CursorVisible);
 }
 [Fact] public void BoxHalfOpenIntersectionMatchesIntegerOracle()=>Gen.Int[1,100].Sample(x=>
 {
  var c=new ViewportController([new(1,10,10,10,10)],new(default,1));
  c.Execute(new(ViewportAction.BoxSelect,new(0,0),End:new(x,x)));
  Assert.Equal(x>10?1:0,c.SelectedCount);
 },seed:"5646120505001",iter:1000);
 [Fact] public void NewCommandsAllocateNoManagedMemory()
 {
  var c=new ViewportController([new(1,10,10,10,10)],new(default,1));
  void Run(){ c.Execute(new(ViewportAction.BoxSelect,default,End:new(30,30))); c.Execute(new(ViewportAction.ToggleSelect,new(15,15))); c.Execute(new(ViewportAction.Undo,default)); c.Execute(new(ViewportAction.SnapCursor,new(15,15))); }
  for(int i=0;i<100;i++)Run(); var before=GC.GetAllocatedBytesForCurrentThread(); for(int i=0;i<100;i++)Run(); Assert.Equal(0,GC.GetAllocatedBytesForCurrentThread()-before);
 }
 [Fact] public void CompleteSelectionBitsetAndHistoryRemainBounded()
 {
  var scene=Enumerable.Range(0,4096).Select(i=>new WorldRectangle(i,10,10,10,10)).ToArray();
  var c=new ViewportController(scene,new(default,1)); c.Execute(new(ViewportAction.BoxSelect,default,End:new(30,30)));
  Assert.Equal(4096,c.SelectedCount); var ids=new int[4096]; Assert.True(c.TryCopySelectedIds(ids,out var count)); Assert.Equal(4096,count); Assert.Equal(Enumerable.Range(0,4096),ids);
  c.Execute(new(ViewportAction.Reset,default)); Assert.Equal(0,c.SelectedCount);
  c.Execute(new(ViewportAction.Undo,default)); Assert.Equal(4096,c.SelectedCount);
  var primitives=new Primitive[32768]; Assert.True(c.TryWritePrimitives(primitives,out count)); Assert.All(primitives.Take(count),p=>Assert.True(p.IsValid));
  c.Execute(new(ViewportAction.ToggleSelect,new(15,15))); Assert.Equal(4095,c.SelectedCount); Assert.Equal(4094,c.SelectedId);
  Assert.True(c.TryCopySelectedIds(ids,out count)); Assert.Equal(Enumerable.Range(0,4095),ids[..count]);
 }
 [Fact] public void InvalidBoxesAndCursorsPreserveRedo()
 {
  var c=new ViewportController([],new(default,1)); c.Execute(new(ViewportAction.Pan,new(1,0))); c.Execute(new(ViewportAction.Undo,default));
  ViewportCommand[] invalid=[new(ViewportAction.BoxSelect,default),new(ViewportAction.BoxSelect,default,End:new(0,1)),new(ViewportAction.BoxSelect,default,End:new(double.NaN,1)),new(ViewportAction.BoxZoom,default,End:new(double.MaxValue,double.MaxValue)),new(ViewportAction.MoveCursor,new(double.NaN,0)),new(ViewportAction.SnapCursor,new(0,double.PositiveInfinity))];
  var revision=c.Revision; foreach(var command in invalid){Assert.Equal(ViewportOutcome.InvalidInput,c.Execute(command)); Assert.Equal(revision,c.Revision);}
  Assert.Equal(ViewportOutcome.Success,c.Execute(new(ViewportAction.Redo,default)));
 }
 [Fact] public void SnapTieUsesSceneAndCornerOrderAndCrosshairClips()
 {
  var c=new ViewportController([new(1,20,20,20,20)],new(default,1));
  c.Execute(new(ViewportAction.SnapCursor,new(30,20))); Assert.Equal(new WorldPoint(20,20),c.CursorPosition);
  var data=new Primitive[8192]; Assert.True(c.TryWritePrimitives(data,out var count)); Assert.Equal(2,data.Take(count).Count(p=>p.Color==System.Numerics.Vector4.One));
  c.Execute(new(ViewportAction.MoveCursor,new(-1,20))); Assert.True(c.TryWritePrimitives(data,out count)); Assert.DoesNotContain(data.Take(count),p=>p.Color==System.Numerics.Vector4.One);
 } [Fact] public void ToggleRestoresExactMembershipAndPrimaryAcrossRedoExhaustion()
 {
  var c=new ViewportController([new(10,10,10,10,10),new(20,30,30,10,10)],new(default,1));
  c.Execute(new(ViewportAction.BoxSelect,default,End:new(50,50)));
  c.Execute(new(ViewportAction.ToggleSelect,new(15,15))); AssertSelection(c,[20],20);
  c.Execute(new(ViewportAction.Undo,default)); AssertSelection(c,[10,20],20);
  c.Execute(new(ViewportAction.Redo,default)); AssertSelection(c,[20],20);
  Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Redo,default)));
  c.Execute(new(ViewportAction.ToggleSelect,new(35,35))); AssertSelection(c,[],-1);
  c.Execute(new(ViewportAction.ToggleSelect,new(15,15))); AssertSelection(c,[10],10);
 }
 [Fact] public void CursorRevisionNoOpsAndUnsnappedMovementAreIndependentOfHistory()
 {
  var c=new ViewportController([new(1,20,20,20,20)],new(default,1));
  c.Execute(new(ViewportAction.MoveCursor,new(19,20))); Assert.Equal(new WorldPoint(19,20),c.CursorPosition); Assert.True(c.CursorVisible); Assert.Equal(1UL,c.Revision);
  c.Execute(new(ViewportAction.MoveCursor,new(19,20))); Assert.Equal(1UL,c.Revision);
  c.Execute(new(ViewportAction.SnapCursor,new(19,20))); Assert.Equal(new WorldPoint(20,20),c.CursorPosition); Assert.Equal(2UL,c.Revision);
  c.Execute(new(ViewportAction.ClearCursor,default)); Assert.False(c.CursorVisible); Assert.Equal(3UL,c.Revision);
  c.Execute(new(ViewportAction.ClearCursor,default)); Assert.Equal(3UL,c.Revision);
  c.Execute(new(ViewportAction.MoveCursor,new(20,20))); Assert.True(c.CursorVisible); Assert.Equal(4UL,c.Revision);
  Assert.Equal(ViewportOutcome.HistoryEmpty,c.Execute(new(ViewportAction.Undo,default)));
 }
 private static void AssertSelection(ViewportController c,int[] expected,int primary)
 {
  int[] actual=new int[4096]; Assert.True(c.TryCopySelectedIds(actual,out var count)); Assert.Equal(expected,actual[..count]); Assert.Equal(expected.Length,c.SelectedCount); Assert.Equal(primary,c.SelectedId);
 }}
