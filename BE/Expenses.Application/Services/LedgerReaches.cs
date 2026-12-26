using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;

namespace Expenses.Application.Services;

/// <summary>
/// Whose purchases the caller may read (add-families D2). The members are read afresh each time, so
/// joining or leaving a family takes effect on the next request.
/// </summary>
public sealed class LedgerReaches(ICurrentUser currentUser, IUserRepository users)
{
    public LedgerReach Mine => new(
        currentUser.Id,
        new Dictionary<int, string> { [currentUser.Id] = currentUser.Email });

    /// <summary>The caller and everyone in their family; the caller alone where they are in none.</summary>
    public async Task<LedgerReach> Family(CancellationToken cancellationToken = default)
    {
        if (currentUser.FamilyId is not { } family)
        {
            return Mine;
        }

        var emails = (await users.ListMembers(family, cancellationToken)).ToDictionary(user => user.Id, user => user.Email);

        // The caller always reaches their own, even if they were taken out of the family since this
        // request began.
        emails[currentUser.Id] = currentUser.Email;

        return new LedgerReach(currentUser.Id, emails);
    }

    public async Task<LedgerReach> For(LedgerScope scope, CancellationToken cancellationToken = default)
        => scope is LedgerScope.Family ? await Family(cancellationToken) : Mine;
}
