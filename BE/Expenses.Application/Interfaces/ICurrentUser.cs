namespace Expenses.Application.Interfaces;

/// <summary>
/// The user a request acts as, for its whole duration (add-users D4). Each host supplies it: the
/// HTTP host from the signed-in Google identity, or the first administrator when sign-in is off in
/// Development; the MCP host from the key it was given. Use cases read it rather than taking an
/// owner as an argument, so that no adapter can choose whose ledger it touches.
/// </summary>
public interface ICurrentUser
{
    /// <exception cref="InvalidOperationException">No user has been established for this request.</exception>
    int Id { get; }

    /// <summary>The address the user is known by to their family (add-families D3).</summary>
    /// <exception cref="InvalidOperationException">No user has been established for this request.</exception>
    string Email { get; }

    /// <exception cref="InvalidOperationException">No user has been established for this request.</exception>
    bool IsAdmin { get; }

    /// <summary>The family whose purchases the user may read, or null (add-families D1).</summary>
    /// <exception cref="InvalidOperationException">No user has been established for this request.</exception>
    int? FamilyId { get; }
}
