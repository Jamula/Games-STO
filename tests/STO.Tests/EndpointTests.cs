using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using STO.Core.Enums;
using STO.Core.Models;
using STO.Data;
using STO.Data.Context;
using STO.Discord.Commands;
using STO.Web.Endpoints;

namespace STO.Tests;

public class EndpointTests
{
    [Fact]
    public void DiscordCommandTypes_Load()
    {
        Assert.NotNull(typeof(AccountCommands));
        Assert.NotNull(typeof(CharacterCommands));
        Assert.NotNull(typeof(BuildCommands));
        Assert.NotNull(typeof(InventoryCommands));
        Assert.NotNull(typeof(ReputationCommands));
        Assert.NotNull(typeof(ValuableCommands));
    }

    [Fact]
    public async Task AccountAndCharacterEndpoints_CoverFoundAndMissing()
    {
        await using var host = await ApiHost.StartAsync();
        var created = await host.Client.PostAsJsonAsync("/api/accounts", new Account { Gamertag = "Tag", Nickname = "Nick" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var account = await created.Content.ReadFromJsonAsync<Account>();
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/accounts/{account!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/accounts/999")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/accounts/by-gamertag/Tag")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/accounts/by-gamertag/Missing")).StatusCode);

        account.Notes = "edited";
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/accounts/{account.Id}", account)).StatusCode);

        var characterResponse = await host.Client.PostAsJsonAsync("/api/characters", new Character
        {
            Name = "Saru",
            Career = Career.Science,
            Faction = Faction.Federation,
            AccountId = account.Id
        });
        Assert.Equal(HttpStatusCode.Created, characterResponse.StatusCode);
        var character = await characterResponse.Content.ReadFromJsonAsync<Character>();
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/characters")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/characters/{character!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/characters/999")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/characters/{character.Id}/details")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/characters/999/details")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/accounts/{account.Id}/characters")).StatusCode);
        character.Level = 40;
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/characters/{character.Id}", character)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/characters/{character.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/characters/999")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/accounts/{account.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/accounts/999")).StatusCode);
    }

    [Fact]
    public async Task BuildInventoryReputationAndValuableEndpoints_CoverRoutes()
    {
        await using var host = await ApiHost.StartAsync();
        int accountId;
        int characterId;
        int itemId;
        using (var scope = host.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoDbContext>();
            var account = db.Accounts.Add(new Account { Gamertag = "Tag" }).Entity;
            await db.SaveChangesAsync();
            var character = db.Characters.Add(new Character
            {
                Name = "Saru",
                Career = Career.Engineering,
                Faction = Faction.Federation,
                AccountId = account.Id
            }).Entity;
            var item = db.Items.Add(new Item { Name = "Phaser" }).Entity;
            await db.SaveChangesAsync();
            accountId = account.Id;
            characterId = character.Id;
            itemId = item.Id;
        }

        var buildResponse = await host.Client.PostAsJsonAsync("/api/builds", new Build
        {
            Name = "Dewey",
            Type = BuildType.Space,
            CharacterId = characterId,
            IsActive = true
        });
        var build = await buildResponse.Content.ReadFromJsonAsync<Build>();
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/builds/active")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/builds/{build!.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/builds/999")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/characters/{characterId}/builds")).StatusCode);
        build.Notes = "n";
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/builds/{build.Id}", build)).StatusCode);

        var slotResponse = await host.Client.PostAsJsonAsync($"/api/builds/{build.Id}/slots", new BuildSlot { SlotName = "Fore" });
        var slot = await slotResponse.Content.ReadFromJsonAsync<BuildSlot>();
        slot!.Notes = "front";
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/builds/slots/{slot.Id}", slot)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/builds/slots/{slot.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/builds/slots/999")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/builds/{build.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/builds/999")).StatusCode);

        var inventoryResponse = await host.Client.PostAsJsonAsync("/api/inventory", new InventoryItem
        {
            ItemId = itemId,
            CharacterId = characterId,
            Quantity = 1,
            Location = InventoryLocation.Bank
        });
        var inventory = await inventoryResponse.Content.ReadFromJsonAsync<InventoryItem>();
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/inventory/character/{characterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/inventory/character/{characterId}/location/Bank")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/inventory/search?q=phas")).StatusCode);
        inventory!.Quantity = 2;
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/inventory/{inventory.Id}", inventory)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/inventory/{inventory.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/inventory/999")).StatusCode);

        var reputation = new Reputation { CharacterId = characterId, Faction = ReputationFaction.IconianResistance, Tier = 2 };
        using (var scope = host.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StoDbContext>();
            db.Reputations.Add(reputation);
            await db.SaveChangesAsync();
        }
        reputation.Tier = 4;
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync("/api/reputation", reputation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/reputation/character/{characterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/reputation/character/{characterId}/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/reputation/account/{accountId}")).StatusCode);

        var valuableResponse = await host.Client.PostAsJsonAsync("/api/valuables", new ValuableItem
        {
            Name = "Promo",
            ItemType = ItemType.PromoBox,
            AccountId = accountId,
            Quantity = 1
        });
        var valuable = await valuableResponse.Content.ReadFromJsonAsync<ValuableItem>();
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/valuables")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync($"/api/valuables/account/{accountId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/valuables/search?q=pro")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/valuables/summary")).StatusCode);
        valuable!.Quantity = 2;
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/valuables/{valuable.Id}", valuable)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/valuables/{valuable.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/valuables/999")).StatusCode);
    }

    private sealed class ApiHost : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required HttpClient Client { get; init; }
        public required string DbPath { get; init; }

        public static async Task<ApiHost> StartAsync()
        {
            var dbPath = Path.Combine(Path.GetTempPath(), $"sto-api-{Guid.NewGuid():N}.db");
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Services.AddStoData($"Data Source={dbPath}");
            builder.Services.ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.PropertyNameCaseInsensitive = true;
                options.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
            });
            var app = builder.Build();
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<StoDbContext>();
                await db.Database.EnsureCreatedAsync();
            }

            app.MapAccountEndpoints();
            app.MapCharacterEndpoints();
            app.MapBuildEndpoints();
            app.MapInventoryEndpoints();
            app.MapReputationEndpoints();
            app.MapValuableItemEndpoints();
            await app.StartAsync();
            return new ApiHost { App = app, Client = app.GetTestClient(), DbPath = dbPath };
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await App.StopAsync();
            await App.DisposeAsync();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try
            {
                if (File.Exists(DbPath))
                    File.Delete(DbPath);
            }
            catch (IOException)
            {
            }
        }
    }
}
