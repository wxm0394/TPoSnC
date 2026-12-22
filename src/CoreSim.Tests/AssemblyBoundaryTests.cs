using System.Reflection;
using Xunit;

namespace SilverCopper.CoreSim.Tests;

/// <summary>
/// Gate test: the CoreSim assembly's reference closure must not contain any
/// assembly whose name starts with "Godot". This proves the headless core
/// does not load the Godot engine.
/// </summary>
public class AssemblyBoundaryTests
{
    [Fact]
    public void CoreSim_ReferenceClosure_ContainsNoGodotAssembly()
    {
        var coreSim = typeof(SilverCopper.CoreSim.Currency.MassMg).Assembly;

        var closure = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<AssemblyName>();
        foreach (var name in coreSim.GetReferencedAssemblies())
        {
            queue.Enqueue(name);
        }

        while (queue.Count > 0)
        {
            var name = queue.Dequeue();
            if (!closure.Add(name.FullName))
            {
                continue;
            }

            if (name.Name!.StartsWith("Godot", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail($"CoreSim references Godot assembly: {name.Name}");
            }

            try
            {
                var asm = Assembly.Load(name);
                foreach (var nested in asm.GetReferencedAssemblies())
                {
                    queue.Enqueue(nested);
                }
            }
            catch
            {
                // A framework assembly that cannot be loaded is not a Godot assembly.
            }
        }
    }
}
