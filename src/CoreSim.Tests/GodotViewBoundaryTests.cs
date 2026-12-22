using System.IO;
using Xunit;

namespace SilverCopper.CoreSim.Tests;

/// <summary>
/// Gate test: the Godot View layer must not directly reference CoreSim types.
/// Only src/GodotClient/Bridge/ is allowed to use SilverCopper.CoreSim.*.
/// This test scans all .cs files under src/GodotClient/View/ and asserts
/// they contain no "using SilverCopper.CoreSim" and no "OrderBook" references.
/// </summary>
public class GodotViewBoundaryTests
{
    private static readonly string[] ForbiddenPatterns =
    {
        "using SilverCopper.CoreSim",
        "OrderBook",
    };

    [Fact]
    public void GodotView_Layer_ContainsNoCoreSimReferences()
    {
        var root = FindRepositoryRoot();
        var viewDir = Path.Combine(root, "src", "GodotClient", "View");
        
        if (!Directory.Exists(viewDir))
        {
            // View directory doesn't exist yet - this is fine for now
            return;
        }

        var files = Directory.EnumerateFiles(viewDir, "*.cs", SearchOption.AllDirectories);
        var violations = new List<string>();

        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                foreach (var pattern in ForbiddenPatterns)
                {
                    if (line.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                    {
                        violations.Add($"{file}:{i + 1}: contains forbidden pattern '{pattern}' -> {line.Trim()}");
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not locate the repository root (a directory containing 'data/').");
    }
}
