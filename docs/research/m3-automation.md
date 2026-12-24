# Optional M3 automation reuse decision — 2026-12-05

Use official ModelContextProtocol.Core **2.4.1**, released 2026-12-04. The verified
current MCP specification is **2026-07-28**; legacy initialize-based 2025-11-25 remains
supported by the SDK. Source inspection and actual SDK-client tests are distinguished:
both versions were executed against the bounded server; the real desktop process
probe uses 2026-07-28. Earlier assumptions about a hand-written legacy-only host were
rejected before implementation.

Primary sources:
[release](https://github.com/modelcontextprotocol/csharp-sdk/releases/tag/v2.4.1),
[SDK source](https://github.com/modelcontextprotocol/csharp-sdk/tree/v2.4.1/src/ModelContextProtocol.Core),
[current specification](https://modelcontextprotocol.io/specification/2026-07-28),
[SDK license](https://github.com/modelcontextprotocol/csharp-sdk/blob/v2.4.1/LICENSE).

The public SDK stream transport's base uses an unbounded private receive channel;
its bounded constructor is internal. Reuse the SDK server, contract serialization,
negotiation and lifecycle over a minimal ITransport that owns framing and admission:
32 outstanding request IDs held through response flush, bounded32 receive channel,
32KiB input/64KiB output and JSON depth16. Reject duplicate properties before dictionary
conversion can erase malformed tool parameters. Async reads wait on work/cancellation;
there is no fixed-interval polling queue. SDK-generated JSON metadata supports Native AOT.

This optional library depends on Interaction, never Avalonia. The sample dispatches onto
the UI owner and calls the existing command registry. Rendering/Core do not reference the
SDK; its abstraction/dependency-injection packages are outside render-critical paths.

Pinned normal lock transitive packages: Microsoft.Extensions.AI.Abstractions10.11.0,
Microsoft.Extensions.Logging.Abstractions10.0.14,
Microsoft.Extensions.DependencyInjection.Abstractions10.0.14. Runtime packages and the
SDK are MIT-licensed .NET/SDK components; preserve notices in a final distribution audit.
Microsoft.NET.ILLink.Tasks10.0.15 is build-only AOT analysis tooling. No cloud endpoint,
model inference, account, credentials or network listener is configured by this host.
The SDK's AI abstraction dependency does not make tool execution a model request.

Alternatives: custom JSON-RPC/MCP would duplicate evolving lifecycle rules; unbounded
SDK stdio would not meet predictable queue ownership; a custom UI-specific registry
would split validation. Keep the adapter small and revisit once the SDK exposes a
public bounded stream transport. This is a concrete bounded reuse proof, not a claim
that all future MCP transports/authentication or protocol features are qualified.
