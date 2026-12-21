using STO.Core.Enums;
using STO.Core.Models;
using STO.Data.Services;

namespace STO.Tests;

public class MarkdownSyncServiceTests
{
    [Fact]
    public async Task GenerateAndExport_WritesCareerFiles_AndHandlesMissingBuild()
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
        var item = db.Db.Items.Add(new Item { Name = "Phaser" }).Entity;
        await db.Db.SaveChangesAsync();
        var space = db.Db.Builds.Add(new Build
        {
            Name = "Space",
            Type = BuildType.Space,
            CharacterId = character.Id,
            ShipName = "Crossfield",
            Notes = "Keep moving"
        }).Entity;
        var ground = db.Db.Builds.Add(new Build
        {
            Name = "Ground",
            Type = BuildType.Ground,
            CharacterId = character.Id
        }).Entity;
        await db.Db.SaveChangesAsync();
        db.Db.BuildSlots.Add(new BuildSlot { BuildId = space.Id, SlotName = "Fore", Position = 1, ItemId = item.Id });
        db.Db.BuildSlots.Add(new BuildSlot { BuildId = space.Id, SlotName = "Aft", Position = 0 });
        await db.Db.SaveChangesAsync();
        var characterId = character.Id;
        var spaceId = space.Id;
        var groundId = ground.Id;

        db.Db.ChangeTracker.Clear();
        var service = new MarkdownSyncService(db.Db);
        Assert.Equal(string.Empty, await service.GenerateBuildMarkdownAsync(999));

        var markdown = await service.GenerateBuildMarkdownAsync(spaceId);
        Assert.Contains("**Ship:** Crossfield", markdown);
        Assert.Contains("> Keep moving", markdown);
        Assert.Contains("| Fore | Phaser |", markdown);
        Assert.Contains("| Aft | _empty_ |", markdown);

        var root = Path.Combine(Path.GetTempPath(), "sto-md-" + Guid.NewGuid().ToString("N"));
        try
        {
            await service.ExportBuildToMarkdownAsync(999, root);
            Assert.False(Directory.Exists(root));

            db.Db.ChangeTracker.Clear();
            await service.ExportAllBuildsAsync(characterId, root);
            Assert.True(File.Exists(Path.Combine(root, "Science", "space.md")));
            Assert.True(File.Exists(Path.Combine(root, "Science", "ground.md")));
            var groundMarkdown = await File.ReadAllTextAsync(Path.Combine(root, "Science", "ground.md"));
            Assert.DoesNotContain("**Ship:**", groundMarkdown);
            Assert.DoesNotContain("## Equipment", groundMarkdown);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }

        var otherRoot = Path.Combine(Path.GetTempPath(), "sto-md-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tracked = db.Db.Characters.Single(c => c.Id == characterId);
            tracked.Career = Career.Engineering;
            await db.Db.SaveChangesAsync();
            db.Db.ChangeTracker.Clear();
            await service.ExportBuildToMarkdownAsync(groundId, otherRoot);
            tracked = db.Db.Characters.Single(c => c.Id == characterId);
            tracked.Career = Career.Tactical;
            await db.Db.SaveChangesAsync();
            db.Db.ChangeTracker.Clear();
            await service.ExportBuildToMarkdownAsync(groundId, otherRoot);
            tracked = db.Db.Characters.Single(c => c.Id == characterId);
            tracked.Career = (Career)99;
            await db.Db.SaveChangesAsync();
            db.Db.ChangeTracker.Clear();
            await service.ExportBuildToMarkdownAsync(groundId, otherRoot);
            Assert.True(File.Exists(Path.Combine(otherRoot, "Engineering", "ground.md")));
            Assert.True(File.Exists(Path.Combine(otherRoot, "Tactical", "ground.md")));
            Assert.True(File.Exists(Path.Combine(otherRoot, "Other", "ground.md")));
        }
        finally
        {
            if (Directory.Exists(otherRoot))
                Directory.Delete(otherRoot, recursive: true);
        }
    }
}
