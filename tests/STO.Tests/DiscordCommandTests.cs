using STO.Core.Enums;
using STO.Core.Models;
using STO.Data.Services;
using STO.Discord.Commands;

namespace STO.Tests;

public class DiscordCommandTests
{
    [Fact]
    public async Task AccountCommands_CoverEmptyListDetailsAndDuplicates()
    {
        await using var db = new SqliteDb();
        var accounts = new AccountService(db.Db);
        var commands = new AccountCommands(accounts);
        var ctx = RecordingSlashContext.Create();

        await commands.ListAsync(ctx);
        Assert.Contains("No accounts", ctx.Messages[^1]);

        await commands.InfoAsync(ctx, "missing");
        Assert.Contains("not found", ctx.Messages[^1]);

        await commands.AddAsync(ctx, "Tag", "Nick", "notes");
        db.Db.Characters.Add(new Character { Name = "Saru", Career = Career.Science, Faction = Faction.Federation, AccountId = db.Db.Accounts.Single().Id });
        await db.Db.SaveChangesAsync();
        await commands.InfoAsync(ctx, "Tag");
        await commands.AddAsync(ctx, "Tag", "Nick", "notes");
        Assert.Contains("already exists", ctx.Messages[^1]);

        await commands.ListAsync(ctx);
        await commands.InfoAsync(ctx, "Tag");
        Assert.NotEmpty(ctx.Embeds);

        var id = db.Db.Accounts.Single().Id;
        await commands.DeleteAsync(ctx, id);
        await commands.DeleteAsync(ctx, 999);
        Assert.Contains("not found", ctx.Messages[^1]);
    }

    [Fact]
    public async Task CharacterCommands_CoverValidationColorsAndOverflow()
    {
        await using var db = new SqliteDb();
        var accounts = new AccountService(db.Db);
        var characters = new CharacterService(db.Db);
        var commands = new CharacterCommands(characters, accounts);
        var ctx = RecordingSlashContext.Create();
        var account = await accounts.CreateAsync(new Account { Gamertag = "Tag" });

        await commands.ListAsync(ctx);
        Assert.Contains("No characters", ctx.Messages[^1]);
        await commands.InfoAsync(ctx, 999);
        await commands.AddAsync(ctx, "Bad", account.Id, "Cook", "Federation");
        Assert.Contains("Invalid career", ctx.Messages[^1]);
        await commands.AddAsync(ctx, "Bad", account.Id, "Science", "Nope");
        Assert.Contains("Invalid faction", ctx.Messages[^1]);

        foreach (var faction in new[] { "Federation", "KlingonDefenseForce", "RomulanRepublic", "JemHadar", "Dominion", "TOS" })
        {
            await commands.AddAsync(ctx, faction, account.Id, "Science", faction, 65, faction == "Federation" ? "Crossfield" : null);
            await commands.InfoAsync(ctx, db.Db.Characters.Single(c => c.Name == faction).Id);
        }

        for (var i = 0; i < 21; i++)
            await characters.CreateAsync(new Character { Name = $"Extra{i}", Career = Career.Tactical, Faction = Faction.Discovery, AccountId = account.Id });

        await commands.ListAsync(ctx);
        Assert.Contains("Showing 25", ctx.Embeds[^1].Footer?.Text);

        var created = db.Db.Characters.First(c => c.Name == "Federation");
        created.Notes = "bridge";
        db.Db.Builds.Add(new Build { Name = "Dewey", Type = BuildType.Space, ShipName = "Crossfield", CharacterId = created.Id });
        await db.Db.SaveChangesAsync();
        await commands.InfoAsync(ctx, created.Id);
        Assert.Contains("Federation", ctx.Embeds[^1].Title);

        await commands.DeleteAsync(ctx, created.Id);
        await commands.DeleteAsync(ctx, 999);
        Assert.Contains("not found", ctx.Messages[^1]);
    }

