# ViewportForge development guidance
Preserve the user's canonical development rules. Use C#/.NET 10, Avalonia adapters,
WebGPU feasibility first, Skia baseline, xUnit, CsCheck, BenchmarkDotNet and Stryker.
Keep Core independent of UI/backend packages. M0/M1 are feasibility work; do not
present experimental code as the production rendering foundation.
Keep requirements in real StrictDoc .sdoc files with stable VF identifiers.
Record exact verification commands, source hashes, versions, coverage and limitations.
Physical-GPU tests are opt-in and never count as headless CI qualification.
All frame timings must name whether they measure submission, completion or presentation.
Do not infer zero-copy from API availability or latency from FPS.
Use explicit resource ownership and bounded queues/caches in production work.
Use E: (or CODEX_ARTIFACT_ROOT) for bulk artifacts, unique per run; check directories.
Public CI runs on push and pull request. Keep physical GPU runs manual and isolated from untrusted submissions.
Document native dependencies, license notices and provenance before distribution.
Decision-experiment handoff:
- Read docs/verification/decision-results.md and ADR0005 for the current bounded verdict.
  The shared Windows bridge and waveform slice do not complete M2/M3 or qualify zero-copy.
- Every AOT restore/publish must use a separate RID lock path, for example
  -p:NuGetLockFilePath=locks/packages.win-x64.aot.lock.json, including referenced projects.
  Preserve canonical non-AOT locks and verify normal --locked-mode restore afterward.
- Skia custom draw operations run against immutable published geometry. Never let the
  compositor thread read a UI-owned array that commands rebuild in place.
- Model mutation runs from experiments/EngineeringModel using the root engineering
  configuration; rebuild normal test outputs after any Stryker assembly-restore warning.
- CompositionProbe is Windows/D3D11-specific and has a known SharpGen trim warning.
  Consumer retirement failures may retain resources; do not free live borrowers blindly.
Frame-preparation handoff:
- Read ADR0006 and docs/verification/frame-preparation-results.md. Cursor overlays use
  independent revisions/ranges; camera commands prepare once at the next frame boundary.
- Three CPU geometry slots have one UI producer and retained immutable Skia borrowers.
  Saturation defers publication; disposal must not return live borrowed arrays.
- Leased Skia canvases require explicit local clipping. Status UI updates must be posted
  outside the render pass and coalesced. Wait for capture-ready before smoke screenshots.
- Waveform mutation runs from experiments/SurfaceProbe using ../../waveform-stryker-config.json.
  This is CPU geometry ownership, not completed GPU frame ownership or M2/M3 acceptance.
M2 handoff:
- Public libraries now live under src; read ADR0007, docs/architecture/m2-foundation.md
  and docs/verification/m2-results.md before changes. Do not route them through experiments.
- M2 offscreen foundation is complete; M3 interactive integration and M7 qualification
  remain separate. Physical primitive components are bounded to 8192 after double rebasing;
  float32 clip upper-bound arithmetic is contractual. No absolute engineering float casts.
- Frame tickets identify backend/device incarnation, not resize generation. Three GPU
  regions retire on completion. Keep rollback before submission and terminal loss after
  untracked submission/map failure; never reclaim pending callback userdata early.
- Native GPU tests are opt-in; immutable adapter metadata is exempt from owner dispatch,
  but mutable/render operations are not. Raw driver/native allocations remain unmeasured.
- M2 mutation runs from the target src project with the root m2-*-stryker-config.json.
  Resolve MSBUILD_EXE_PATH to the pinned SDK MSBuild.dll if Buildalyzer selects stale VS.
M3 glyph-cache handoff:
- Read ADR0009 and docs/verification/m3-glyph-results.md. The append-only CPU cache
  and retained Skia annotation path do not implement a WebGPU glyph atlas or close M3.
- Keep Text independent of Avalonia/Skia. Cache cells never overwrite/evict; saturation
  is explicit. TryCopyMask returns compact copies, never borrowed internal storage.
- Use explicit grayscale RenderOptions and integer physical baselines for cached masks.
  Default subpixel glyph coverage was position-dependent; preserve pinned positive Y offsets.
- Provider, control publication and custom operations own independent SkiaTextFrame leases.
  Provider disposal must not invalidate readers. Control mutation/disposal is UI-thread-only.
- Native TextTests use one app/dispatcher process. Reinitializing Avalonia per mutant
  can create false mutation kills; current glyph mutation scope is CPU GlyphTests only.
- Preserve exact Noto Sans/OFL bytes, provenance and published notice copies. Source tag
  is annotated; keep its object SHA distinct from the dereferenced commit. No system fonts.
- Capture-ready alone is insufficient for visual qualification: compare image/client
  extents and inspect the annotation. Oversized 150% windows were partly clipped in WSLg.
M3 integration handoff:
- Read ADR0010 and docs/verification/m3-completion-results.md and m3-completion-evidence.json for current acceptance.
- Windows GPU gallery requires its supportedOS/PerMonitorV2 manifest in managed apphost/AOT.
  MCP admission awaits real layout+frame; native child construction initially has 1x1 bounds.
