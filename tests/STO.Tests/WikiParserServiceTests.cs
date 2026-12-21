using STO.Core.Enums;
using STO.Wiki;

namespace STO.Tests;

public class WikiParserServiceTests
{
    private readonly WikiParserService _parser = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ParseItemFromWikitext_Blank_ReturnsNull(string wikitext)
    {
        Assert.Null(_parser.ParseItemFromWikitext("Phaser", wikitext));
    }

    [Fact]
    public void ParseItemFromWikitext_ExtractsTemplateFieldsAndCleansTitle()
    {
        const string wikitext = """
            {{itemheader|Agony Phaser|Very Rare}}
            {{infobox
            | type = Space Weapon
            | rarity = Epic
            | set = Iconian
            | obtained = [[Reputation]]
            }}
            This is a meaningful item description with ''italic'', '''bold''', and [[Link|Display]].
            [[Category:Space weapons]]
            == See also ==
            | ignored
            """;

        var item = _parser.ParseItemFromWikitext("Item: Agony Phaser", wikitext);

        Assert.NotNull(item);
        Assert.Equal("Agony Phaser", item.Name);
        Assert.Equal(ItemRarity.Epic, item.DefaultRarity);
        Assert.Equal(ItemType.SpaceWeapon, item.Type);
        Assert.Equal("Iconian", item.SetName);
        Assert.Equal("Reputation", item.Source);
        Assert.Contains("meaningful item description", item.Description);
        Assert.Contains("Display", item.Description);
        Assert.DoesNotContain("''", item.Description);
        Assert.StartsWith("https://stowiki.net/wiki/", item.WikiUrl);
        Assert.True(item.IsFromWiki);
    }

