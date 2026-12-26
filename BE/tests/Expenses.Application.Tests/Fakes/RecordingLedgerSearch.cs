using Expenses.Application.Dtos;
using Expenses.Application.Interfaces;

namespace Expenses.Application.Tests.Fakes;

/// <summary>
/// Records what the use case asked the search port for and answers with nothing. Ranking is the
/// real database's job and is tested against it; what is tested here is which requests are refused
/// before the port is reached, and what the accepted ones ask it for.
/// </summary>
internal sealed class RecordingLedgerSearch : ILedgerSearch
{
    public List<string> Calls { get; } = [];

    public int? LastLimit { get; private set; }

    public Task<IReadOnlyList<ExpenseGroupView>> Groups(
        LedgerReach reach,
        string query,
        DateOnly? from,
        DateOnly? to,
        int limit,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(Groups));
        LastLimit = limit;

        return Task.FromResult<IReadOnlyList<ExpenseGroupView>>([]);
    }

    public Task<IReadOnlyList<ExpenseLineView>> Lines(
        LedgerReach reach,
        IReadOnlyList<string> texts,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(Lines));

        return Task.FromResult<IReadOnlyList<ExpenseLineView>>([]);
    }

    public Task<IReadOnlyList<CategoryMatchView>> Categories(
        string query,
        bool includeInactive,
        int limit,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(nameof(Categories));
        LastLimit = limit;

        return Task.FromResult<IReadOnlyList<CategoryMatchView>>([]);
    }
}
