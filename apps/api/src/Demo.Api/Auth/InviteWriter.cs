using Demo.Data;
using Demo.Data.Tenancy;
using Demo.Platform.Access;
using Demo.Platform.Email;
using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Auth;

/// <summary>What an invite gives: the member's name, role and stores, and who sends it from which host.</summary>
internal sealed record InviteDraft(
    Guid MembershipId,
    string Email,
    string DisplayName,
    Guid RoleId,
    bool AllStores,
    IReadOnlyList<Guid> StoreIds,
    string Host,
    string Subject);

internal enum InviteOutcome
{
    Created,
    AlreadyMember,
    Pending,
    PlanFull,
}

/// <summary>An invite's result: the invite when created, or the limit when the plan is full.</summary>
internal sealed record InviteResult(InviteOutcome Outcome, Invite? Invite = null, PlanFull? Full = null);

/// <summary>
/// Adds a member who hasn't joined yet and emails them a one-use link, in the scope's tenant. The back office and the
/// admin app share it; each checks who may invite whom first.
/// </summary>
internal sealed class InviteWriter(
    DemoDbContext db, UserManager<User> users, IEmailOutbox emails, PlanLimits limits, TimeProvider timeProvider)
{
    private const string OpenInviteIndex = "IX_Invite_Open";

    /// <summary>Why this email can't be invited here, or null when it can.</summary>
    public async Task<InviteOutcome?> RefusalAsync(string email, CancellationToken cancellationToken)
    {
        var (outcome, _) = await CheckAsync(email, cancellationToken);
        return outcome;
    }

    public async Task<InviteResult> CreateAsync(InviteDraft draft, CancellationToken cancellationToken)
    {
        var (refusal, unaccepted) = await CheckAsync(draft.Email, cancellationToken);
        if (refusal is { } outcome)
        {
            return new InviteResult(outcome);
        }

        var normalizedEmail = users.NormalizeEmail(draft.Email);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // An expired invite gives way to the new one: it and the member it made are ended first, so the person has one
        // record and the open-invite index never sees two.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await limits.FullAsync(PlanLimit.Staff, cancellationToken) is { } full)
        {
            return new InviteResult(InviteOutcome.PlanFull, Full: full);
        }

        try
        {
            await RevokeAsync(unaccepted, now, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another invite to the same person ended the expired one first, and its new invite is the open one.
            return new InviteResult(InviteOutcome.Pending);
        }

        var membershipId = draft.MembershipId;
        db.Memberships.Add(new Membership
        {
            Id = membershipId,
            RoleId = draft.RoleId,
            DisplayName = draft.DisplayName,
            AllStores = draft.AllStores,
        });
        db.MembershipStores.AddRange(draft.StoreIds.Select(storeId => new MembershipStore { MembershipId = membershipId, StoreId = storeId }));
        var (token, hash) = AccountTokens.New();
        var invite = new Invite
        {
            Id = SequentialIds.New(),
            MembershipId = membershipId,
            Email = draft.Email,
            NormalizedEmail = normalizedEmail,
            TokenHash = hash,
            ExpiresAtUtc = now + AccountTokens.InviteLifetime,
        };
        db.Invites.Add(invite);
        emails.Enqueue(new EmailMessage(
            draft.Email,
            draft.Subject,
            $"You've been invited to join as {draft.DisplayName}.\n\nAccept within 7 days: {AccountLinks.For(draft.Host, "accept-invite", token)}"
                + "\n\nIf you weren't expecting this, ignore this email."));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 } sql
            && sql.Message.Contains(OpenInviteIndex, StringComparison.Ordinal))
        {
            return new InviteResult(InviteOutcome.Pending);
        }

        return new InviteResult(InviteOutcome.Created, invite);
    }

    private async Task<(InviteOutcome? Refusal, List<Invite> Unaccepted)> CheckAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = users.NormalizeEmail(email);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var existingId = await db.Users.Where(user => user.NormalizedEmail == normalizedEmail).Select(user => (Guid?)user.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (existingId is { } userId
            && await db.Memberships.IncludeArchived().AnyAsync(membership => membership.UserId == userId, cancellationToken))
        {
            return (InviteOutcome.AlreadyMember, []);
        }

        var unaccepted = await db.Invites
            .Where(invite => invite.NormalizedEmail == normalizedEmail && invite.AcceptedAtUtc == null && invite.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        return unaccepted.Any(invite => invite.ExpiresAtUtc > now) ? (InviteOutcome.Pending, []) : (null, unaccepted);
    }

    /// <summary>Ends invites that weren't accepted and removes the members they made.</summary>
    public async Task RevokeAsync(IReadOnlyCollection<Invite> invites, DateTime now, CancellationToken cancellationToken)
    {
        if (invites.Count == 0)
        {
            return;
        }

        var memberIds = invites.Select(invite => invite.MembershipId).ToList();
        foreach (var member in await db.Memberships
            .Where(membership => memberIds.Contains(membership.Id) && membership.UserId == null)
            .ToListAsync(cancellationToken))
        {
            member.ArchivedAtUtc = now;
        }

        foreach (var invite in invites)
        {
            invite.RevokedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
