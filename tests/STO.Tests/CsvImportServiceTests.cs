using System.Text;
using STO.Core.Enums;
using STO.Core.Models;
using STO.Data.Services;

namespace STO.Tests;

public class CsvImportServiceTests
{
    [Fact]
    public async Task ImportCharacters_EmptyMissingColumnsAndRowErrors()
    {
        await using var db = new SqliteDb();
        var account = db.Db.Accounts.Add(new Account { Gamertag = "Tag" }).Entity;
        await db.Db.SaveChangesAsync();
        var service = new CsvImportService(db.Db);

        var empty = await service.ImportCharactersAsync(StreamOf(""), account.Id);
        Assert.Contains("empty", empty.Errors[0], StringComparison.OrdinalIgnoreCase);

        var missing = await service.ImportCharactersAsync(StreamOf("Name\nAda"), account.Id);
        Assert.Contains("Missing required columns", missing.Errors[0]);

        var rows = await service.ImportCharactersAsync(StreamOf(
            "Name,Career,Faction,Level,ActiveShip\n" +
            ",Science,Federation,10,\n" +
            "Ada,Chef,Federation,10,Defiant\n" +
            "Bob,Science,NotAFaction,10,\n" +
            "Cara,Science,Federation,not-a-number,Galaxy\n"), account.Id);

        Assert.Equal(1, rows.Imported);
        Assert.Equal(3, rows.Errors.Count);
        var saved = db.Db.Characters.Single();
        Assert.Equal("Cara", saved.Name);
        Assert.Equal(65, saved.Level);
        Assert.Equal("Galaxy", saved.ActiveShip);
    }

    [Fact]
    public async Task ImportCharacters_SkipsDuplicates_AndExports()
    {
        await using var db = new SqliteDb();
        var account = db.Db.Accounts.Add(new Account { Gamertag = "Tag" }).Entity;
        await db.Db.SaveChangesAsync();
        var service = new CsvImportService(db.Db);
        var csv = "Name,Career,Faction,Level\nAda,tactical,romulanrepublic,40\nAda,Science,Federation,10\n";

        var first = await service.ImportCharactersAsync(StreamOf(csv), account.Id);
        var second = await service.ImportCharactersAsync(StreamOf(csv), account.Id);

        Assert.Equal(1, first.Imported);
        Assert.Equal(1, first.Skipped);
        Assert.Equal(0, second.Imported);
        Assert.Equal(2, second.Skipped);

        using var exported = await service.ExportCharactersAsync(account.Id);
        var (headers, rows) = STO.Core.Services.CsvHelper.Parse(exported);
        Assert.Equal(["Name", "Career", "Faction", "Level", "ActiveShip"], headers);
        Assert.Equal("Ada", rows[0][0]);
        Assert.Equal("", rows[0][4]);
    }

    [Fact]
    public async Task ImportInventory_CreatesItemsAndExports()
    {
        await using var db = new SqliteDb();
        var account = db.Db.Accounts.Add(new Account { Gamertag = "Tag" }).Entity;
        await db.Db.SaveChangesAsync();
        var character = db.Db.Characters.Add(new Character
        {
            Name = "Saru",
            Career = Career.Science,
            Faction = Faction.Federation,
            AccountId = account.Id
        }).Entity;
        db.Db.Items.Add(new Item { Name = "Existing Phaser" });
        await db.Db.SaveChangesAsync();
        var service = new CsvImportService(db.Db);

        var missing = await service.ImportInventoryAsync(StreamOf("ItemName\nX"), character.Id);
        Assert.Contains("Missing required columns", missing.Errors[0]);

        var empty = await service.ImportInventoryAsync(StreamOf(" \n"), character.Id);
        Assert.NotEmpty(empty.Errors);

        var imported = await service.ImportInventoryAsync(StreamOf(
            "ItemName,Quantity,Location,Rarity,Notes\n" +
            ",1,Bank,Epic,nope\n" +
            "Existing Phaser,4,Bank,Epic,kept\n" +
            "New Console,lots,NotAPlace,legendary,\n"), character.Id);

        Assert.Equal(2, imported.Imported);
        Assert.Single(imported.Errors);
        Assert.Equal(2, db.Db.Items.Count());
        var created = db.Db.InventoryItems.Single(i => i.Notes == null);
        Assert.Equal(1, created.Quantity);
        Assert.Equal(InventoryLocation.Equipped, created.Location);
        Assert.Null(created.Rarity);

        using var exported = await service.ExportInventoryAsync(character.Id);
        var (_, rows) = STO.Core.Services.CsvHelper.Parse(exported);
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r[3] == "");
    }

    [Fact]
    public async Task ImportValuableItems_LinksCharactersAndDefaults()
    {
        await using var db = new SqliteDb();
        var account = db.Db.Accounts.Add(new Account { Gamertag = "Tag" }).Entity;
        await db.Db.SaveChangesAsync();
        db.Db.Characters.Add(new Character
        {
            Name = "Saru",
            Career = Career.Science,
            Faction = Faction.Federation,
            AccountId = account.Id
        });
        await db.Db.SaveChangesAsync();
        var service = new CsvImportService(db.Db);

        var empty = await service.ImportValuableItemsAsync(StreamOf(""), account.Id);
        Assert.Contains("empty", empty.Errors[0], StringComparison.OrdinalIgnoreCase);

        var missing = await service.ImportValuableItemsAsync(StreamOf("Name\nBox"), account.Id);
        Assert.Contains("Missing required columns", missing.Errors[0]);

        var imported = await service.ImportValuableItemsAsync(StreamOf(
            "Name,ItemType,CharacterName,Location,Quantity,Notes\n" +
            ",PromoBox,Saru,Bank,1,\n" +
            "Box,NotAType,Saru,Bank,1,\n" +
            "Infinity,PromoBox,Missing,Mail,bad,note\n" +
            "Lobi,LobiItem,Saru,AccountBank,5,kept\n"), account.Id);

        Assert.Equal(2, imported.Imported);
        Assert.Contains(imported.Errors, e => e.Contains("Name is required"));
        Assert.Contains(imported.Errors, e => e.Contains("Invalid ItemType"));
        Assert.Contains(imported.Errors, e => e.Contains("not found"));
        var unlinked = db.Db.ValuableItems.Single(v => v.Name == "Infinity");
        Assert.Null(unlinked.CharacterId);
        Assert.Equal(1, unlinked.Quantity);
        Assert.Equal(InventoryLocation.Mail, unlinked.Location);
    }

    private static MemoryStream StreamOf(string text) => new(Encoding.UTF8.GetBytes(text));
}
