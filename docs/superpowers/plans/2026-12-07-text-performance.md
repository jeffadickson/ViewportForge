# Text performance implementation plan

Goal: execute and document equivalent local WebGPU/Skia text qualification.
Spec: ../specs/2026-12-07-text-performance.md.

- [x] Implement reusable native qualification tool and focused CPU contract tests;
  preserve production renderer contracts and use existing masks/frames.
- [x] Run RED/GREEN, negative/property checks and coverage; independently review
  workload equivalence, allocation measurement and completion semantics.
- [x] Execute physical paired rounds and untimed pixel comparisons, NativeAOT,
  lifecycle/atlas regression suites and relevant mutation scope. Inspect real preview.
- [x] Record StrictDoc requirements, exact versions/hashes/commands, distributions,
  budget pass/fail, limitations and reuse evidence. Export real StrictDoc/Sphinx.
- [x] Final independent review; small verified local commits. No push/CI dispatch.
