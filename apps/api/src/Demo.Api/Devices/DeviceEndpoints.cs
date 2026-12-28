using System.Text.RegularExpressions;
using Demo.Api.Access;
using Demo.Api.Auth;
using Demo.Api.Concurrency;
using Demo.Api.Errors;
using Demo.Api.OpenApi;
using Demo.Api.Support;
using Demo.Api.Text;
using Demo.Data;
using Demo.Data.Tenancy;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Devices;
using Demo.Platform.Errors;
using Demo.Platform.Tenancy;
using Demo.Platform.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Devices;

/// <summary>
/// The restaurant's POS terminals and kiosks in the back office (D1.12d), under <c>devices.manage</c>. A member sees and
/// changes the devices of the stores they work in. The apps that use them aren't part of v1 (D1.12b): pairing issues a
/// code that nothing redeems yet. The demo's shared restaurants are read-only.
/// </summary>
internal static partial class DeviceEndpoints
{
    private const string SharedTenantReason = "This is a shared demo restaurant, so its devices can't be changed.";
    private const string SwitchedOffReason = "Devices are switched off for this restaurant. Ask us to switch them back on.";
    private const int MaxPairingAttempts = 3;

    public static void Map(RouteGroupBuilder backoffice)
    {
        var devices = backoffice.MapGroup("/devices")
            .WithTags("Devices")
            .RequirePermission(Permissions.Devices.Manage)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        devices.MapGet("/", ListAsync)
            .WithSummary("This restaurant's POS terminals and kiosks")
            .WithDescription("The devices of the stores you work in, by store and name, with how many count against the plan and whether you can change them.");
        devices.MapPost("/", AddAsync)
            .WithSummary("Add a POS terminal or kiosk")
            .WithDescription("Adds an unpaired device to one of your stores; pair it to get its code. Refused when the plan has no room for another device. Read-only in a shared demo restaurant.")
            .ReturnsETag(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
        devices.MapPut("/{deviceId:guid}", UpdateAsync)
            .WithSummary("Rename a device or change its settings")
            .WithDescription("Needs If-Match with the device's ETag. allowCash applies to POS terminals and idleResetSeconds to kiosks; both are kept for either.")
            .RequiresIfMatch()
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired);
        devices.MapPost("/{deviceId:guid}/disable", DisableAsync)
            .WithSummary("Disable a device")
            .WithDescription("The device stops working and its pairing code with it; it no longer counts against the plan. Pair it again to bring it back. Disabling a disabled device changes nothing.")
            .ReturnsETag(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        devices.MapPost("/{deviceId:guid}/pair", PairAsync)
            .NeverCached()
            .WithSummary("Get a pairing code for a device")
            .WithDescription("Issues a new 8-character code, shown only in this response, that works for 15 minutes; any earlier code stops working and the device waits to pair. "
                + "Pairing a disabled device brings it back, when the plan has room.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<DeviceListResponse>> ListAsync(
        DemoDbContext db, ITenantContext tenant, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var rows = await db.Devices.AsNoTracking()
            .Join(db.Stores.IncludeArchived(), device => device.StoreId, store => store.Id, (device, store) => new { Device = device, StoreName = store.Name, StoreArchived = store.ArchivedAtUtc != null })
            .OrderBy(row => row.StoreName)
            .ThenBy(row => row.Device.Name)
            .ThenBy(row => row.Device.Id)
            .ToListAsync(cancellationToken);
        var restaurant = await db.Tenants
            .Where(row => row.Id == tenant.TenantId)
            .Join(db.Plans, row => row.PlanKey, plan => plan.Key, (row, plan) => new { row.IsSeeded, Off = row.DisabledFeatures.Contains(TenantFeatures.Devices), plan.MaxDevices })
            .SingleAsync(cancellationToken);
        var inUse = await PlanLimits.Devices(db).CountAsync(cancellationToken);
        var shared = restaurant.IsSeeded && !SupportMayChange(context);
        return TypedResults.Ok(new DeviceListResponse(
            [.. rows.Select(row => DeviceResponse.From(row.Device, row.StoreName, now, row.StoreArchived))],
            new DeviceAllowanceResponse(inUse, restaurant.MaxDevices),
            !shared && !restaurant.Off,
            shared ? SharedTenantReason : restaurant.Off ? SwitchedOffReason : null));
    }

    private static async Task<Results<Created<DeviceResponse>, ValidationProblem, ProblemHttpResult>> AddAsync(
        AddDeviceRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        PlanLimits limits,
        IAuditWriter audit,
        ITextFilter filter,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await RefusedAsync(db, tenant, context, cancellationToken) is { } refused)
        {
            return refused;
        }

        var (name, errors) = await ReadNameAsync(request.Name, db, tenant, filter, cancellationToken);
        if (!Enum.IsDefined(request.Type))
        {
            errors[nameof(AddDeviceRequest.Type)] = ["Choose POS or kiosk."];
        }

        var storeName = await db.Stores.Where(store => store.Id == request.StoreId).Select(store => store.Name).SingleOrDefaultAsync(cancellationToken);
        if (storeName is null)
        {
            errors[nameof(AddDeviceRequest.StoreId)] = ["Choose one of the stores you work in."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var device = new Device { Id = SequentialIds.New(), StoreId = request.StoreId, Type = request.Type, Name = name };
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (await FullAsync(limits, cancellationToken) is { } full)
            {
                return full;
            }

            db.Devices.Add(device);
            audit.Record(new AuditIntent("device.added", nameof(Device), device.Id.ToString("D")));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var response = DeviceResponse.From(device, storeName!, time.GetUtcNow().UtcDateTime, storeArchived: false);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Created($"/api/backoffice/devices/{device.Id}", response);
    }

    private static async Task<Results<Ok<DeviceResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid deviceId,
        UpdateDeviceRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        ITextFilter filter,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await RefusedAsync(db, tenant, context, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (await FindAsync(db, deviceId, inArchivedStores: false, cancellationToken) is not { } found)
        {
            return NoDevice();
        }

        var (kind, version) = ETags.ReadIfMatch(context.Request);
        if (kind == IfMatchKind.Missing)
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionRequired, "Send the device's ETag in If-Match.");
        }

        var (name, errors) = await ReadNameAsync(request.Name, db, tenant, filter, cancellationToken);
        var readerId = string.IsNullOrWhiteSpace(request.ReaderId) ? null : request.ReaderId.Trim();
        if (request.AllowCash is null)
        {
            errors[nameof(UpdateDeviceRequest.AllowCash)] = ["Choose whether it takes cash."];
        }

        if (request.IdleResetSeconds is null or < Device.MinIdleResetSeconds or > Device.MaxIdleResetSeconds)
        {
            errors[nameof(UpdateDeviceRequest.IdleResetSeconds)] =
                [$"Enter between {Device.MinIdleResetSeconds} and {Device.MaxIdleResetSeconds} seconds."];
        }

        if (readerId is not null && !ReaderIdPattern().IsMatch(readerId))
        {
            errors[nameof(UpdateDeviceRequest.ReaderId)] =
                [$"Enter the reader's id: up to {Device.MaxReaderIdLength} letters, digits and underscores."];
        }

        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        var device = found.Device;
        if (kind != IfMatchKind.Version || !version.AsSpan().SequenceEqual(device.RowVersion))
        {
            return ApiProblems.For(ErrorCatalogue.PreconditionFailed, "The device changed since you opened it. Reload it and try again.");
        }

        device.Name = name;
        device.AllowCash = request.AllowCash!.Value;
        device.IdleResetSeconds = request.IdleResetSeconds!.Value;
        device.ReaderId = readerId;
        if (await SaveAsync(db, cancellationToken) is { } conflict)
        {
            return conflict;
        }

        return Respond(context, device, found.StoreName, time, found.StoreArchived);
    }

    private static async Task<Results<Ok<DeviceResponse>, ProblemHttpResult>> DisableAsync(
        Guid deviceId, DemoDbContext db, ITenantContext tenant, IAuditWriter audit, TimeProvider time, HttpContext context, CancellationToken cancellationToken)
    {
        if (await RefusedAsync(db, tenant, context, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (await FindAsync(db, deviceId, inArchivedStores: true, cancellationToken) is not { } found)
        {
            return NoDevice();
        }

        var device = found.Device;
        if (device.Status != DeviceStatus.Disabled)
        {
            device.Disable();
            audit.Record(new AuditIntent("device.disabled", nameof(Device), device.Id.ToString("D")));
            if (await SaveAsync(db, cancellationToken) is { } conflict)
            {
                return conflict;
            }
        }

        return Respond(context, device, found.StoreName, time, found.StoreArchived);
    }

    private static async Task<Results<Ok<PairingCodeResponse>, ProblemHttpResult>> PairAsync(
        Guid deviceId,
        DemoDbContext db,
        ITenantContext tenant,
        PlanLimits limits,
        IAuditWriter audit,
        TimeProvider time,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (await RefusedAsync(db, tenant, context, cancellationToken) is { } refused)
        {
            return refused;
        }

        for (var attempt = 1; attempt <= MaxPairingAttempts; attempt++)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (await FindAsync(db, deviceId, inArchivedStores: false, cancellationToken) is not { } found)
            {
                return NoDevice();
            }

            var device = found.Device;
            if (device.Status == DeviceStatus.Disabled && await FullAsync(limits, cancellationToken) is { } full)
            {
                // Someone may have paired this very device while this request waited for the limit's lock.
                await db.Entry(device).ReloadAsync(cancellationToken);
                if (device.Status == DeviceStatus.Disabled)
                {
                    return full;
                }
            }

            var code = PairingCodes.New();
            var now = time.GetUtcNow().UtcDateTime;
            device.IssuePairingCode(PairingCodes.Hash(code), now + Device.PairingCodeLifetime);
            audit.Record(new AuditIntent("device.pair_code_issued", nameof(Device), device.Id.ToString("D")));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return TypedResults.Ok(new PairingCodeResponse(
                    code, new DateTimeOffset(device.PairingCodeExpiresAtUtc!.Value, TimeSpan.Zero), DeviceResponse.From(device, found.StoreName, now, found.StoreArchived)));
            }
            catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || exception.InnerException is SqlException { Number: 2601 or 2627 })
            {
                // Another change to the device, or a code another device holds: start again with a fresh code.
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
            }
        }

        return ApiProblems.For(ErrorCatalogue.Conflict, "The device changed at the same moment. Try again.");
    }