    [Fact]
    public async Task BuildCommands_CoverMissingAndPopulatedBuilds()
    {
        await using var db = new SqliteDb();
        var accounts = new AccountService(db.Db);
        var characters = new CharacterService(db.Db);
        var builds = new BuildService(db.Db);
        var commands = new BuildCommands(builds, characters);
        var ctx = RecordingSlashContext.Create();
        var account = await accounts.CreateAsync(new Account { Gamertag = "Tag" });
        var character = await characters.CreateAsync(new Character { Name = "Saru", Career = Career.Science, Faction = Faction.Federation, AccountId = account.Id });

        await commands.ListAsync(ctx, character.Id);
        await commands.ActiveAsync(ctx);
        await commands.InfoAsync(ctx, 999);
        await commands.AddAsync(ctx, character.Id, "Bad", "Shuttle");
        Assert.Contains("Invalid type", ctx.Messages[^1]);
        await commands.DeleteAsync(ctx, 999);

        await commands.AddAsync(ctx, character.Id, "Space", "Space", "Crossfield", "keep moving");
        await commands.AddAsync(ctx, character.Id, "Ground", "Ground");
        var space = db.Db.Builds.Single(b => b.Name == "Space");
        var item = db.Db.Items.Add(new Item { Name = "Phaser" }).Entity;
        await db.Db.SaveChangesAsync();
        db.Db.BuildSlots.Add(new BuildSlot { BuildId = space.Id, SlotName = "Fore", Position = 1, ItemId = item.Id, Notes = "front" });
        db.Db.BuildSlots.Add(new BuildSlot { BuildId = space.Id, SlotName = "Aft", Position = 0 });
        var ground = db.Db.Builds.Single(b => b.Name == "Ground");
        ground.IsActive = false;
        await db.Db.SaveChangesAsync();

        await commands.ListAsync(ctx, character.Id);
        await commands.InfoAsync(ctx, space.Id);
        await commands.ActiveAsync(ctx);
        await commands.DeleteAsync(ctx, space.Id);
        Assert.Contains("deleted", ctx.Messages[^1]);
        Assert.Contains("Slots", string.Join(" ", ctx.Embeds.SelectMany(e => e.Fields.Select(f => f.Name))));
    }

    [Fact]
    public async Task InventoryCommands_CoverSearchLimitsAndValidation()
    {
        await using var db = new SqliteDb();
        var accounts = new AccountService(db.Db);
        var characters = new CharacterService(db.Db);
        var inventory = new InventoryService(db.Db);
        var commands = new InventoryCommands(inventory, characters);
        var ctx = RecordingSlashContext.Create();
        var account = await accounts.CreateAsync(new Account { Gamertag = "Tag" });
        var character = await characters.CreateAsync(new Character { Name = "Saru", Career = Career.Science, Faction = Faction.Federation, AccountId = account.Id });
        var item = db.Db.Items.Add(new Item { Name = "Phaser" }).Entity;
        await db.Db.SaveChangesAsync();

        await commands.ListAsync(ctx, character.Id);
        await commands.SearchAsync(ctx, "missing");
        await commands.AddAsync(ctx, character.Id, item.Id, 1, "Nowhere");
        Assert.Contains("Invalid location", ctx.Messages[^1]);
        await commands.AddAsync(ctx, character.Id, item.Id, 1, "Bank", "Legendary");
        Assert.Contains("Invalid rarity", ctx.Messages[^1]);
        await commands.RemoveAsync(ctx, 999);

        for (var i = 0; i < 11; i++)
            await inventory.AddItemAsync(new InventoryItem { CharacterId = character.Id, ItemId = item.Id, Quantity = 1, Location = InventoryLocation.Bank, Rarity = ItemRarity.Epic });
        for (var i = 0; i < 16; i++)
            await inventory.AddItemAsync(new InventoryItem { CharacterId = character.Id, ItemId = item.Id, Quantity = 1, Location = InventoryLocation.Mail, Rarity = ItemRarity.Rare });

        await commands.AddAsync(ctx, character.Id, item.Id, 2, "Inventory", "VeryRare");
        await commands.ListAsync(ctx, character.Id);
        await commands.SearchAsync(ctx, "phaser");
        Assert.Contains("Showing 15", ctx.Embeds[^1].Footer?.Text);
        var added = db.Db.InventoryItems.OrderByDescending(i => i.Id).First();
        await commands.RemoveAsync(ctx, added.Id);
        Assert.Contains("removed", ctx.Messages[^1]);
    }

