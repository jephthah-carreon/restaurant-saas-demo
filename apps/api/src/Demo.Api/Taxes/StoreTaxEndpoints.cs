using System.ComponentModel.DataAnnotations;
using Demo.Api.Access;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Menus;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Taxes;

/// <summary>
/// The taxes a store charges (D10.5): today's rates, changes waiting for their date, and the presets to start from. Also
/// changeable in the demo's shared restaurants, since a rate isn't text (D21.1).
/// </summary>
internal static class StoreTaxEndpoints
{
    private const string Notice = "Demo rates, not tax advice.";
    private const string NoPermissionReason = "Your role can't change taxes.";
    private const string SupportReason = "This support session can only look.";
    private const string SharedReason = "Other visitors see this shared demo restaurant, so its receipt text can't change.";
    private const decimal MaxPercent = 50;
    private const int PercentDecimals = 4;
    private const decimal PercentStep = 0.0001m;
    private const int MaxScheduled = 5;
    private const int MaxYearsAhead = 5;

    public static void Map(RouteGroupBuilder backoffice)
    {
        var taxes = backoffice.MapGroup("/stores/{storeId:guid}/taxes")
            .WithTags("Store taxes")
            .RequirePermission(Permissions.Settings.Read)
            .ProducesProblem(StatusCodes.Status404NotFound);
        taxes.MapGet("/", GetAsync)
            .WithSummary("A store's taxes")
            .WithDescription("What it charges today, the changes waiting for their date, and the presets for its market. A store without taxes charges none.");
        Change(taxes.MapPut("/preset", ApplyPresetAsync))
            .WithSummary("Put a store on a tax preset from today")
            .WithDescription("Needs settings.write and If-Match with the ETag read. Scheduled changes go and taxes the preset doesn't have end; past dates keep their rates.");
        Change(taxes.MapPut("/rates", SetRateAsync))
            .WithSummary("Change a tax from a date on")
            .WithDescription("Needs settings.write and If-Match with the ETag read. Sets the rate and what it taxes from today or a later date; the same date again replaces that change.");
        Change(taxes.MapPut("/receipt", SetReceiptAsync))
            .WithSummary("Change what a store's receipts say")
            .WithDescription("Needs settings.write and If-Match with the ETag read. Sets the title and the tax number. Orders placed before keep the text they were sold with.");
        Change(taxes.MapDelete("/rates/{taxComponentId:guid}", CancelAsync))
            .WithSummary("Cancel a scheduled tax change")
            .WithDescription("Needs settings.write and If-Match with the ETag read. Only a change that hasn't started can be cancelled.");
    }

    private static RouteHandlerBuilder Change(RouteHandlerBuilder endpoint) => endpoint
        .RequirePermission(Permissions.Settings.Write)
        .RequiresIfMatch()
        .ReturnsETag(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status412PreconditionFailed)
        .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<Results<Ok<StoreTaxesResponse>, ProblemHttpResult>> GetAsync(
        Guid storeId, DemoDbContext db, IMemberAccessProvider members, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        return await StoreTaxes.FindAsync(db, member, storeId, time, cancellationToken) is { } taxes
            ? TypedResults.Ok(ToResponse(taxes, member, context))
            : MemberStores.NotFound();
    }

    private static Task<Results<Ok<StoreTaxesResponse>, ValidationProblem, ProblemHttpResult>> ApplyPresetAsync(
        Guid storeId,
        ApplyTaxPresetRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        IMemberAccessProvider members,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken) =>
        ChangeAsync(storeId, db, tenant, members, audit, time, context, taxes =>
        {
            if (taxes.Presets.SingleOrDefault(row => row.Key == request.Preset) is not { } preset)
            {
                return new(Errors: new() { [nameof(request.Preset)] = ["Choose one of the presets for this store's market."] });
            }

            var wanted = preset.ProfileFor(storeId);
            var changed = TaxSchedule.Apply(taxes.Rates, preset, storeId, taxes.Today);
            if (taxes.Profile is not { } profile)
            {
                taxes.Profile = db.TaxProfiles.Add(wanted).Entity;
            }
            else if (profile.TaxIdLabel != wanted.TaxIdLabel)
            {
                // Another kind of number: the restaurant's own text belongs to the old place.
                (profile.TaxIdLabel, profile.TaxId, profile.ReceiptTitle) = (wanted.TaxIdLabel, null, wanted.ReceiptTitle);
                changed = true;
            }

            return new(changed, new { preset = preset.Key, from = taxes.Today });
        }, cancellationToken);

