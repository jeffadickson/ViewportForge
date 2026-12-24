# ADR-0001: Retire surface and ownership risks before production APIs
Status: Accepted for the initial feasibility phase, 2026-12-03.
Context: The mission needs a .NET engineering subsystem, not a new general UI engine.
Decision: Keep executable spikes under experiments. Do not create empty production
projects. Core production code will have no Avalonia or backend dependencies.
Alternatives: build full framework immediately; wrap an existing plotting application.
Consequences: No M2 interface stability is promised. Existing plotting products remain
valid choices for consumers whose requirements they satisfy. Deep survey remains open.
Evidence: research/survey.md, architecture/initial-design.md, SurfaceProbe runs.