    [Fact]
    public async Task ReputationCommands_CoverEmptySummaryAndAccountGroups()
    {
        await using var db = new SqliteDb();
        var accounts = new AccountService(db.Db);
        var characters = new CharacterService(db.Db);
        var reputation = new ReputationService(db.Db);
        var commands = new ReputationCommands(reputation, characters);
        var ctx = RecordingSlashContext.Create();
        var account = await accounts.CreateAsync(new Account { Gamertag = "Tag" });
        var character = await characters.CreateAsync(new Character { Name = "Saru", Career = Career.Science, Faction = Faction.Federation, AccountId = account.Id });

        await commands.ShowAsync(ctx, character.Id);
        await commands.SummaryAsync(ctx, character.Id);
        await commands.AccountAsync(ctx, account.Id);
        Assert.Contains("No reputation", ctx.Messages[^1]);

        db.Db.Reputations.Add(new Reputation { CharacterId = character.Id, Faction = ReputationFaction.IconianResistance, Tier = 6, Progress = 1000 });
        db.Db.Reputations.Add(new Reputation { CharacterId = character.Id, Faction = ReputationFaction.DeltaAlliance, Tier = 2, Progress = 10 });
        db.Db.Reputations.Add(new Reputation { CharacterId = character.Id, Faction = ReputationFaction.TaskForceOmega, Tier = 0, Progress = 0 });
        await db.Db.SaveChangesAsync();

        await commands.ShowAsync(ctx, character.Id);
        await commands.SummaryAsync(ctx, character.Id);
        await commands.AccountAsync(ctx, account.Id);
        Assert.Contains("Reputation", ctx.Embeds[^1].Title);
    }

    [Fact]
    public async Task ValuableCommands_CoverListSummarySearchAndValidation()
    {
        await using var db = new SqliteDb();
        var valuables = new ValuableItemService(db.Db);
        var commands = new ValuableCommands(valuables);
        var ctx = RecordingSlashContext.Create();
        var account = db.Db.Accounts.Add(new Account { Gamertag = "Tag" }).Entity;
        await db.Db.SaveChangesAsync();
        var character = db.Db.Characters.Add(new Character { Name = "Saru", Career = Career.Science, Faction = Faction.Federation, AccountId = account.Id }).Entity;
        await db.Db.SaveChangesAsync();

        await commands.ListAsync(ctx);
        await commands.SummaryAsync(ctx);
        await commands.SearchAsync(ctx, "none");
        await commands.AddAsync(ctx, "Box", account.Id, "NotAType");
        Assert.Contains("Invalid type", ctx.Messages[^1]);
        await commands.RemoveAsync(ctx, 999);

        await commands.AddAsync(ctx, "Promo", account.Id, "PromoBox", 2, character.Id, "keep");
        await valuables.AddAsync(new ValuableItem { Name = "Loose", ItemType = ItemType.LobiItem, AccountId = account.Id, Quantity = 1 });
        await commands.ListAsync(ctx);
        await commands.SummaryAsync(ctx);
        await commands.SearchAsync(ctx, "promo");
        Assert.NotEmpty(ctx.Embeds);
        var id = db.Db.ValuableItems.Single(v => v.Name == "Promo").Id;
        await commands.RemoveAsync(ctx, id);
        Assert.Contains("removed", ctx.Messages[^1]);
    }
}
