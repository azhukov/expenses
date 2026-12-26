using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>
/// Who may use the ledger, and each user's own MCP key (add-users D11). Managing users is for
/// administrators, and the check is made here rather than by an adapter's policy, so that no front
/// door can offer it without the rule (D1). Only the HTTP interface exposes these use cases.
/// </summary>
public sealed class UserService(
    IUserRepository users,
    IPurchaseRepository purchases,
    IFamilyRepository families,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    /// <summary>The caller's own account, never the key itself.</summary>
    public async Task<AccountView> Me(CancellationToken cancellationToken = default)
    {
        var user = await Current(cancellationToken);

        return AccountView.Of(user, await FamilyOf(user, cancellationToken));
    }

    /// <summary>
    /// A new key for the caller, replacing any previous one, which stops working at once. The answer is
    /// the only time the key is revealed: only its hash is stored (D9).
    /// </summary>
    public async Task<McpKeyView> RegenerateMcpKey(CancellationToken cancellationToken = default)
    {
        var user = await Current(cancellationToken);

        string key = McpKeys.Generate();
        user.ReplaceMcpKeyHash(McpKeys.Hash(key));
        await unitOfWork.SaveChanges(cancellationToken);

        return new McpKeyView(key);
    }

    public async Task<IReadOnlyList<UserView>> List(CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        var named = (await families.List(cancellationToken)).ToDictionary(family => family.Id, FamilyReference.Of);

        return [.. (await users.List(cancellationToken))
            .Select(user => UserView.Of(user, user.FamilyId is { } family ? named[family] : null))];
    }

    /// <summary>Admits an address as a user who is not an administrator.</summary>
    public async Task<UserView> Add(string? email, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        User user;

        try
        {
            user = User.Create(email ?? string.Empty);
        }
        catch (ArgumentException exception)
        {
            throw ExpensesException.For(
                ApplicationErrors.UserEmailInvalid,
                exception.Message,
                ("email", email));
        }

        if (await users.FindByEmail(user.Email, cancellationToken) is not null)
        {
            throw ExpensesException.For(
                ApplicationErrors.UserExists,
                $"{user.Email} is already a user.",
                ("email", user.Email));
        }

        await users.Add(user, cancellationToken);
        await unitOfWork.SaveChanges(cancellationToken);

        return UserView.Of(user, family: null);
    }

    /// <summary>
    /// Puts a user in a family, moves them to another, or with null takes them out. Their purchases go
    /// with them, past ones included, because a purchase belongs to a family only through its owner
    /// (add-families D1).
    /// </summary>
    public async Task<UserView> SetFamily(int id, int? familyId, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        var user = await Require(id, cancellationToken);

        if (familyId is { } joined)
        {
            var family = await families.Require(joined, cancellationToken);
            user.JoinFamily(family.Id);
        }
        else
        {
            user.LeaveFamily();
        }

        await unitOfWork.SaveChanges(cancellationToken);

        return UserView.Of(user, await FamilyOf(user, cancellationToken));
    }

    /// <summary>
    /// Grants or revokes administrator. Revoking the last administrator is refused, the caller
    /// included: a ledger nobody can manage cannot be recovered from the HTTP interface.
    /// </summary>
    public async Task<UserView> SetAdministrator(int id, bool isAdmin, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        return await unitOfWork.InTransaction(
            async cancellation =>
            {
                var user = await Require(id, cancellation);

                if (isAdmin)
                {
                    user.GrantAdministrator();
                }
                else if (user.IsAdmin)
                {
                    await RequireAnotherAdministrator(user, cancellation);
                    user.RevokeAdministrator();
                }

                await unitOfWork.SaveChanges(cancellation);
                return UserView.Of(user, await FamilyOf(user, cancellation));
            },
            cancellationToken);
    }

    /// <summary>
    /// Removes a user and their key. Refused while they own any purchase, since a ledger is never
    /// deleted as a side effect, and refused for the last administrator.
    /// </summary>
    public async Task Delete(int id, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        await unitOfWork.InTransaction(
            async cancellation =>
            {
                var user = await Require(id, cancellation);

                int owned = await purchases.Count(user.Id, cancellation);

                if (owned > 0)
                {
                    throw ExpensesException.For(
                        ApplicationErrors.UserOwnsPurchases,
                        $"{user.Email} owns {owned} purchases, so cannot be deleted.",
                        ("id", user.Id),
                        ("purchaseCount", owned));
                }

                if (user.IsAdmin)
                {
                    await RequireAnotherAdministrator(user, cancellation);
                }

                users.Remove(user);
                await unitOfWork.SaveChanges(cancellation);
                return true;
            },
            cancellationToken);
    }

    private void RequireAdministrator()
        => Administration.Require(currentUser, "Only an administrator may manage users.");

    private async Task<FamilyReference?> FamilyOf(User user, CancellationToken cancellationToken)
        => user.FamilyId is { } id && await families.FindById(id, cancellationToken) is { } family
            ? FamilyReference.Of(family)
            : null;

    /// <summary>
    /// The count locks every administrator's row until the transaction ends, so two administrators
    /// stepping down at once cannot both see the other remaining (D11).
    /// </summary>
    private async Task RequireAnotherAdministrator(User leaving, CancellationToken cancellationToken)
    {
        if (await users.CountAdministratorsForUpdate(cancellationToken) <= 1)
        {
            throw ExpensesException.For(
                ApplicationErrors.UserLastAdministrator,
                $"{leaving.Email} is the last administrator. Make someone else an administrator first.",
                ("id", leaving.Id));
        }
    }

    private async Task<User> Require(int id, CancellationToken cancellationToken)
        => await users.FindById(id, cancellationToken)
        ?? throw ExpensesException.For(
            ApplicationErrors.UserNotFound,
            $"There is no user with identifier {id}.",
            ("id", id));

    private async Task<User> Current(CancellationToken cancellationToken)
        => await users.FindById(currentUser.Id, cancellationToken)
        ?? throw ExpensesException.For(
            ApplicationErrors.UserNotFound,
            "The signed-in user no longer exists.",
            ("id", currentUser.Id));
}