    [Fact]
    public void ParseItemFromWikitext_UsesItemHeaderRarityWhenTemplateRarityMissing()
    {
        const string wikitext = """
            {{itemheader|Shield|Ultra Rare}}
            A shield array used on starships in combat.
            """;

        var item = _parser.ParseItemFromWikitext("Shield Array", wikitext);

        Assert.NotNull(item);
        Assert.Equal(ItemRarity.UltraRare, item.DefaultRarity);
        Assert.Equal(ItemType.SpaceWeapon, item.Type);
        Assert.Contains("shield array", item.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseItemFromWikitext_UnknownRarityAndShortLines_LeaveOptionalFieldsEmpty()
    {
        const string wikitext = """
            {{infobox | rarity = legendary | type = not-a-type | source =  }}
            short
            == heading ==
            [[Category:Ships]]
            {|
            |}
            ! header
            }}
            """;

        var item = _parser.ParseItemFromWikitext("A title without a short namespace prefix that has: a colon", wikitext);

        Assert.NotNull(item);
        Assert.Contains(": a colon", item.Name);
        Assert.Null(item.DefaultRarity);
        Assert.Equal(ItemType.Other, item.Type);
        Assert.Null(item.Source);
        Assert.Null(item.Description);
    }

    [Fact]
    public void ParseItemFromWikitext_TruncatesLongDescription()
    {
        var paragraph = new string('x', 2100);
        var item = _parser.ParseItemFromWikitext("Long", paragraph);

        Assert.NotNull(item);
        Assert.Equal(2000, item.Description!.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void ParseTraitFromWikitext_Blank_ReturnsNull(string wikitext)
    {
        Assert.Null(_parser.ParseTraitFromWikitext("Trait: Ablative", wikitext));
    }

    [Fact]
    public void ParseTraitFromWikitext_UsesExplicitType()
    {
        const string wikitext = """
            {{infobox | type = Starship | obtained = Lockbox }}
            A starship trait that improves weapon haste.
            """;

        var trait = _parser.ParseTraitFromWikitext("Trait: Ablative", wikitext);

        Assert.NotNull(trait);
        Assert.Equal("Ablative", trait.Name);
        Assert.Equal(TraitType.Starship, trait.Type);
        Assert.Equal("Lockbox", trait.Source);
    }

    [Theory]
    [InlineData("This is a starship trait for cruisers.", TraitType.Starship)]
    [InlineData("[[Category:Starship Traits]] A useful bonus.", TraitType.Starship)]
    [InlineData("This is a reputation trait from an event.", TraitType.ActiveReputation)]
    [InlineData("[[Category:Active Reputation Traits]] Bonus.", TraitType.ActiveReputation)]
    [InlineData("This is a ground trait for kits.", TraitType.PersonalGround)]
    [InlineData("[[Category:Ground Traits]] Bonus damage.", TraitType.PersonalGround)]
    [InlineData("A generic personal bonus with no category.", TraitType.PersonalSpace)]
    public void ParseTraitFromWikitext_InfersType(string wikitext, TraitType expected)
    {
        var trait = _parser.ParseTraitFromWikitext("Some Trait", wikitext);

        Assert.NotNull(trait);
        Assert.Equal(expected, trait.Type);
    }

    [Theory]
    [InlineData("space_weapons", ItemType.SpaceWeapon)]
    [InlineData("Ground Weapons", ItemType.GroundWeapon)]
    [InlineData("space shields", ItemType.SpaceShield)]
    [InlineData("deflector_dishes", ItemType.SpaceDeflector)]
    [InlineData("impulse engines", ItemType.SpaceEngine)]
    [InlineData("singularity cores", ItemType.SpaceWarpCore)]
    [InlineData("engineering_consoles", ItemType.SpaceConsoleEngineering)]
    [InlineData("science consoles", ItemType.SpaceConsoleScience)]
    [InlineData("tactical consoles", ItemType.SpaceConsoleTactical)]
    [InlineData("universal_consoles", ItemType.SpaceConsoleUniversal)]
    [InlineData("space devices", ItemType.SpaceDevice)]
    [InlineData("hangar pets", ItemType.SpaceHangarPet)]
    [InlineData("body armor", ItemType.GroundArmor)]
    [InlineData("personal shields", ItemType.GroundShield)]
    [InlineData("ground devices", ItemType.GroundDevice)]
    [InlineData("kits", ItemType.GroundKit)]
    [InlineData("kit modules", ItemType.GroundKitModule)]
    [InlineData("playable starships", ItemType.Ship)]
    [InlineData("duty officers", ItemType.DutyOfficer)]
    [InlineData("unknown", ItemType.Other)]
    public void MapCategoryToItemType_MapsKnownAndUnknown(string category, ItemType expected)
    {
        Assert.Equal(expected, _parser.MapCategoryToItemType(category));
    }

    [Theory]
    [InlineData("personal_ground_traits", TraitType.PersonalGround)]
    [InlineData("space traits", TraitType.PersonalSpace)]
    [InlineData("starship traits", TraitType.Starship)]
    [InlineData("reputation traits", TraitType.ActiveReputation)]
    [InlineData("other", TraitType.PersonalSpace)]
    public void MapCategoryToTraitType_MapsKnownAndUnknown(string category, TraitType expected)
    {
        Assert.Equal(expected, _parser.MapCategoryToTraitType(category));
    }

    [Theory]
    [InlineData("common", ItemRarity.Common)]
    [InlineData("uncommon", ItemRarity.Uncommon)]
    [InlineData("rare", ItemRarity.Rare)]
    [InlineData("veryrare", ItemRarity.VeryRare)]
    [InlineData("ultra rare", ItemRarity.UltraRare)]
    [InlineData("epic", ItemRarity.Epic)]
    public void ParseItem_RarityAliases(string rarity, ItemRarity expected)
    {
        var item = _parser.ParseItemFromWikitext("Item", $"{{{{infobox | rarity = {rarity} }}}}\nA long enough description.");

        Assert.Equal(expected, item!.DefaultRarity);
    }

    [Theory]
    [InlineData("ship weapon", ItemType.SpaceWeapon)]
    [InlineData("ground weapon", ItemType.GroundWeapon)]
    [InlineData("shield array", ItemType.SpaceShield)]
    [InlineData("deflector dish", ItemType.SpaceDeflector)]
    [InlineData("impulse engines", ItemType.SpaceEngine)]
    [InlineData("warp engine", ItemType.SpaceWarpCore)]
    [InlineData("engineering console", ItemType.SpaceConsoleEngineering)]
    [InlineData("science console", ItemType.SpaceConsoleScience)]
    [InlineData("tactical console", ItemType.SpaceConsoleTactical)]
    [InlineData("universal console", ItemType.SpaceConsoleUniversal)]
    [InlineData("space device", ItemType.SpaceDevice)]
    [InlineData("hangar bay", ItemType.SpaceHangarPet)]
    [InlineData("ground armor", ItemType.GroundArmor)]
    [InlineData("ground shield", ItemType.GroundShield)]
    [InlineData("ground device", ItemType.GroundDevice)]
    [InlineData("kit", ItemType.GroundKit)]
    [InlineData("kit module", ItemType.GroundKitModule)]
    [InlineData("starship", ItemType.Ship)]
    [InlineData("mystery", ItemType.Other)]
    public void ParseItem_TypeAliases(string type, ItemType expected)
    {
        var item = _parser.ParseItemFromWikitext("Item", $"{{{{infobox | type = {type} }}}}\nA long enough description.");

        Assert.Equal(expected, item!.Type);
    }

    [Theory]
    [InlineData("personal ground", TraitType.PersonalGround)]
    [InlineData("personal", TraitType.PersonalSpace)]
    [InlineData("reputation", TraitType.ActiveReputation)]
    [InlineData("unknown", TraitType.PersonalSpace)]
    public void ParseTrait_TypeAliases(string type, TraitType expected)
    {
        var trait = _parser.ParseTraitFromWikitext("Trait", $"{{{{infobox | type = {type} }}}}\nA long enough description.");

        Assert.Equal(expected, trait!.Type);
    }
}
