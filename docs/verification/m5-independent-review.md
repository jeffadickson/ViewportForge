# M5 independent numerical/domain review

Simulated independent source review of DigitalWaveformController and DigitalCommandJson,
plus executed independent regression tests. No real external expert participated.

## Finding

P1: SnapCursor discarded its exact transition tick after projecting to a physical
coordinate. InspectCursor then quantized that coordinate and converted it back to a
tick. On a full signed Int64 domain, long.MaxValue projects to the right-exclusive
edge and inspection becomes null. On an ordinary million-tick extent, transition
12345 projected/quantized back to12344, returning the preceding held value.

Reproductions are retained in DigitalIndependentTests.cs:
SnapPreservesExactTransitionAtFullSignedRightEndpoint and
SnapInspectionDoesNotRoundBackToPrecedingHeldState. Both were observed failing before
the controller owner's fix: expected long.MaxValue yielded null, expected12345 yielded12344.
The controller owner and parent were notified. Owner fixed the exact snapped tick retention; independent rerun passed all three tests.

## Additional checks

The independent signed measurement delta and8192x8192 single-tick X/Z geometry test
passed. Source inspection found no additional demonstrated defect in full-range
Int128 camera arithmetic, atomic rejected zoom/pan, empty dimensions, primitive
budget32768, dense pulse state-presence handling, exact string ticks/delta JSON,
or explicit X/Z values. Source inspection is not execution coverage.

Known constant bus values share the same bus outline; caller formatted labels and
inspection provide their value. No claim of per-bit detailed bus text rendering is
made by this review. Snap targets may be outside the current viewport; source state
and exact selected tick must remain meaningful without inverse floating projection.

Command used (SDK10.0.404):

```powershell
$run=Get-Content -LiteralPath '.run-path'
if(!(Test-Path -LiteralPath $run -PathType Container)){throw 'Missing run'}
dotnet test tests/ViewportForge.WaveformTests --artifacts-path "$run/m5-data-independent-build" --filter FullyQualifiedName~DigitalIndependentTests --no-restore
```

Initial independent result:2failed,1passed,0skipped. After the owner fix, the same
command passed3tests,0failed,0skipped. This remains a focused review result,
not an acceptance or full-suite result.