    /// <summary>
    /// The device and its store's name. A device in an archived store is found only to be disabled, so its plan place can
    /// be freed; it can't be changed or paired back into a store that no longer runs.
    /// </summary>
    private static async Task<(Device Device, string StoreName, bool StoreArchived)?> FindAsync(
        DemoDbContext db, Guid deviceId, bool inArchivedStores, CancellationToken cancellationToken)
    {
        var stores = inArchivedStores ? db.Stores.IncludeArchived() : db.Stores;
        var row = await db.Devices.AsTracking()
            .Where(device => device.Id == deviceId)
            .Join(stores, device => device.StoreId, store => store.Id, (device, store) => new { Device = device, StoreName = store.Name, StoreArchived = store.ArchivedAtUtc != null })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.Device, row.StoreName, row.StoreArchived);
    }

    private static async Task<ProblemHttpResult?> SaveAsync(DemoDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApiProblems.For(ErrorCatalogue.Conflict, "The device changed at the same moment. Reload it and try again.");
        }
    }

    private static Ok<DeviceResponse> Respond(
        HttpContext context, Device device, string storeName, TimeProvider time, bool storeArchived)
    {
        var response = DeviceResponse.From(device, storeName, time.GetUtcNow().UtcDateTime, storeArchived);
        context.Response.Headers.ETag = response.Etag;
        return TypedResults.Ok(response);
    }

    private static async Task<ProblemHttpResult?> FullAsync(PlanLimits limits, CancellationToken cancellationToken) =>
        await limits.FullAsync(PlanLimit.Devices, cancellationToken) is { } full
            ? ApiProblems.For(
                ErrorCatalogue.PlanLimitReached,
                $"The {full.Plan} plan allows {full.Max} {(full.Max == 1 ? "device" : "devices")}. Disable one, or ask us about a larger plan.")
            : null;

    /// <summary>Why the restaurant's devices can't change, as the problem to answer with; null when they can.</summary>
    private static async Task<ProblemHttpResult?> RefusedAsync(DemoDbContext db, ITenantContext tenant, HttpContext context, CancellationToken cancellationToken)
    {
        var restaurant = await db.Tenants
            .Where(row => row.Id == tenant.TenantId)
            .Select(row => new { row.IsSeeded, Off = row.DisabledFeatures.Contains(TenantFeatures.Devices) })
            .SingleAsync(cancellationToken);
        return restaurant.IsSeeded && !SupportMayChange(context) ? ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedTenantReason)
            : restaurant.Off ? ApiProblems.For(ErrorCatalogue.FeatureOff, SwitchedOffReason)
            : null;
    }

    /// <summary>A support session allowed to make changes may change a shared demo restaurant's devices: the tour's change (D1.2m), to be undone by the planned nightly reset (ADR-0020).</summary>
    private static bool SupportMayChange(HttpContext context) => SupportAuthentication.Visit(context)?.ChangesAllowed == true;

    /// <summary>The name to store and what is wrong with it. In a shared restaurant other visitors read it.</summary>
    private static async Task<(string Name, Dictionary<string, string[]> Errors)> ReadNameAsync(
        string? sent, DemoDbContext db, ITenantContext tenant, ITextFilter filter, CancellationToken cancellationToken)
    {
        var name = sent?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (name.Length is 0 or > Device.MaxNameLength)
        {
            errors["Name"] = [$"Enter a name of up to {Device.MaxNameLength} characters."];
        }
        else if (name.Any(char.IsControl))
        {
            errors["Name"] = [TextRules.OneLineError];
        }
        else if (await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded).SingleAsync(cancellationToken))
        {
            (name, var unfit) = SharedText.Check(filter, name, "a name");
            if (unfit is not null)
            {
                errors["Name"] = [unfit];
            }
        }

        return (name, errors);
    }

    private static ProblemHttpResult NoDevice() => ApiProblems.For(ErrorCatalogue.NotFound, "No device of your stores has this id.");

    [GeneratedRegex("^[A-Za-z0-9_]{1,64}$")]
    private static partial Regex ReaderIdPattern();
}

