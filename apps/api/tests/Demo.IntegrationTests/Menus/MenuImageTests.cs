using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Demo.Data;
using Demo.IntegrationTests.Auth;
using Demo.IntegrationTests.Hosting;
using Demo.IntegrationTests.Sql;
using Demo.Jobs;
using Demo.Platform.Access;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Media;
using Demo.Platform.Menus;
using Demo.Platform.Taxes;
using Demo.Platform.Tenancy;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SkiaSharp;

namespace Demo.IntegrationTests.Menus;

/// <summary>Photos of the menu's items (D19.3): what may be uploaded, which item shows it, and when its files go.</summary>
[Collection(SqlServerCollectionDefinition.Name)]
public sealed class MenuImageTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Images = "/api/backoffice/menu/images";
    private const string Items = "/api/backoffice/menu/items";

    private readonly string _host = $"i-{Guid.NewGuid():N}.demo.localhost";
    private readonly string _password = SignInRows.NewPassword();
    private readonly string _ownerEmail = SignInRows.NewEmail("owner");
    private Guid _tenant;
    private Guid _food;
    private HttpClient _owner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string Folder => Path.Combine(sql.Api.MediaFolder, "t", _tenant.ToString("N"), "menu");

    public async ValueTask InitializeAsync()
    {
        await sql.ResetAsync();
        _tenant = await TenantRows.AddPlacedTenantAsync(sql, "menu-image");
        await TenantRows.AddHostAsync(sql, _tenant, _host);
        await TenantRows.AddStoreAsync(sql, _tenant, "main");
        await TenantRows.ProvisionMenuAsync(sql, _tenant);
        await SignInRows.AddOwnerAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, _ownerEmail, _password));
        _owner = await SignedInAsync(_ownerEmail);
        _food = await InTenantAsync(db => db.TaxCategories
            .Where(category => category.Kind == TaxCategoryKind.PreparedFood).Select(category => category.Id).SingleAsync(Ct));
    }

    public ValueTask DisposeAsync()
    {
        _owner.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task An_uploaded_photo_is_kept_in_two_sizes_and_shown_by_the_item_saved_with_it()
    {
        var image = await UploadedAsync();
        var id = image.GetProperty("id").GetGuid();

        var item = await SavedAsync(HttpMethod.Post, null, id);

        var small = image.GetProperty("small");
        (small.GetProperty("width").GetInt32(), small.GetProperty("height").GetInt32()).ShouldBe((400, 200));
        small.GetProperty("url").GetString().ShouldBe($"https://media.demo.localhost/t/{_tenant:N}/menu/{id:N}-400.webp");
        image.GetProperty("large").GetProperty("url").GetString().ShouldBe($"https://media.demo.localhost/t/{_tenant:N}/menu/{id:N}-1600.webp");
        FileNames().ShouldBe([$"{id:N}-1600.webp", $"{id:N}-400.webp"], ignoreOrder: true);
        JsonElement.DeepEquals(item.GetProperty("image"), image).ShouldBeTrue();
        var listed = (await MenuAsync()).GetProperty("items").EnumerateArray().Single();
        JsonElement.DeepEquals(listed.GetProperty("image"), image).ShouldBeTrue();
    }

    [Fact]
    public async Task A_file_that_is_no_photo_is_refused_and_nothing_is_kept()
    {
        using var text = await UploadAsync("not a photo"u8.ToArray());
        using var empty = await UploadAsync([]);

        await ShouldRefuseAsync(text, "Image", "Choose a JPEG, PNG or WebP photo.");
        await ShouldRefuseAsync(empty, "Image", "Choose a JPEG, PNG or WebP photo.");
        (await ImagesAsync()).ShouldBeEmpty();
        Directory.Exists(Folder).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_photo_may_be_5_megabytes_and_no_more(bool chunked)
    {
        // A JPEG's end is marked, so what follows only adds to its size.
        var photo = Photo();
        using var fits = await UploadAsync([.. photo, .. new byte[ImageRules.MaxBytes - photo.Length]], chunked: chunked);
        using var tooLarge = await UploadAsync([.. photo, .. new byte[ImageRules.MaxBytes - photo.Length + 1]], chunked: chunked);

        fits.StatusCode.ShouldBe(HttpStatusCode.Created);
        await ShouldRefuseAsync(tooLarge, "Image", "Choose a photo of up to 5 MB.");
    }

    [Fact]
    public async Task A_shared_demo_restaurant_takes_no_uploads()
    {
        await TenantRows.MarkSeededAsync(sql, _tenant);

        using var refused = await UploadAsync(Photo());

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Forbidden, ErrorCatalogue.DemoActionBlocked.Code);
        (await ImagesAsync()).ShouldBeEmpty();
        Directory.Exists(Folder).ShouldBeFalse();
    }

    [Fact]
    public async Task Only_someone_who_edits_the_menu_of_every_store_uploads()
    {
        using var reader = await MemberAsync(allStores: true, Permissions.Menus.Read);
        using var oneStore = await MemberAsync(allStores: false, Permissions.Menus.Read, Permissions.Menus.Write);

        using var forbidden = await UploadAsync(Photo(), reader);
        using var limited = await UploadAsync(Photo(), oneStore);

        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ProblemResponse.ShouldBeAsync(limited, HttpStatusCode.Forbidden, ErrorCatalogue.AllStoresRequired.Code);
    }

    [Fact]
    public async Task Another_tenants_photo_cannot_be_shown()
    {
        var other = await TenantRows.AddPlacedTenantAsync(sql, "menu-image-b");
        var theirs = await InTenantAsync(async db =>
        {
            var image = db.MenuImages.Add(NewImage()).Entity;
            await db.SaveChangesAsync(Ct);
            return image.Id;
        }, other);

        using var refused = await SaveAsync(HttpMethod.Post, null, theirs);
        using var madeUp = await SaveAsync(HttpMethod.Post, null, Guid.NewGuid());

        await ShouldRefuseAsync(refused, "ImageId", "This photo is gone. Upload it again.");
        await ShouldRefuseAsync(madeUp, "ImageId", "This photo is gone. Upload it again.");
    }

    [Fact]
    public async Task A_photo_is_unused_from_the_moment_its_last_item_lets_go_of_it()
    {
        var first = (await UploadedAsync()).GetProperty("id").GetGuid();
        var second = (await UploadedAsync()).GetProperty("id").GetGuid();
        (await UnusedAsync()).ShouldBe([first, second], ignoreOrder: true);

        var burger = await SavedAsync(HttpMethod.Post, null, first);
        var special = await SavedAsync(HttpMethod.Post, null, first);
        (await UnusedAsync()).ShouldBe([second]);

        burger = await SavedAsync(HttpMethod.Put, burger, second);
        (await UnusedAsync()).ShouldBeEmpty();

        special = await SavedAsync(HttpMethod.Put, special, null);
        special.GetProperty("image").ValueKind.ShouldBe(JsonValueKind.Null);
        (await UnusedAsync()).ShouldBe([first]);

        await SavedAsync(HttpMethod.Put, burger, second);
        (await UnusedAsync()).ShouldBe([first]);
    }

    [Fact]
    public async Task An_item_shows_a_preset_image_instead_of_a_photo()
    {
        var photo = (await UploadedAsync()).GetProperty("id").GetGuid();
        var item = await SavedAsync(HttpMethod.Post, null, photo);

        item = await SavedAsync(HttpMethod.Put, item, null, "burger");

        var image = item.GetProperty("image");
        image.GetProperty("id").ValueKind.ShouldBe(JsonValueKind.Null);
        image.GetProperty("presetKey").GetString().ShouldBe("burger");
        image.GetProperty("small").GetProperty("url").GetString().ShouldBe("https://media.demo.localhost/presets/v1/burger.svg");
        (await UnusedAsync()).ShouldBe([photo]);
        var menu = await MenuAsync();
        JsonElement.DeepEquals(menu.GetProperty("items").EnumerateArray().Single().GetProperty("image"), image).ShouldBeTrue();
        menu.GetProperty("presetImages").EnumerateArray().Select(row => row.GetProperty("key").GetString())
            .ShouldBe(PresetImages.All.Select(preset => preset.Key));

        item = await SavedAsync(HttpMethod.Put, item, null);
        item.GetProperty("image").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_preset_image_must_exist_and_be_the_only_image()
    {
        var photo = (await UploadedAsync()).GetProperty("id").GetGuid();

        using var unknown = await SaveAsync(HttpMethod.Post, null, null, "../secret");
        using var both = await SaveAsync(HttpMethod.Post, null, photo, "burger");

        await ShouldRefuseAsync(unknown, "PresetImageKey", "Choose one of the preset images.");
        await ShouldRefuseAsync(both, "PresetImageKey", "Choose a preset image or an uploaded photo, not both.");
    }

    [Fact]
    public async Task A_shared_demo_restaurant_picks_preset_images()
    {
        var item = await SavedAsync(HttpMethod.Post, null, null);
        await TenantRows.MarkSeededAsync(sql, _tenant);

        item = await SavedAsync(HttpMethod.Put, item, null, "burger");
        var dish = PresetDishes.All[0];
        using var added = await _owner.PostAsJsonAsync($"{Items}/from-preset",
            new { presetKey = dish.Key, basePrice = new { amount = 800, currency = "USD" }, categoryIds = Array.Empty<Guid>() }, Ct);

        item.GetProperty("image").GetProperty("presetKey").GetString().ShouldBe("burger");
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(added)).GetProperty("image").GetProperty("presetKey").GetString().ShouldBe(dish.ImageKey);
    }

    [Fact]
    public async Task An_archived_item_keeps_its_photo()
    {
        var image = (await UploadedAsync()).GetProperty("id").GetGuid();
        var burger = await SavedAsync(HttpMethod.Post, null, image);
        var special = await SavedAsync(HttpMethod.Post, null, image);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{Items}/{burger.GetProperty("id").GetGuid()}");
        request.Headers.TryAddWithoutValidation("If-Match", burger.GetProperty("etag").GetString());
        using var archived = await _owner.SendAsync(request, Ct);
        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await SavedAsync(HttpMethod.Put, special, null);

        (await UnusedAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_photo_no_item_showed_for_a_week_is_deleted_with_its_files()
    {
        var unused = (await UploadedAsync()).GetProperty("id").GetGuid();
        var shown = (await UploadedAsync()).GetProperty("id").GetGuid();
        await SavedAsync(HttpMethod.Post, null, shown);
        var uploaded = TimeProvider.System.GetUtcNow();

        await RunJobAsync(uploaded.AddDays(7).AddMinutes(-5));
        (await ImagesAsync()).Count.ShouldBe(2);

        await RunJobAsync(uploaded.AddDays(7).AddMinutes(5));
        (await ImagesAsync()).ShouldBe([shown]);
        FileNames().ShouldBe([$"{shown:N}-1600.webp", $"{shown:N}-400.webp"], ignoreOrder: true);
        unused.ShouldNotBe(shown);
        var deleted = await InTenantAsync(db => db.AuditLog.SingleAsync(entry => entry.Action == "menuImage.deleted", Ct));
        deleted.EntityKey.ShouldNotBeNull().ShouldContain(unused.ToString());
        deleted.ActorName.ShouldBe("job:UnusedImagesJob");
    }

    [Fact]
    public async Task A_menu_keeps_at_most_100_photos_no_item_shows()
    {
        await InTenantAsync(async db =>
        {
            db.MenuImages.AddRange(Enumerable.Range(0, 100).Select(_ => NewImage()));
            return await db.SaveChangesAsync(Ct);
        });

        using var refused = await UploadAsync(Photo());

        await ProblemResponse.ShouldBeAsync(refused, HttpStatusCode.Conflict, ErrorCatalogue.MenuLimitReached.Code);
        (await ImagesAsync()).Count.ShouldBe(100);
    }

    [Fact]
    public async Task Photos_uploaded_at_the_same_moment_share_the_last_place()
    {
        await InTenantAsync(async db =>
        {
            db.MenuImages.AddRange(Enumerable.Range(0, 99).Select(_ => NewImage()));
            return await db.SaveChangesAsync(Ct);
        });
        var photo = Photo();

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => UploadAsync(photo)));

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        (await ImagesAsync()).Count.ShouldBe(100);
        Array.ForEach(responses, response => response.Dispose());
    }

    [Fact]
    public async Task An_upload_whose_files_cannot_be_kept_fails_and_is_cleaned_up_like_any_unused_photo()
    {
        await using var api = sql.Api.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IBlobStore>(new FullBlobStore())));
        using var browser = SignInRows.Browser(api, _host);
        await SignInRows.SignedInAsync(browser, _ownerEmail, _password);

        using var failed = await UploadAsync(Photo(), browser);

        failed.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await UnusedAsync()).Count.ShouldBe(1);
        await RunJobAsync(TimeProvider.System.GetUtcNow().AddDays(8));
        (await ImagesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_photo_whose_files_cannot_be_deleted_is_tried_again_and_does_not_hold_up_the_rest()
    {
        var stuck = (await UploadedAsync()).GetProperty("id").GetGuid();
        var other = (await UploadedAsync()).GetProperty("id").GetGuid();
        var later = TimeProvider.System.GetUtcNow().AddDays(8);

        await Should.ThrowAsync<InvalidOperationException>(() => RunJobAsync(later, new FailingBlobStore(stuck)));
        (await ImagesAsync()).ShouldBe([stuck]);

        await RunJobAsync(later);
        (await ImagesAsync()).ShouldBeEmpty();
        FileNames().ShouldBe([$"{other:N}-1600.webp", $"{other:N}-400.webp"], ignoreOrder: true);
    }

    private static MenuImage NewImage() =>
        new() { SmallWidth = 1, SmallHeight = 1, LargeWidth = 1, LargeHeight = 1, UnusedSinceUtc = TimeProvider.System.GetUtcNow().UtcDateTime };

    private static byte[] Photo()
    {
        using var bitmap = new SKBitmap(1000, 500);
        bitmap.Erase(SKColors.Orange);
        return bitmap.Encode(SKEncodedImageFormat.Jpeg, 80).ToArray();
    }

    private static async Task ShouldRefuseAsync(HttpResponseMessage response, string field, string message)
    {
        await ProblemResponse.ShouldBeAsync(response, HttpStatusCode.BadRequest, ErrorCatalogue.ValidationFailed.Code);
        var error = (await BodyAsync(response)).GetProperty("errors").EnumerateObject().ShouldHaveSingleItem();
        error.Name.ShouldBe(field);
        error.Value.EnumerateArray().Single().GetString().ShouldBe(message);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Ct));

    private List<string> FileNames() => [.. Directory.GetFiles(Folder).Select(file => Path.GetFileName(file))];

    private async Task<HttpResponseMessage> UploadAsync(byte[] file, HttpClient? browser = null, bool chunked = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Images) { Content = new ByteArrayContent(file) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Headers.TransferEncodingChunked = chunked;
        return await (browser ?? _owner).SendAsync(request, Ct);
    }

    private async Task<JsonElement> UploadedAsync()
    {
        using var response = await UploadAsync(Photo());
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<HttpResponseMessage> SaveAsync(HttpMethod method, JsonElement? item, Guid? imageId, string? presetImageKey = null)
    {
        using var request = new HttpRequestMessage(method, item is { } row ? $"{Items}/{row.GetProperty("id").GetGuid()}" : Items)
        {
            Content = JsonContent.Create(new
            {
                name = "Burger",
                basePrice = new { amount = 1450, currency = "USD" },
                taxCategoryId = _food,
                dietaryTags = Array.Empty<string>(),
                categoryIds = Array.Empty<Guid>(),
                modifierGroups = Array.Empty<object>(),
                imageId,
                presetImageKey,
            }),
        };
        if (item is { } current)
        {
            request.Headers.TryAddWithoutValidation("If-Match", current.GetProperty("etag").GetString());
        }

        return await _owner.SendAsync(request, Ct);
    }

    private async Task<JsonElement> SavedAsync(HttpMethod method, JsonElement? item, Guid? imageId, string? presetImageKey = null)
    {
        using var response = await SaveAsync(method, item, imageId, presetImageKey);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return await BodyAsync(response);
    }

    private async Task<JsonElement> MenuAsync()
    {
        using var response = await _owner.GetAsync("/api/backoffice/menu", Ct);
        return await BodyAsync(response);
    }

    private async Task<List<Guid>> ImagesAsync() => await InTenantAsync(db => db.MenuImages.Select(image => image.Id).ToListAsync(Ct));

    private async Task<List<Guid>> UnusedAsync() =>
        await InTenantAsync(db => db.MenuImages.Where(image => image.UnusedSinceUtc != null).Select(image => image.Id).ToListAsync(Ct));

    private async Task RunJobAsync(DateTimeOffset at, IBlobStore? blobs = null)
    {
        await using var services = sql.CreateServices(new FakeTimeProvider(at), services =>
        {
            services.AddSingleton(blobs ?? sql.Api.Services.GetRequiredService<IBlobStore>());
            services.AddLogging();
            services.AddScoped<AuditContextHolder>();
            services.AddScoped<UnusedImagesJob>();
        }, login: DbLogin.Jobs);

        // As the worker does it: only the job's own scope says who acts.
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AuditContextHolder>().Use(AuditContext.System($"job:{nameof(UnusedImagesJob)}"));
        await scope.ServiceProvider.GetRequiredService<UnusedImagesJob>().RunAsync(Ct);
    }

    private async Task<HttpClient> MemberAsync(bool allStores, params string[] permissions)
    {
        var email = SignInRows.NewEmail("member");
        var membership = await SignInRows.AddMemberWithRoleAsync(sql, _tenant, await SignInRows.AddAccountAsync(sql, email, _password), null, permissions);
        if (!allStores)
        {
            await InviteRows.LimitToFirstStoreAsync(sql, _tenant, membership);
        }

        return await SignedInAsync(email);
    }

    private async Task<HttpClient> SignedInAsync(string email)
    {
        var browser = SignInRows.Browser(sql.Api, _host);
        await SignInRows.SignedInAsync(browser, email, _password);
        return browser;
    }

    private async Task<T> InTenantAsync<T>(Func<DemoDbContext, Task<T>> work, Guid? tenant = null)
    {
        await using var services = sql.CreateServices(TimeProvider.System);
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(tenant ?? _tenant);
        return await work(scope.ServiceProvider.GetRequiredService<DemoDbContext>());
    }

    private sealed class FullBlobStore : IBlobStore
    {
        public Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => throw new IOException("Disk full.");

        public Task DeleteAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>A store that can't delete one image's files, and keeps every other file too.</summary>
    private sealed class FailingBlobStore(Guid stuck) : IBlobStore
    {
        public Task PutAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task DeleteAsync(string key, CancellationToken cancellationToken) =>
            key.Contains(stuck.ToString("N"), StringComparison.Ordinal) ? throw new IOException("In use.") : Task.CompletedTask;
    }
}
