using Demo.Api.Access;
using Demo.Api.Errors;
using Demo.Api.RateLimiting;
using Demo.Data;
using Demo.Data.Menus;
using Demo.Platform.Access;
using Demo.Platform.Errors;
using Demo.Platform.Media;
using Demo.Platform.Menus;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Demo.Api.Menus;

/// <summary>Photos for the menu's items (D19.3). An item shows one once it is saved with the image's id.</summary>
internal static class MenuImageEndpoints
{
    /// <summary>Photos a tenant can have that no item shows, so uploads alone can't fill the disk.</summary>
    private const int MaxUnused = 100;

    private const string Field = "Image";
    private const string SharedReason = "This is a demo restaurant, so its photos come from the preset images.";

    public static void Map(RouteGroupBuilder menu) =>
        menu.MapPost("/images", UploadAsync)
            .RequirePermission(Permissions.Menus.Write)
            .RequireAllStores()
            .WithRateLimit(RateLimits.Uploads)
            // A little over the photo's own limit, so one that is too large gets the message that says so.
            .WithMetadata(new RequestSizeLimitAttribute(ImageRules.MaxBytes + (64 * 1024)))
            .WithSummary("Upload a photo")
            .WithDescription("The body is a JPEG, PNG or WebP file of up to 5 MB and 25 megapixels. It is kept as WebP in two sizes, without its metadata. "
                + "Save an item with its id to show it; a photo no item shows is deleted after 7 days. Refused in a shared demo restaurant.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<Results<Created<MenuImageResponse>, ValidationProblem, ProblemHttpResult>> UploadAsync(
        Stream file,
        HttpRequest request,
        DemoDbContext db,
        ITenantContext tenant,
        IImageProcessor images,
        IBlobStore blobs,
        MediaUrls media,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (await db.Tenants.Where(row => row.Id == tenant.TenantId).Select(row => row.IsSeeded || row.VisitorId != null).SingleAsync(cancellationToken))
        {
            return ApiProblems.For(ErrorCatalogue.DemoActionBlocked, SharedReason);
        }

        if (await FullAsync(db, cancellationToken) is { } full)
        {
            return full;
        }

        if (request.ContentLength > ImageRules.MaxBytes || await ReadAsync(file, cancellationToken) is not { } content)
        {
            return ApiProblems.Validation(Field, ["Choose a photo of up to 5 MB."]);
        }

        var result = await images.ProcessAsync(content, cancellationToken);
        if (result.Failed)
        {
            return ApiProblems.Validation(Field, [result.Problem switch
            {
                ImageProblem.TooManyPixels => "Choose a photo of up to 25 megapixels.",
                ImageProblem.Damaged => "This photo is damaged. Choose another.",
                _ => "Choose a JPEG, PNG or WebP photo.",
            }]);
        }

        var image = new MenuImage
        {
            SmallWidth = result.Small.Width,
            SmallHeight = result.Small.Height,
            LargeWidth = result.Large.Width,
            LargeHeight = result.Large.Height,
            UnusedSinceUtc = time.GetUtcNow().UtcDateTime,
        };
        // The row comes first: without its files it is cleaned up in a week, but files without a row would stay for good.
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            // Other uploads may have taken the last places while this one was processed.
            await db.LockUntilCommitAsync(TenantMenus.LockName(tenant.TenantId!.Value), cancellationToken);
            if (await FullAsync(db, cancellationToken) is { } fullNow)
            {
                return fullNow;
            }

            db.MenuImages.Add(image);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await blobs.PutAsync(image.Key(ImageRules.SmallSize), result.Small.Content, cancellationToken);
        await blobs.PutAsync(image.Key(ImageRules.LargeSize), result.Large.Content, cancellationToken);
        var response = media.Of(image);
        return TypedResults.Created(response.Large.Url, response);
    }

    private static async Task<ProblemHttpResult?> FullAsync(DemoDbContext db, CancellationToken cancellationToken) =>
        await db.MenuImages.CountAsync(row => row.UnusedSinceUtc != null, cancellationToken) >= MaxUnused
            ? ApiProblems.For(
                ErrorCatalogue.MenuLimitReached,
                $"{MaxUnused} photos are waiting for an item to show them. Photos no item shows are deleted after 7 days.")
            : null;

    /// <summary>The whole body, or null when it is larger than an image may be.</summary>
    private static async Task<ReadOnlyMemory<byte>?> ReadAsync(Stream body, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (content.Length + read > ImageRules.MaxBytes)
            {
                return null;
            }

            content.Write(chunk, 0, read);
        }

        return content.ToArray();
    }
}
