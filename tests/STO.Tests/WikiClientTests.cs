using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using STO.Core.Enums;
using STO.Wiki;

namespace STO.Tests;

public class WikiClientTests
{
    [Fact]
    public async Task GetCategoryMembers_PaginatesAndSkipsMalformedPayload()
    {
        var calls = 0;
        var client = Client(request =>
        {
            calls++;
            var url = request.RequestUri!.ToString();
            if (url.Contains("not-json", StringComparison.Ordinal))
                return Text("not-json");
            if (!url.Contains("cmcontinue"))
            {
                return Json("""
                    {"query":{"categorymembers":[{"pageid":1,"title":"Phaser"}]},"continue":{"cmcontinue":"next"}}
                    """);
            }

            return Json("""{"query":{"categorymembers":[{"pageid":2,"title":"Beam"}]}}""");
        });

        var members = await client.GetCategoryMembersAsync("Space_weapons");
        Assert.Equal(["Phaser", "Beam"], members.Select(m => m.Title));

        var malformed = await client.GetCategoryMembersAsync("not-json");
        Assert.Empty(malformed);

        var empty = await Client(_ => Json("""{"query":{}}""")).GetCategoryMembersAsync("Empty");
        Assert.Empty(empty);
        Assert.True(calls >= 2);
    }

    [Fact]
    public async Task GetPageContent_SkipsMissingAndReturnsWikitext()
    {
        var client = Client(_ => Json("""
            {"query":{"pages":{"-1":{"missing":""},"10":{"revisions":[{"*":"Hello wiki"}]}}}}
            """));

        Assert.Equal("Hello wiki", await client.GetPageContentAsync("Phaser"));
        Assert.Null(await Client(_ => Json("""{"query":{"pages":{"-1":{"missing":""}}}}""")).GetPageContentAsync("Gone"));
        Assert.Null(await Client(_ => Json("""{"query":{"pages":{"10":{"revisions":[{"content":"no star"}]}}}}""")).GetPageContentAsync("NoStar"));
        Assert.Null(await Client(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)).GetPageContentAsync("Err"));
        Assert.Null(await Client(_ => Text("{")).GetPageContentAsync("Bad"));
    }

    [Fact]
    public async Task SearchPages_MapsSnippetAndOmitsMissingSnippet()
    {
        var client = Client(_ => Json("""
            {"query":{"search":[{"pageid":3,"title":"Phaser","snippet":"A weapon"},{"pageid":4,"title":"Shield"}]}}
            """));

        var results = await client.SearchPagesAsync("phaser");

        Assert.Equal("A weapon", results[0].Snippet);
        Assert.Equal(string.Empty, results[1].Snippet);
        Assert.Empty(await Client(_ => Json("""{"query":{}}""")).SearchPagesAsync("none"));
    }

    [Fact]
    public async Task GetJson_RetriesRateLimit_AndHonorsCancellation()
    {
        var attempts = 0;
        var client = Client(_ =>
        {
            attempts++;
            if (attempts == 1)
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
                return limited;
            }

            return Json("""{"query":{"search":[]}}""");
        });

        Assert.Empty(await client.SearchPagesAsync("again"));
        Assert.Equal(2, attempts);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetPageContentAsync("Late", cts.Token));

        using var during = new CancellationTokenSource();
        var hanging = new WikiApiClient(
            new HttpClient(new DelayingHandler()),
            NullLogger<WikiApiClient>.Instance);
        var pending = hanging.GetPageContentAsync("Slow", during.Token);
        during.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task WikiSync_CreatesAndUpdates_AndStopsWhenCancelled()
    {
        await using var db = new SqliteDb();
        var pages = 0;
        var api = Client(request =>
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("categorymembers", StringComparison.Ordinal))
            {
                if (url.Contains("Category:Space_weapons", StringComparison.Ordinal) ||
                    url.Contains("Category:Personal_ground_traits", StringComparison.Ordinal))
                {
                    return Json("""{"query":{"categorymembers":[{"pageid":1,"title":"Sample Page"}]}}""");
                }

                return Json("""{"query":{"categorymembers":[]}}""");
            }

            pages++;
            var body = pages switch
            {
                1 => "A useful wiki description for the first sync.\n{{infobox | rarity = Rare | obtained = Event | set = First Set }}",
                3 => "Updated wiki description that replaces the original text.\n{{infobox | rarity = Epic | obtained = Lockbox | set = Second Set }}",
                _ => "A trait description long enough to store.\n{{infobox | type = Ground | obtained = Event }}"
            };
            return Json("{\"query\":{\"pages\":{\"1\":{\"revisions\":[{\"*\":" + JsonEscape(body) + "}]}}}}");
        });
        var sync = new WikiSyncService(api, new WikiParserService(), db.Db, NullLogger<WikiSyncService>.Instance);

        await sync.SyncAllAsync();
        db.Db.ChangeTracker.Clear();
        var created = db.Db.Items.Single();
        Assert.Equal(ItemType.SpaceWeapon, created.Type);
        Assert.Equal(ItemRarity.Rare, created.DefaultRarity);
        Assert.NotNull(created.Description);
        Assert.Equal(TraitType.PersonalGround, db.Db.Traits.Single().Type);

        await sync.SyncItemsAsync();
        db.Db.ChangeTracker.Clear();
        await sync.SyncTraitsAsync();
        db.Db.ChangeTracker.Clear();
        var updated = db.Db.Items.Single();
        Assert.Contains("Updated wiki description", updated.Description);
        Assert.Equal(ItemRarity.Epic, updated.DefaultRarity);
        Assert.Equal("Lockbox", updated.Source);
        Assert.Equal("Second Set", updated.SetName);
        Assert.Contains("trait description", db.Db.Traits.Single().Description);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sync.SyncItemsAsync(cts.Token));
    }

    [Fact]
    public void AddWikiServices_RegistersParser()
    {
        var services = new ServiceCollection();
        services.AddWikiServices();
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetService<WikiParserService>());
        Assert.NotNull(provider.GetRequiredService<WikiApiClient>());
    }

    private static string JsonEscape(string value) =>
        System.Text.Json.JsonSerializer.Serialize(value);

    private static WikiApiClient Client(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
        new(new HttpClient(new StubHandler(responder)), NullLogger<WikiApiClient>.Instance);

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private static HttpResponseMessage Text(string text) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(text, Encoding.UTF8, "text/plain")
        };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class DelayingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
