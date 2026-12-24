# ADR-0003: Compare native child hosting with imported-image composition
Status: Provisional, 2026-12-03.
Context: Native children own their swapchains but constrain overlays and clipping.
Decision: Keep a Windows HWND child experiment and a Skia custom-draw experiment;
prefer testing composition import before choosing the production host integration.
Required composition trial: query compositor interop and adapter identity, choose
supported image/semaphore handles, agree format/alpha/color space/origin, allocate
shared textures, import, establish fence ownership, present, resize and release only
after both sides complete. No GPU-to-CPU framebuffer copy on the normal path.
Alternatives: native child only; CPU framebuffer upload; general game-engine host.
Consequences: A native-child success does not prove zero-copy composition, multi-GPU
sharing, cross-platform presentation, DPI transitions or correct focus/input routing.
Device loss and minimization require explicit generation/recovery behavior later.