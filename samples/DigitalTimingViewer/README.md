# Digital timing viewer

Native Avalonia sample over ViewportForge.Data, Waveforms and the shared Skia/WebGPU
hosts. Time is signed 64-bit integer ticks with caller-defined units. The viewer
prints exact ticks and an Int128 B-minus-A measurement; it does not infer seconds.
Known, unknown X and high-impedance Z states remain distinct.

From a checkout whose directory exists:

```powershell
if (!(Test-Path -LiteralPath 'samples/DigitalTimingViewer' -PathType Container)) { throw 'Missing sample' }
dotnet run --project samples/DigitalTimingViewer -c Release -- --events 10000 --width 8
dotnet run --project samples/DigitalTimingViewer -c Release -- --gpu --events 10000 --width 8
```

Skia is the default. `--gpu` requires Windows and a compatible native WebGPU adapter;
physical-GPU execution is opt-in. `--events N` accepts 128 through 1000000 generated
records; `--width N` accepts 1 through 64 bits. Generated events start near long.MinValue,
advance 10 ticks per event, and include all-X/all-Z buses. `--smoke` runs interactive
commands and a resize, waits for frame progress and exits. `--mcp` serves the13 typed
`timing.*` commands over stdin/stdout; EOF closes the window. Smoke and MCP are
mutually exclusive. MCP stdout is protocol-only; diagnostics go to stderr.

`--mapped FILE` opens an existing canonical little-endian stream of 32-byte records:
Int64 tick, UInt64 ones, UInt64 unknown, UInt64 high-impedance. Supply the correct
`--width`; the file contains no width or tick-unit metadata. Records must already
have strictly ascending ticks, valid pairwise-disjoint masks and different adjacent
values. No VCD/FST parsing or canonical rewrite is performed. The mapped sample's
inclusive extent ends at the final record's tick; it does not invent a held tail
beyond that tick. The reusable mapped-source API can accept an explicit later extent.
Mapped input overrides generated data; `--events` remains validated but is not used.

Wheel zooms time; middle/right drag pans; click sets A; Ctrl-click sets B;
Shift-drag sets both; Alt snaps the inspection cursor to a transition; R fits;
Ctrl+Z/Y traverses history. Help/status have stable single-line height and may clip
at narrow widths; full engineering annotations are drawn in the viewport.

Queue completion and CPU preparation timings are not monitor latency measurements.
This sample and its smoke results do not qualify a 120 Hz presentation claim.

Window close cancels and observes loading, MCP and smoke work before ending the desktop
lifetime. Mapped validation/index construction finishes its current operation before
shutdown completes. Test-only VIEWPORTFORGE_SHUTDOWN_TRACE=1 emits worker/drain
diagnostics on stderr; stdout stays protocol-only in MCP mode.
