# Bounded binary32 GPU reduction experiment

This standalone M4 feasibility executable is independent of production rendering/data
libraries. It uses pinned WebGPUSharp 0.5.8 raw handles and the shared NativeCompletion
source. It is not a production GPU hierarchy, f64 qualification, framebuffer readback,
GPU timestamp measurement, monitor presentation measurement, or input latency test.

`CpuReduction` supplies scalar and SIMD binary32 references. `ComputeReducer` owns one
sequential owner-thread device and fixed-size resources. Explicit `Upload` then `Reduce`
separates full upload/dispatch/readback from resident dispatch/readback. Output contains
minimum, maximum, known and unknown counts for exact half-open index bins. NaN is unknown;
infinity is rejected before any upload; signed zero extrema canonicalize to positive zero.
Empty/all-unknown buckets contain NaN extrema. Samples are bounded to 16 million and bins
to 4096. Input ownership stays with the caller; WriteBuffer copies bytes during the call.

GPU code uses one 64-lane workgroup per bin and tree reduction. Integer NaN classification
and monotonic IEEE binary32 ordering preserve subnormal extrema even on devices that flush
floating arithmetic. This computes binary32 min/max; it does not exercise GPU floating
arithmetic or qualify conversion from double engineering values. Bin boundaries use
quotient/remainder arithmetic equivalent to the Int64 CPU products without u32 overflow.
Default device limits are negotiated and checked before buffers/pipeline creation.

Native work is opt-in. In PowerShell, first check the checkout directory exists, then:

```powershell
$checkout=Get-Location
if(!(Test-Path -LiteralPath $checkout -PathType Container)){throw 'Missing checkout'}
$env:VIEWPORTFORGE_NATIVE_GPU_TESTS='1'
dotnet run --project experiments/ReductionProbe -c Release -- --check --benchmark
```

`--check` without that environment variable runs CPU fixtures and partition properties.
Software adapters require explicit `--allow-software` and are labeled nonphysical.
Benchmarks use 100k, 1M and 10M inputs, 4096 bins, 30 warmups and 240 measured samples,
reporting p50/p95/p99/worst, current-thread managed allocation, upload bytes, dispatch
workgroups and zero draw calls. Initialization is separate. Full measurements include
input validation/upload, encoding, completed queue and compact 64KiB result mapping/copy;
resident measurements omit upload. CPU measurements include infinity validation. Opaque
driver allocations and GPU execution timestamps are unmeasured. Compare only these scopes.

Tests live in tests/ViewportForge.ReductionTests. Native tests are skipped without opt-in;
physical adapter classification is enforced. Fault tests cover pre-encode, post-submit
and before-map terminal cleanup. Submitted native references stay owned by the runtime;
callback userdata has independent ownership through the linked NativeCompletion code.
Actual driver-induced timeout/device loss is not fault-injected qualification. CPU
partition/SIMD properties use CsCheck with fixed seeds. CPU-only Stryker runs from this
directory using `dotnet stryker --config-file stryker-config.json --output <checked-run-path>`.
Keep bulk coverage, mutation and benchmark artifacts beneath a checked unique E: run path.
Normal restore locks are committed; no AOT publish was performed for this experiment.

WebGPUSharp and linked source provenance follows the repository dependency/notice policy.
No new redistributed native binary or asset is added by this experiment.
