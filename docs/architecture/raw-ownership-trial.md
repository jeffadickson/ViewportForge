# Raw WebGPU ownership trial — M1 continuation

Keep the managed probe as historical/comparative baseline. Add a separate offscreen
raw FFI path against the existing WebGPUSharp 0.5.8 package, pinned binding commit
92efeb053e7d6e73bb65bfc81e4c75acfdab6766. No new graphics dependency or GUI control.

Acceptance: explicitly release all application-owned native handle references on
normal and partial initialization paths; idempotent disposal; no per-frame managed
wrapper allocation; actual reference pixels and repeated lifecycle execution on
Windows physical GPU and Linux software Vulkan; Native AOT execution. Do not close
VF-OWN-001 globally: presentation, loss and driver-internal reclamation remain open.

Use raw API handles from creation, never borrowed handles from managed wrappers.
One sequential owner controls instance/device/queue/pipeline/target/view. Encoders,
passes and command buffers have lexical ownership. Native completion callbacks use
stable unmanaged state with separate owner/callback references. A timeout relinquishes
the owner reference; a late callback owns cleanup, preventing dangling stack userdata.
Reusable state avoids allocation for successful steady-state queue waits. Only one
pending callback per state is allowed. A never-completed native callback can retain
its state; this is explicitly safer than freeing userdata still owned by the driver.

Steps: (1) test callback-state completion/reuse/late arrival and invalid transitions;
(2) implement raw startup/render/readback and failure cleanup; (3) expose explicit
raw CLI modes; (4) CPU coverage/property/mutation plus opt-in GPU lifecycle/reference
runs; (5) Linux/AOT, source review, bounded evidence and verified local commits.
Do not implement M2 contracts or compositor interop in this slice.
Review corrections: disposal must not register another callback after a failed/pending
wait; the raw probe now faults and skips that registration. Actual non-null abandoned
adapter/device results are exercised before/after owner disposal. Fresh adapters are
required for additional device requests. Shader rejection catches a native validation
exception, not arbitrary adapter/device availability failures. Reference counters track
application references and explicit release calls, not driver memory residency.

Reuse assessment for callback state: use BCL NativeMemory and Interlocked for a
small fixed unmanaged userdata record, not a pool/allocator or general reference-count
framework. A SafeHandle/GCHandle alternative would require an additional managed root
and callback lookup; this trial keeps only its fixed native record alive after the
owner is gone and uses direct pointer callbacks. The two-party protocol is scoped to
exactly-once native callbacks and a sequential owner; arbitrary pointers, duplicate
callbacks and concurrent owner operations are not supported. It is independently
exercised through deterministic schedules and finite concurrent/randomized checks,
not formally proved. Native-memory reclamation still requires independent leak tooling.