    private static Task<Results<Ok<StoreTaxesResponse>, ValidationProblem, ProblemHttpResult>> SetRateAsync(
        Guid storeId,
        SetTaxRateRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        IMemberAccessProvider members,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken) =>
        ChangeAsync(storeId, db, tenant, members, audit, time, context, taxes =>
        {
            if (Problems(request, taxes) is { Count: > 0 } errors)
            {
                return new(Errors: errors);
            }

            var (code, percent, from) = (request.Code!, request.Percent!.Value, request.From!.Value);
            return new(
                TaxSchedule.SetRate(taxes.Rates, code, percent / 100, request.AppliesTo!, from),
                new { code, percent, from, appliesTo = request.AppliesTo!.Select(kind => kind.ToString()) });
        }, cancellationToken);

    private static Task<Results<Ok<StoreTaxesResponse>, ValidationProblem, ProblemHttpResult>> SetReceiptAsync(
        Guid storeId,
        SetReceiptRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        IMemberAccessProvider members,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken) =>
        ChangeAsync(storeId, db, tenant, members, audit, time, context, taxes =>
        {
            if (taxes.IsShared)
            {
                return new(Refused: ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedReason));
            }

            if (taxes.Profile is not { } profile)
            {
                return new(Refused: ApiProblems.For(ErrorCatalogue.Conflict, "This store has no taxes yet. Start from a preset first."));
            }

            var (title, taxId) = (request.Title!.Trim(), string.IsNullOrWhiteSpace(request.TaxId) ? null : TaxNumbers.Read(profile.TaxIdLabel, request.TaxId));
            if (taxId is null && !string.IsNullOrWhiteSpace(request.TaxId))
            {
                return new(Errors: new()
                {
                    [nameof(request.TaxId)] = [profile.TaxIdLabel is { } label ? $"Enter {TaxNumbers.Format(label)}." : "This store's receipts show no tax number."],
                });
            }

            var changed = (profile.ReceiptTitle, profile.TaxId) != (title, taxId);
            (profile.ReceiptTitle, profile.TaxId) = (title, taxId);
            return new(changed, new { receiptTitle = title, taxId });
        }, cancellationToken);

    private static Task<Results<Ok<StoreTaxesResponse>, ValidationProblem, ProblemHttpResult>> CancelAsync(
        Guid storeId,
        Guid taxComponentId,
        DemoDbContext db,
        ITenantContext tenant,
        IMemberAccessProvider members,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken) =>
        ChangeAsync(storeId, db, tenant, members, audit, time, context, taxes =>
        {
            if (taxes.Rates.Find(row => row.Id == taxComponentId) is not { } rate)
            {
                return new(Refused: ApiProblems.For(ErrorCatalogue.NotFound, "This store has no tax change with this id."));
            }

            if (rate.EffectiveFrom <= taxes.Today)
            {
                return new(Refused: ApiProblems.For(ErrorCatalogue.Conflict, "This rate has started, so it can't be cancelled. Change it instead."));
            }

            taxes.Rates.Remove(rate);
            return new(true, new { cancelled = rate.Code, from = rate.EffectiveFrom });
        }, cancellationToken);

    /// <summary>Makes one change to a store's taxes under the version the member read.</summary>
    private static async Task<Results<Ok<StoreTaxesResponse>, ValidationProblem, ProblemHttpResult>> ChangeAsync(
        Guid storeId,
        DemoDbContext db,
        ITenantContext tenant,
        IMemberAccessProvider members,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        Func<StoreTaxes, Outcome> change,
        CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockUntilCommitAsync(TenantMenus.LockName(tenant.TenantId!.Value), cancellationToken);
        if (await StoreTaxes.FindAsync(db, member, storeId, time, cancellationToken) is not { } taxes)
        {
            return MemberStores.NotFound();
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the taxes' ETag in If-Match.");
        }

        if (kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(taxes.Version))
        {
            return Stale();
        }

        var isNew = taxes.Profile is null;
        List<TaxComponent> before = [.. taxes.Rates];
        var outcome = change(taxes);
        if (outcome.Refused is { } refused)
        {
            return refused;
        }

        if (outcome.Errors is { } errors)
        {
            return ApiProblems.Validation(errors);
        }

        if (outcome.Changed)
        {
            db.TaxComponents.RemoveRange(before.Except(taxes.Rates));
            db.TaxComponents.AddRange(taxes.Rates.Except(before));
            if (!isNew)
            {
                taxes.Profile!.Version++;
            }

            audit.Record(new AuditIntent("taxes.settings_changed", nameof(TaxProfile), taxes.Profile!.Id.ToString("D"), Details: outcome.Details));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || exception.InnerException is SqlException { Number: 2601 or 2627 })
            {
                return Stale();
            }
        }

        var response = ToResponse(taxes, member, context);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static Dictionary<string, string[]> Problems(SetTaxRateRequest request, StoreTaxes taxes)
    {
        var errors = new Dictionary<string, string[]>();
        var tax = taxes.Active().FirstOrDefault(row => row.Code == request.Code);
        if (tax is null)
        {
            errors[nameof(request.Code)] = ["Choose one of the store's taxes."];
        }

        if (request.Percent is not (>= 0 and <= MaxPercent) || request.Percent.Value % PercentStep != 0)
        {
            errors[nameof(request.Percent)] = [$"Enter a rate from 0 to {MaxPercent}%, with up to {PercentDecimals} decimals."];
        }

        if (request.AppliesTo is not { Count: > 0 } kinds || kinds.Any(kind => !Enum.IsDefined(kind) || kind == TaxCategoryKind.NonTaxable))
        {
            errors[nameof(request.AppliesTo)] = ["Choose at least one thing this tax applies to."];
        }

        if (request.From is not { } from || from < taxes.Today || from > taxes.Today.AddYears(MaxYearsAhead))
        {
            errors[nameof(request.From)] = [$"Choose today or a later date, up to {MaxYearsAhead} years ahead."];
        }
        else if (from > taxes.Today && tax is not null && tax.Scheduled.Count >= MaxScheduled && tax.Scheduled.All(row => row.EffectiveFrom != from))
        {
            errors[nameof(request.From)] = [$"A tax has room for {MaxScheduled} scheduled changes. Cancel one first."];
        }

        return errors;
    }

    private static StoreTaxesResponse ToResponse(StoreTaxes taxes, MemberAccess? member, HttpContext context)
    {
        var readOnlyReason = SupportAuthentication.Visit(context) is { ChangesAllowed: false } ? SupportReason
            : member?.Has(Permissions.Settings.Write) != true ? NoPermissionReason
            : null;
        return new StoreTaxesResponse(
            taxes.Store.Id,
            taxes.Store.Name,
            taxes.Store.TaxMarket.PricesIncludeTax(),
            taxes.Today,
            Notice,
            [.. taxes.Active().Select(tax => new StoreTaxResponse(tax.Code, tax.Name, tax.Current is null ? null : Rate(tax.Current), [.. tax.Scheduled.Select(Rate)]))],
            [.. taxes.Presets.Select(preset => new TaxPresetResponse(preset.Key, preset.Name))],
            taxes.Profile is not { } profile ? null : new(
                profile.ReceiptTitle,
                profile.TaxIdLabel,
                profile.TaxId,
                readOnlyReason is null && !taxes.IsShared,
                readOnlyReason ?? (taxes.IsShared ? SharedReason : null)),
            readOnlyReason is null,
            readOnlyReason,
            ETags.For(taxes.Version));
    }

    private static TaxRateResponse Rate(TaxComponent rate) =>
        new(rate.Id, rate.Rate * 100, rate.AppliesTo, rate.EffectiveFrom, rate.SourceUrl, rate.CheckedOn);

    private static ProblemHttpResult Stale() =>
        ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The store's taxes changed since you opened them. Reload them and try again.");

    /// <summary>What a change did, or why it didn't.</summary>
    private sealed record Outcome(
        bool Changed = false, object? Details = null, Dictionary<string, string[]>? Errors = null, ProblemHttpResult? Refused = null);
}

