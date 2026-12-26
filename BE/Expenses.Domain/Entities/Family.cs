namespace Expenses.Domain.Entities;

/// <summary>
/// Users who can read each other's purchases (add-families). A name and nothing else: a user names
/// the family they are in by <see cref="Id"/>, and a purchase belongs to a family only because its
/// owner does, so neither is held here.
/// </summary>
public sealed class Family
{
    private Family()
    {
        // EF materialisation.
        Name = null!;
    }

    public int Id { get; private set; }

    /// <summary>Unique without regard to letter case, which only the use case can check.</summary>
    public string Name { get; private set; }

    /// <exception cref="ArgumentException">The name is blank.</exception>
    public static Family Create(string name) => new() { Name = Named(name) };

    /// <summary>The name is only a label, so nothing else changes with it (add-families D10).</summary>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    public void Rename(string name) => Name = Named(name);

    private static string Named(string name)
        => string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("A family requires a name.", nameof(name))
            : name.Trim();
}
