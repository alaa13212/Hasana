using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.People;

/// <summary>Keeps the pictures of people from every source.</summary>
internal interface IPersonPictures
{
    /// <summary>
    ///     Checks the file, stores square copies of it and gives them to the person in place of what they had from the same source; an upload is also picked to show, which ends a removal. Refuses with
    ///     <see cref="Refusal.InvalidPersonPicture" />, <see cref="Refusal.SvgPersonPicture" /> and <see cref="Refusal.PersonPictureTooLarge" />.
    /// </summary>
    Task KeepAsync(NewPersonPicture picture, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="KeepAsync" />, giving the copies to the person only if <paramref name="decide" /> answers true, and answers the same. It runs in the transaction that gives them, which holds the
    ///     person, and again when that transaction does.
    /// </summary>
    Task<bool> KeepIfAsync(NewPersonPicture picture, Func<Task<bool>> decide, CancellationToken cancellationToken);

    /// <summary>Has no picture show of the person with <paramref name="personId" />, whose row the open transaction holds, and drops the one they uploaded.</summary>
    Task RemoveAsync(long personId, CancellationToken cancellationToken);
}
