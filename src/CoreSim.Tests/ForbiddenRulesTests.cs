using Xunit;

namespace SilverCopper.CoreSim.Tests;

/// <summary>
/// Gate test: statically scan all .cs source files under src/CoreSim and assert
/// that forbidden patterns (Godot usage, wall-clock time, GUIDs, unseeded Random,
/// and global balance names) never appear.
/// </summary>
public class ForbiddenRulesTests
{
    private static readonly string[] ForbiddenPatterns =
    {
        "using Godot",
        "DateTime.Now",
        "DateTime.UtcNow",
        "Guid.NewGuid()",
        "new Random()",
        "PlayerMoney",
        "Treasury",
        "Credits",
        "Wallet",
        "Balance",
        "playerGold",
        "Gold",
    };

    private static IEnumerable<string> GetCoreSimSourceFiles()
    {
        var root = FindRepositoryRoot();
        var coreSimDir = Path.Combine(root, "src", "CoreSim");
        if (!Directory.Exists(coreSimDir))
        {
            throw new DirectoryNotFoundException($"CoreSim directory not found: {coreSimDir}");
        }

        return Directory.EnumerateFiles(coreSimDir, "*.cs", SearchOption.AllDirectories);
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

        throw new DirectoryNotFoundException("Could not locate repository root.");
    }

    [Fact]
    public void CoreSim_Source_ContainsNoForbiddenPatterns()
    {
        var files = GetCoreSimSourceFiles().ToList();
        Assert.NotEmpty(files);

        var violations = new List<string>();
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                foreach (var pattern in ForbiddenPatterns)
                {
                    if (line.Contains(pattern, StringComparison.Ordinal))
                    {
                        violations.Add($"{Path.GetFileName(file)}:{i + 1}: '{pattern}'");
                    }
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "Forbidden patterns found in CoreSim source:\n" + string.Join("\n", violations));
    }
}
