using System.Net;
using LightsOut.Api.Common.Email;
using LightsOut.Api.Common.Passwords;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Data;
using LightsOut.Api.Features.Accounts.Repositories;
using LightsOut.Api.Features.Accounts.Requests;
using Microsoft.AspNetCore.Identity;

namespace LightsOut.Api.Features.Accounts.Services;

public sealed class SignUpService(
    ITransactions transactions,
    IAccountRepository accounts,
    IDisplayNameRepository names,
    IEmailLinkRepository links,
    Argon2idHasher hasher,
    ILookupNormalizer normalizer,
    EmailLimits limits,
    EmailTexts texts,
    IAccountEmails emails,
    ISecurityRecorder recorder,
    TimeProvider time) : ISignUpService
{
    public async Task<bool> TryAddAsync(SignUpRequest request, IPAddress visitor)
    {
        // Always, because it takes most of the time, and before the locks, so that nobody waits for it.
        var passwordHash = await hasher.HashAsync(request.Password!);
        var email = normalizer.NormalizeEmail(request.Email!);

        await using var transaction = await transactions.BeginAsync();
        // Always the name first. Who holds an address then waits for nobody, so there is no deadlock.
        var name = await names.LockAsync(request.DisplayName!);
        var account = await accounts.LockForSignUpAsync(email);
        // A confirmed account keeps its name, also against a sign-up with its own address.
        var replacedId = account is { EmailConfirmed: false } ? account.Id : (Guid?)null;
        if (await names.IsTakenAsync(name, replacedId, account?.Id))
        {
            return false;
        }

        // Nobody can take the name any more, so the place is lost only if the database fails.
        if (!limits.SignUps.TryEnter(email, out _))
        {
            // First, because the record has a connection of its own and would wait for the row of the account.
            await transaction.RollbackAsync();
            await limits.SignUps.RecordRefusalAsync(email, visitor, account?.Id);
            return true;
        }

        var now = time.GetUtcNow();
        if (account is { EmailConfirmed: true })
        {
            // Holds the name as an unconfirmed account would. The account itself does not change.
            await names.ReserveAsync(account.Id, name, now);
        }
        else
        {
            // Creates the account, or replaces everything in an unconfirmed one.
            var id = replacedId ?? Guid.NewGuid();
            recorder.Add(SecurityRecordType.SignedUp, visitor, id);
            await accounts.SaveSignUpAsync(new(
                id,
                request.DisplayName!,
                name,
                request.Email!,
                email,
                passwordHash,
                texts.KnownLanguage(request.Language!),
                now,
                request.TermsVersion!,
                request.PrivacyVersion!));
            // Also for a new account, which has none: a confirmed one needs two queries as well.
            await links.ReplaceAllAsync(id, now);
        }

        await transaction.CommitAsync();
        emails.AddSignedUp(email, account is { EmailConfirmed: true }, visitor);
        return true;
    }
}
