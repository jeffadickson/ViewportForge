using ViewportForge.Core;
using ViewportForge.Rendering;
using Xunit;

public class ArchitectureTests
{
    [Fact] public void CoreAndRenderingHaveNoUiOrBackendDependency()
    {
        foreach (var assembly in new[] { typeof(Camera2D).Assembly, typeof(IRenderBackend).Assembly })
            foreach (var dependency in assembly.GetReferencedAssemblies())
                // netstandard is a BCL facade introduced by instrumentation as well as
                // older package contracts; it is not a UI/backend dependency.
                Assert.True(dependency.Name!.StartsWith("System", StringComparison.Ordinal) || dependency.Name is "ViewportForge.Core" or "netstandard",
                    $"Unexpected dependency {dependency.Name}");
    }
}
