namespace Expenses.Domain.Entities;

/// <summary>
/// Someone the ledger admits (add-users). Deliberately thin: an email address, whether they manage
/// other users, the hash of the key an assistant uses to act as them, and the family they are in. Nothing else about a person
/// is stored. Purchases name their owner by <see cref="Id"/>; a user holds no collection of them,
/// because nothing reads a ledger through its owner.
/// </summary>
public sealed class User
{
    private User()
    {
        // EF materialisation.
        Email = null!;
    }

    public int Id { get; private set; }

    /// <summary>
    /// Lower case, always: Google may spell an address with capitals, and two spellings of one
    /// address must be one user (add-users D1).
    /// </summary>
    public string Email { get; private set; }

    public bool IsAdmin { get; private set; }

    /// <summary>
    /// A one-way hash of the user's MCP key in lower-case hex, never the key itself (add-users D9).
    /// Null until a key is generated.
    /// </summary>
    public string? McpKeyHash { get; private set; }

    /// <summary>
    /// The one family whose purchases this user shares, or null. Theirs belong to it only through this,
    /// so leaving takes them along (add-families D1).
    /// </summary>
    public int? FamilyId { get; private set; }

    /// <summary>Derived, never stored.</summary>
    public bool HasMcpKey => McpKeyHash is not null;

    /// <summary>
    /// A user with this address, trimmed and lower-cased. The address must be one <c>@</c> with
    /// something either side and no whitespace: a check that catches a value typed into the wrong
    /// box, not a validation of mail syntax.
    /// </summary>
    /// <exception cref="ArgumentException">The address is blank or is not an email address.</exception>
    public static User Create(string email, bool isAdmin = false)
        => new()
        {
            Email = NormaliseEmail(email),
            IsAdmin = isAdmin,
        };

    public void GrantAdministrator() => IsAdmin = true;

    /// <summary>
    /// Whether another administrator remains is a question about every user, so the use case asks
    /// it before calling this (add-users D11).
    /// </summary>
    public void RevokeAdministrator() => IsAdmin = false;

    /// <summary>Replaces any family the user was in: nobody is in two (add-families D1).</summary>
    public void JoinFamily(int familyId) => FamilyId = familyId;

    public void LeaveFamily() => FamilyId = null;

    /// <summary>Replaces any previous key, which stops working at once (add-users D9).</summary>
    /// <exception cref="ArgumentException">The hash is blank.</exception>
    public void ReplaceMcpKeyHash(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            throw new ArgumentException("An MCP key requires the hash it is stored as.", nameof(hash));
        }

        McpKeyHash = hash;
    }

    private static string NormaliseEmail(string email)
    {
        string trimmed = email?.Trim() ?? string.Empty;
        int at = trimmed.IndexOf('@', StringComparison.Ordinal);

        bool plausible = at > 0
            && at < trimmed.Length - 1
            && trimmed.IndexOf('@', at + 1) < 0
            && !trimmed.Any(char.IsWhiteSpace);

        return plausible
            ? trimmed.ToLowerInvariant()
            : throw new ArgumentException($"'{trimmed}' is not an email address.", nameof(email));
    }
}
