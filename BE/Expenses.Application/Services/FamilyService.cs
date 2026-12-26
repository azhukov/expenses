using Expenses.Application.Dtos;
using Expenses.Application.Errors;
using Expenses.Application.Interfaces;
using Expenses.Domain.Entities;

namespace Expenses.Application.Services;

/// <summary>
/// The families users can be put in, managed by administrators (add-families D10). Who is in one is
/// <see cref="UserService.SetFamily"/>. Managing a family gives no sight of its purchases: that comes
/// from being in it. Only the HTTP interface exposes these use cases.
/// </summary>
public sealed class FamilyService(
    IFamilyRepository families,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser)
{
    /// <summary>Every family by name, with how many members it has.</summary>
    public async Task<IReadOnlyList<FamilyView>> List(CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        var members = await users.CountMembers(cancellationToken);

        return [.. (await families.List(cancellationToken))
            .Select(family => FamilyView.Of(family, members.GetValueOrDefault(family.Id)))];
    }

    public async Task<FamilyView> Create(string? name, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        var family = Named(name);
        await RequireUnusedName(family, cancellationToken);

        await families.Add(family, cancellationToken);
        await unitOfWork.SaveChanges(cancellationToken);

        return FamilyView.Of(family, memberCount: 0);
    }

    /// <summary>Changes the label alone: members and what they share stay as they are.</summary>
    public async Task<FamilyView> Rename(int id, string? name, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        var family = await families.Require(id, cancellationToken);

        // Checked on a family that is not tracked, so that a refused name is never left on the real one.
        await RequireUnusedName(Named(name), cancellationToken, exceptId: id);
        family.Rename(name!);
        await unitOfWork.SaveChanges(cancellationToken);

        var members = await users.CountMembers(cancellationToken);

        return FamilyView.Of(family, members.GetValueOrDefault(id));
    }

    /// <summary>Refused while anyone is in it, so that nobody stops sharing as a side effect.</summary>
    public async Task Delete(int id, CancellationToken cancellationToken = default)
    {
        RequireAdministrator();

        var family = await families.Require(id, cancellationToken);
        int members = (await users.CountMembers(cancellationToken)).GetValueOrDefault(id);

        if (members > 0)
        {
            throw ExpensesException.For(
                ApplicationErrors.FamilyHasMembers,
                $"{family.Name} has {members} members, so cannot be deleted. Take them out of it first.",
                ("id", id),
                ("memberCount", members));
        }

        families.Remove(family);
        await unitOfWork.SaveChanges(cancellationToken);
    }

    private static Family Named(string? name)
    {
        try
        {
            return Family.Create(name ?? string.Empty);
        }
        catch (ArgumentException exception)
        {
            throw ExpensesException.For(ApplicationErrors.FamilyNameRequired, exception.Message, ("name", name));
        }
    }

    private async Task RequireUnusedName(Family named, CancellationToken cancellationToken, int? exceptId = null)
    {
        if (await families.FindByName(named.Name, cancellationToken) is { } existing && existing.Id != exceptId)
        {
            throw ExpensesException.For(
                ApplicationErrors.FamilyExists,
                $"There is already a family named {existing.Name}.",
                ("name", named.Name));
        }
    }

    private void RequireAdministrator()
        => Administration.Require(currentUser, "Only an administrator may manage families.");
}