/// <summary>What a store charges and when each rate applies.</summary>
/// <param name="StoreId">The store.</param>
/// <param name="StoreName">Its name.</param>
/// <param name="PricesIncludeTax">Whether its menu prices already hold the tax.</param>
/// <param name="Today">Today's date at the store.</param>
/// <param name="Notice">What to say beside the rates: they are the demo's.</param>
/// <param name="Taxes">Each tax it charges now or will charge; empty until it starts from a preset.</param>
/// <param name="Presets">The presets for its market and currency.</param>
/// <param name="Receipt">What its receipts say; null until it starts from a preset.</param>
/// <param name="CanChange">Whether you can change these.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside them; null when you can.</param>
/// <param name="Etag">The version to send in If-Match when changing them.</param>
public sealed record StoreTaxesResponse(
    Guid StoreId,
    string StoreName,
    bool PricesIncludeTax,
    DateOnly Today,
    string Notice,
    IReadOnlyList<StoreTaxResponse> Taxes,
    IReadOnlyList<TaxPresetResponse> Presets,
    ReceiptTextResponse? Receipt,
    bool CanChange,
    string? ReadOnlyReason,
    string Etag);

/// <summary>One tax a store charges and files by itself.</summary>
/// <param name="Code">Which tax it is, the same through all its rates.</param>
/// <param name="Name">What receipts call it.</param>
/// <param name="Current">What applies today; null when it hasn't started.</param>
/// <param name="Scheduled">Changes that haven't started, earliest first.</param>
public sealed record StoreTaxResponse(string Code, string Name, TaxRateResponse? Current, IReadOnlyList<TaxRateResponse> Scheduled);