- MCP stdout is protocol-only; native text trace belongs on stderr. Full state appears once
  in structuredContent, with compact text, so 4096 high-ID selections fit the 64KiB bound.
- Numeric cursor readout converts only inside validated physical extents; finite offscreen
  positions can overflow Unproject. Label outside/unknown explicitly.
- Physical resize rejection suppresses publication rather than drawing stale dimensions.
  Native frame callbacks/progress posts are attachment-generation scoped; status updates
  post outside rendering. Presentation queue completions are not monitor timestamps.
- Overlaying a source tar onto a Linux build preserves source mtimes. Use Rebuild after
  an overlay, or a fresh native source tree, to prevent stale newer assemblies.
- Allocation regression counters use a no-inline, assertion-free measurement helper.
  Keep strict zero, verify accepted/completed frame progress, and retain an escaping
  allocation control. Comparer initialization can contaminate an inline assertion argument.
- Desktop smoke needs a normal visible GUI launch; forced SW_HIDE is not a valid
  presentation test. Background console helpers can still use hidden console windows.
M4 handoff:
- Read ADR0011 and docs/verification/m4-results.md/m4-evidence.json. Data and Waveforms
  are reusable libraries; the old experimental waveform is historical. CPU hierarchy
  reduction remains default; the f32 compute experiment does not qualify f64 conversion.
- Sources are immutable; callers keep borrowed index/controller sources alive. Keep
  time origin and offsets separate. NaN is unknown, infinity invalid, extrema zero +0.
  Mapped values-only f64 files contain no time metadata; supply interval/origin explicitly.
- Stream sample, retained-block, block-size and admission budgets are independent.
  Success acknowledges commit; cancellation cannot revoke committed data. Historical
  snapshots retain their own metadata, so caller retention adds memory beyond producer budgets.
- Nearest-sample decisions use FastTwoSum midpoint residuals; preserve exact dyadic
  oracle tests. Tiny/adjacent-ULP nonconstant Fit ranges need representable endpoint
  padding, including isolated samples separated by unknowns. Do not restore a fixed
  voltage/DC floor. Clip in world doubles before physical float conversion.
- Skia loaded readiness uses the drawn publication revision, not unrelated counters.
  Progress tokens are attachment-scoped and notify new geometry only, avoiding repaint
  feedback. Pending UI publication transfers source ownership atomically during cancellation.
- Mutation ranges use UTF16 character offsets and recorded LF source hashes. Preserve
  historical scopes/timeouts and targeted survivor rechecks; do not add overlapping scores.
- Native AOT Windows/Linux locks are separate per project. Normal locked restore must
  still pass. ReportGenerator5.6.3 works with ordinary tool restore; adding the install
  --allow-roll-forward flag conflicts with its legacy runtime configuration.

M5 digital handoff:
- Read ADR0012, m5.sdoc and docs/verification/m5-results.md before extending digital
  storage/controller semantics. Int64 ticks are never absolute shader floats or JSON
  numbers. Use Int128 for exclusive ends and signed measurement deltas.
- Digital mapped records are canonical32-byte little-endian tick/one/X/Z masks.
  Library inclusive extent is explicit; the sample uses its final event tick.
  Indexes borrow sources. External mutation outside file sharing is not qualified.
- Preserve exact snapped ticks independently of screen projection. Camera/resize
  changes invalidate the snap override; measurementA/B retain exact values.
- Stable-height native help/status is necessary for exact physical viewport resize.
  Wait for loaded geometry/frame progress. Never count an earlier empty frame.
- M5 mutation configs scope UTF16 offsets in LF production sources. Rerun source
  hashes after semantic edits; interrupted or superseded campaigns are not final scores.
- DigitalDataProbe owns an independent bounded canonical-file oracle; its query
  timings exclude geometry/GPU/display.100M fixture payload is3.2GB, not a managed array.

Text performance handoff:
- Read docs/performance/text-qualification.md and verification/text-performance-results.md
  before text performance claims. Native Skia blobs are a secondary reference, not
  a production adapter replacement. Current Skia GPU per-image cost is not Skia's limit.
- Rendering p99 met the local120Hz budget for tested WebGPU text cases, but a13.91ms
  worst frame occurred. CPU shaping/publication still allocates; retained-frame0bytes
  is current-thread scope. BDN0.15.8 uses process-total allocation counters.
- Timed sources were frozen and checked. The later preview-only gate correction has
  separate managed/AOT lifecycle evidence; do not relabel it as a new full timing run.
- Use one shared native Skia typeface per case for cached text-blob references.
  Keep borrowed GRContext use/disposal on the compositor owner. Preview publication,
  drawing and retirement need the same short gate; never hold it around profiling.
- Native quick profiles are functional checks (3warmups/8samples), not qualification.
  Full profiles record adaptive12..240samples; low-count p99 can equal observed worst.
