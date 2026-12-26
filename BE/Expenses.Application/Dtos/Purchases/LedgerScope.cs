namespace Expenses.Application.Dtos;

/// <summary>Whose purchases a read covers. The caller's own unless they ask for more (add-families D3).</summary>
public enum LedgerScope
{
    Mine = 0,

    /// <summary>Every member of the caller's family; only the caller where they are in none.</summary>
    Family = 1,
}