/// <summary>A tax's rate from a date on.</summary>
/// <param name="Id">The id to cancel it by, before it starts.</param>
/// <param name="Percent">The rate in percent.</param>
/// <param name="AppliesTo">What it taxes.</param>
/// <param name="From">The first date it applies.</param>
/// <param name="SourceUrl">Where the rate comes from; null when the restaurant entered it.</param>
/// <param name="CheckedOn">When it was last compared with its source; null when the restaurant entered it.</param>
public sealed record TaxRateResponse(
    Guid Id, decimal Percent, IReadOnlyList<TaxCategoryKind> AppliesTo, DateOnly From, string? SourceUrl, DateOnly? CheckedOn);

/// <summary>The taxes of a place, to start from.</summary>
/// <param name="Key">What to send to apply it.</param>
/// <param name="Name">The place.</param>
public sealed record TaxPresetResponse(string Key, string Name);

/// <summary>What a store's receipts say.</summary>
/// <param name="Title">Their title, such as Tax invoice.</param>
/// <param name="TaxIdLabel">What the tax number is called there; null where receipts show none.</param>
/// <param name="TaxId">The tax number; null until it is entered.</param>
/// <param name="CanChange">Whether you can change it.</param>
/// <param name="ReadOnlyReason">Why you can't; null when you can.</param>
public sealed record ReceiptTextResponse(string Title, string? TaxIdLabel, string? TaxId, bool CanChange, string? ReadOnlyReason);

/// <summary>What a store's receipts say.</summary>
public sealed record SetReceiptRequest
{
    /// <summary>Their title, up to 40 characters on one line. Required.</summary>
    [Required, MaxLength(TaxProfile.MaxReceiptTitleLength), RegularExpression(TextRules.OneLine, ErrorMessage = TextRules.OneLineError)]
    [VisitorText("a title")]
    public string? Title { get; init; }

    /// <summary>The tax number, with or without spaces; null or blank for none.</summary>
    [MaxLength(TaxProfile.MaxTaxIdLength)]
    [VisitorText("a tax number", IsNumber = true)]
    public string? TaxId { get; init; }
}

/// <summary>The preset to put a store on.</summary>
public sealed record ApplyTaxPresetRequest
{
    /// <summary>The preset's key. Required.</summary>
    public string? Preset { get; init; }
}

/// <summary>A tax's rate from a date on.</summary>
public sealed record SetTaxRateRequest
{
    /// <summary>One of the store's taxes. Required.</summary>
    public string? Code { get; init; }

    /// <summary>The rate in percent, 0 to 50 with up to 4 decimals. Required.</summary>
    public decimal? Percent { get; init; }

    /// <summary>What it taxes, at least one. Required.</summary>
    public IReadOnlyList<TaxCategoryKind>? AppliesTo { get; init; }

    /// <summary>The first date it applies, today at the store or later. Required.</summary>
    public DateOnly? From { get; init; }
}