/// <summary>The restaurant's devices, with the plan's allowance and whether you can change them.</summary>
/// <param name="Devices">The devices of the stores you work in, by store and name.</param>
/// <param name="Allowance">How many devices count against the plan, across every store.</param>
/// <param name="CanChange">Whether you can add or change devices.</param>
/// <param name="ReadOnlyReason">Why you can't, to show beside the list; null when you can.</param>
public sealed record DeviceListResponse(
    IReadOnlyList<DeviceResponse> Devices, DeviceAllowanceResponse Allowance, bool CanChange, string? ReadOnlyReason);

/// <summary>A new POS terminal or kiosk.</summary>
public sealed record AddDeviceRequest
{
    /// <summary>One of the stores you work in.</summary>
    public required Guid StoreId { get; init; }

    /// <summary>POS or kiosk; it can't change later.</summary>
    public required DeviceType Type { get; init; }

    /// <summary>What staff call it, such as Front counter; up to 100 characters. Required; null gets the name's own message.</summary>
    [VisitorText("a name")]
    public required string? Name { get; init; }
}

/// <summary>A device's name and settings. Each field is required; they are nullable so an unknown device answers 404 first.</summary>
public sealed record UpdateDeviceRequest
{
    /// <summary>What staff call it; up to 100 characters. Required.</summary>
    [VisitorText("a name")]
    public string? Name { get; init; }

    /// <summary>POS: whether it takes cash. Required.</summary>
    public bool? AllowCash { get; init; }

    /// <summary>Kiosk: seconds without a touch before it starts over, 15 to 600. Required.</summary>
    public int? IdleResetSeconds { get; init; }

    /// <summary>The card reader linked to it, such as a Stripe Terminal reader id; empty for none.</summary>
    public string? ReaderId { get; init; }
}

/// <summary>A device's new pairing code: shown once, never stored.</summary>
/// <param name="Code">The 8-character code to type on the device.</param>
/// <param name="ExpiresAt">When the code stops working.</param>
/// <param name="Device">The device, now waiting to pair.</param>
public sealed record PairingCodeResponse(string Code, DateTimeOffset ExpiresAt, DeviceResponse Device);
