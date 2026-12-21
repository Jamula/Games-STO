using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using STO.Core.Enums;
using STO.Core.Models;
using STO.Data;
using STO.Data.Context;
using STO.Data.Services;

namespace STO.Tests;

public class DataServiceTests
{
    [Fact]
    public async Task AccountService_CreateGetUpdateDelete()
    {
        await using var db = new SqliteDb();
        var service = new AccountService(db.Db);
        var created = await service.CreateAsync(new Account { Gamertag = "Tag", Nickname = "Nick", Notes = "n" });

        Assert.Equal(created.Id, (await service.GetByIdAsync(created.Id))!.Id);
        Assert.Equal("Tag", (await service.GetByGamertagAsync("Tag"))!.Gamertag);
        Assert.Single(await service.GetAllAsync());

        created.Notes = "updated";
        await service.UpdateAsync(created);
        Assert.Equal("updated", (await service.GetByIdAsync(created.Id))!.Notes);

        Assert.False(await service.DeleteAsync(999));
        Assert.True(await service.DeleteAsync(created.Id));
        Assert.Null(await service.GetByIdAsync(created.Id));
    }

    [Fact]
    public async Task CharacterService_FiltersAndIncludesDetails()
    {
        await using var db = new SqliteDb();
        var accounts = new AccountService(db.Db);
        var characters = new CharacterService(db.Db);
        var account = await accounts.CreateAsync(new Account { Gamertag = "Tag" });
        var other = await accounts.CreateAsync(new Account { Gamertag = "Other" });
        var created = await characters.CreateAsync(new Character
        {
            Name = "Saru",
            Career = Career.Science,
            Faction = Faction.Federation,
            AccountId = account.Id
        });
        await characters.CreateAsync(new Character
        {
            Name = "Martok",
            Career = Career.Tactical,
            Faction = Faction.KlingonDefenseForce,
            AccountId = other.Id
        });

        var item = new Item { Name = "Phaser" };
        db.Db.Items.Add(item);
        var build = new Build { Name = "Space", Type = BuildType.Space, CharacterId = created.Id, IsActive = true };
        db.Db.Builds.Add(build);
        await db.Db.SaveChangesAsync();
        db.Db.BuildSlots.Add(new BuildSlot { BuildId = build.Id, SlotName = "Fore", ItemId = item.Id });
        db.Db.InventoryItems.Add(new InventoryItem { CharacterId = created.Id, ItemId = item.Id, Quantity = 2 });
        db.Db.Reputations.Add(new Reputation { CharacterId = created.Id, Faction = ReputationFaction.IconianResistance, Tier = 5 });
        var trait = new Trait { Name = "Ablative", Type = TraitType.Starship };
        db.Db.Traits.Add(trait);
        await db.Db.SaveChangesAsync();
        db.Db.CharacterTraits.Add(new CharacterTrait { CharacterId = created.Id, TraitId = trait.Id });
        db.Db.AdmiraltyShips.Add(new AdmiraltyShip { CharacterId = created.Id, Name = "Galaxy" });
        db.Db.DoffAssignments.Add(new DoffAssignment { CharacterId = created.Id, Name = "Scan" });
        await db.Db.SaveChangesAsync();

        Assert.Equal(2, (await characters.GetAllAsync()).Count);
        Assert.Single(await characters.GetByAccountIdAsync(account.Id));
        var details = await characters.GetWithFullDetailsAsync(created.Id);
        Assert.NotNull(details);
        Assert.NotEmpty(details.Builds);
        Assert.NotEmpty(details.InventoryItems);
        Assert.NotEmpty(details.Reputations);
        Assert.NotEmpty(details.CharacterTraits);
        Assert.NotEmpty(details.AdmiraltyShips);
        Assert.NotEmpty(details.DoffAssignments);
        Assert.Null(await characters.GetWithFullDetailsAsync(999));

        created.Level = 50;
        await characters.UpdateAsync(created);
        Assert.Equal(50, (await characters.GetByIdAsync(created.Id))!.Level);
        Assert.False(await characters.DeleteAsync(999));
        Assert.True(await characters.DeleteAsync(created.Id));
    }

