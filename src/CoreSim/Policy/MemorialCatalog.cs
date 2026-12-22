using System.Collections.Generic;
using System.Text.Json;
using SilverCopper.CoreSim.Data;

namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// A memorial (经世策论) submitted by the player to influence ideology and reputation.
/// </summary>
public sealed class Memorial
{
    public string Id { get; }
    public string Name { get; }
    public string Author { get; }
    public int Year { get; }
    public int IdeologyEffect { get; }
    public int ReputationEffect { get; }
    public string Description { get; }
    public string Content { get; }

    public Memorial(
        string id,
        string name,
        string author,
        int year,
        int ideologyEffect,
        int reputationEffect,
        string description,
        string content)
    {
        Id = id;
        Name = name;
        Author = author;
        Year = year;
        IdeologyEffect = ideologyEffect;
        ReputationEffect = reputationEffect;
        Description = description;
        Content = content;
    }
}

/// <summary>
/// Catalog of historical memorials loaded from data/policy/memorials.json.
/// </summary>
public sealed class MemorialCatalog
{
    private readonly List<Memorial> _memorials = new();

    public IReadOnlyList<Memorial> All => _memorials;

    public static MemorialCatalog Load(string? path = null)
    {
        string file = path ?? DataPaths.FindRepositoryRoot() + "/data/policy/memorials.json";
        string json = File.ReadAllText(file);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var catalog = new MemorialCatalog();
        foreach (var m in root.GetProperty("memorials").EnumerateArray())
        {
            var memorial = new Memorial(
                m.GetProperty("id").GetString()!,
                m.GetProperty("name").GetString()!,
                m.GetProperty("author").GetString()!,
                m.GetProperty("year").GetInt32(),
                m.GetProperty("ideologyEffect").GetInt32(),
                m.GetProperty("reputationEffect").GetInt32(),
                m.GetProperty("description").GetString()!,
                m.GetProperty("content").GetString()!);

            catalog._memorials.Add(memorial);
        }

        return catalog;
    }

    public Memorial? Get(string id)
    {
        return _memorials.FirstOrDefault(m => m.Id == id);
    }

    /// <summary>
    /// Returns memorials available at or before the given year.
    /// </summary>
    public IReadOnlyList<Memorial> GetAvailable(int year)
    {
        return _memorials.Where(m => m.Year <= year).ToList();
    }
}
