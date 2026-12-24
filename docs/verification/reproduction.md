# Historical initial-campaign reproduction and handoff

For current presentation/upload/scaling trials use m1-reproduction.md and m1-results.md.

Start with README.md and AGENTS.md. Use global.json, locked NuGet restore, the C#
QualificationRunner, and an isolated artifact root. Preserve unknown local work.

The final implementation is 94c4af5. Later commits add dependency lock isolation and
bounded documentation/evidence. Check git status before continuing; do not use old
artifact output as a new test result. source-hashes.json identifies the Windows
campaign inputs and metrics.json records its exact scope.

For Linux, use the exact pinned SDK rather than changing global.json. The completed
trial used a task-local dotnet-install.sh installation of 10.0.404, DOTNET_ROOT/PATH
pointing at that installation, and the normal source global.json. Keep native builds
on native Linux storage. Verify the target directory exists before copying source
or publishing. Use the matching distro C++/unwind runtimes required by ldd; record
versions and licenses. In the available WSL environment, only software Vulkan was
exposed. Run gpu-reference for correctness; gpu-check must fail for AdapterType.CPU.

AOT command parameters: -c Release -r win-x64 (or linux-x64), -p:PublishAot=true,
-p:NuGetLockFilePath=locks/packages.<rid>.aot.lock.json, -p:RestoreLockedMode=true,
--artifacts-path <checked-run>/aot-build, -o <checked-run>/aot-publish.
Run the native executable itself, not dotnet <dll>. Verify normal locked restore still
works after AOT. On Linux set isolated native-library lookup only for the process.

Docs use Python only for required third-party StrictDoc/Sphinx. The working full
package set is docs/tooling-lock.txt. Use a disposable checked NTFS venv on Windows,
pip --no-compile, then strictdoc export and sphinx-build -W. Keep reports/cache in the
checked bulk-artifact run. Do not run simultaneous installers into the same environment.

Do not freeze M2 APIs from these spikes. The managed WebGPU wrappers lack explicit
release; borrowed raw handles must never be manually released behind wrapper ownership.
Use the open requirement IDs and review dispositions to plan the raw-handle and
external-composition experiments. No reusable GUI catalog control was contributed here.
### Physical-GPU Linux workstation commands
With the pinned SDK and matching native runtime prerequisites available, these run
CPU checks and the hardware-gated offscreen probe; Linux desktop hosting is not yet
implemented. Supply an existing native-filesystem checkout path:

```bash
repo=/path/to/ViewportForge
if [ ! -d "$repo" ]; then exit 1; fi
cd "$repo"
if [ ! -f global.json ]; then exit 1; fi
dotnet --version
dotnet restore ViewportForge.slnx --locked-mode
dotnet run --project tools/QualificationRunner -c Release -- --gpu
```

For isolated distro runtime packages, verify the extracted library directory exists
and prefix that final command with LD_LIBRARY_PATH set to it. On Ubuntu 24.04 the
observed packages were libc++1-18, libc++abi1-18 and libunwind-18. A successful
software reference run must never be substituted for the hardware-gated command.