    [Fact]
    public async Task BuildInventoryReputationAndValuableServices_CoverCrudAndQueries()
    {
        await using var db = new SqliteDb();
        var account = await new AccountService(db.Db).CreateAsync(new Account { Gamertag = "Tag" });
        var character = await new CharacterService(db.Db).CreateAsync(new Character
        {
            Name = "Saru",
            Career = Career.Science,
            Faction = Faction.Federation,
            AccountId = account.Id
        });
        var item = new Item { Name = "Phaser Bank" };
        db.Db.Items.Add(item);
        await db.Db.SaveChangesAsync();

        var builds = new BuildService(db.Db);
        var build = await builds.CreateAsync(new Build
        {
            Name = "Dewey",
            Type = BuildType.Space,
            CharacterId = character.Id,
            IsActive = true,
            ShipName = "Crossfield"
        });
        var inactive = await builds.CreateAsync(new Build
        {
            Name = "Parked",
            Type = BuildType.Ground,
            CharacterId = character.Id,
            IsActive = false
        });
        var slot = await builds.AddSlotAsync(new BuildSlot { BuildId = build.Id, SlotName = "Fore", ItemId = item.Id, Position = 1 });
        slot.Notes = "front";
        await builds.UpdateSlotAsync(slot);
        build.Notes = "notes";
        await builds.UpdateAsync(build);

        Assert.NotNull(await builds.GetByIdAsync(build.Id));
        Assert.Equal(2, (await builds.GetByCharacterIdAsync(character.Id)).Count);
        Assert.Single(await builds.GetActiveBuildsAsync());
        Assert.False(await builds.RemoveSlotAsync(999));
        Assert.True(await builds.RemoveSlotAsync(slot.Id));
        Assert.False(await builds.DeleteAsync(999));
        Assert.True(await builds.DeleteAsync(inactive.Id));

        var inventory = new InventoryService(db.Db);
        var stored = await inventory.AddItemAsync(new InventoryItem
        {
            ItemId = item.Id,
            CharacterId = character.Id,
            Quantity = 3,
            Location = InventoryLocation.Bank,
            Rarity = ItemRarity.Epic
        });
        stored.Quantity = 4;
        await inventory.UpdateItemAsync(stored);
        Assert.Single(await inventory.GetByCharacterIdAsync(character.Id));
        Assert.Single(await inventory.GetByLocationAsync(character.Id, InventoryLocation.Bank));
        Assert.Empty(await inventory.GetByLocationAsync(character.Id, InventoryLocation.Mail));
        Assert.Single(await inventory.SearchAcrossAccountsAsync("phaser"));
        Assert.Empty(await inventory.SearchAcrossAccountsAsync("nope"));
        Assert.False(await inventory.RemoveItemAsync(999));
        Assert.True(await inventory.RemoveItemAsync(stored.Id));

        var reputation = new ReputationService(db.Db);
        var rep = new Reputation { CharacterId = character.Id, Faction = ReputationFaction.DeltaAlliance, Tier = 1, Progress = 10 };
        db.Db.Reputations.Add(rep);
        await db.Db.SaveChangesAsync();
        rep.Tier = 6;
        await reputation.UpdateAsync(rep);
        Assert.Single(await reputation.GetByCharacterIdAsync(character.Id));
        Assert.Equal(6, (await reputation.GetReputationSummaryAsync(character.Id)).Single().Tier);
        Assert.Single(await reputation.GetAllForAccountAsync(account.Id));
        Assert.Empty(await reputation.GetAllForAccountAsync(999));

        var valuables = new ValuableItemService(db.Db);
        var valuable = await valuables.AddAsync(new ValuableItem
        {
            Name = "Infinity Promo Box",
            ItemType = ItemType.PromoBox,
            AccountId = account.Id,
            CharacterId = character.Id,
            Quantity = 2,
            Location = InventoryLocation.AccountBank
        });
        valuable.Quantity = 3;
        await valuables.UpdateAsync(valuable);
        Assert.Single(await valuables.GetAllAsync());
        Assert.Single(await valuables.GetByAccountIdAsync(account.Id));
        Assert.Single(await valuables.SearchAsync("promo"));
        Assert.Equal(3, (await valuables.GetSummaryAsync())[ItemType.PromoBox.ToString()]);
        Assert.False(await valuables.RemoveAsync(999));
        Assert.True(await valuables.RemoveAsync(valuable.Id));
    }

    [Fact]
    public async Task SeedData_IsIdempotent_AndSkipsExistingReputations()
    {
        await using var db = new SqliteDb();
        await SeedData.SeedDemoDataAsync(db.Db);
        var firstCount = await db.Db.Accounts.CountAsync();
        await SeedData.SeedDemoDataAsync(db.Db);
        Assert.Equal(firstCount, await db.Db.Accounts.CountAsync());
        Assert.True(await db.Db.Items.AnyAsync());

        var character = await db.Db.Characters.Include(c => c.Reputations).FirstAsync();
        var before = character.Reputations.Count;
        SeedData.InitializeReputations(character);
        Assert.Equal(before, character.Reputations.Count);
        Assert.Equal(Enum.GetValues<ReputationFaction>().Length, before);

        await SeedData.SeedAsync(db.Db);
        Assert.True(await db.Db.Traits.AnyAsync());
    }

    [Fact]
    public void StoDbContextFactory_CreatesSqliteContext()
    {
        using var context = new StoDbContextFactory().CreateDbContext([]);
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", context.Database.ProviderName);
    }

    [Fact]
    public void AddStoData_RegistersServices()
    {
        var services = new ServiceCollection();
        services.AddStoData("Data Source=:memory:");
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetService(typeof(STO.Core.Services.IAccountService)));
        Assert.NotNull(scope.ServiceProvider.GetService(typeof(STO.Core.Services.ICsvImportService)));
    }
}
