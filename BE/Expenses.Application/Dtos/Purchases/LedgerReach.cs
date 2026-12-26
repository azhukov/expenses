using Expenses.Domain.Entities;

namespace Expenses.Application.Dtos;

/// <summary>
/// The users whose purchases a read may return, with the address each is known by (add-families D2).
/// Only <see cref="Services.LedgerReaches"/> makes one, from the caller and their family, so a query
/// that takes a reach cannot be handed anybody else's ledger.
/// </summary>
public sealed class LedgerReach
{
    private readonly IReadOnlyDictionary<int, string> _emails;

    internal LedgerReach(int callerId, IReadOnlyDictionary<int, string> emails)
    {
        CallerId = callerId;
        _emails = emails;
        UserIds = [.. emails.Keys];
    }

    public int CallerId { get; }

    public IReadOnlyCollection<int> UserIds { get; }

    public bool IsMine(int userId) => userId == CallerId;

    public string EmailOf(int userId) => _emails[userId];

    public bool IsMine(Purchase purchase) => IsMine(purchase.UserId);

    public string RecordedBy(Purchase purchase) => EmailOf(purchase.UserId);
}
