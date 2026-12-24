# M3 interactive viewport slice implementation plan

> Use superpowers:subagent-driven-development for independent tasks and final review.

Goal: first reusable interactive M3 viewport using approved M2 libraries; not full M3 closure.
Spec: ../specs/2026-12-04-m3-viewport-slice-design.md and original mission.

- [x] UI-independent typed interaction/controller, bounded history, visible geometry and tests.
- [x] Immutable three-frame publication, shared Skia painter and Avalonia adapter with tests.
- [x] InteractiveGallery normal entry point, smoke, Linux visual inspection and AOT.
- [x] Coverage, seeded properties/fuzz, relevant mutation, requirements/evidence, review/commits.

Root owns solution/test project/sample/docs. Interaction worker owns its library/controller
tests. Adapter worker owns Avalonia library, shared Skia painter extraction and frame tests.
Shared API is fixed above. No new dependency except pinned existing Avalonia packages.
Preserve M2 and historical experiment source/evidence. No push or CI dispatch.

Text reuse proof followed under 2026-12-04-m3-text-feasibility.md. Full M3 remains open; see verification/m3-slice-results.md for remaining gates and actual scope.
