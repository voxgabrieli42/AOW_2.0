using System.Globalization;
using System.Text.Json;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// The horse census a server writes when asked (<see cref="HorseCensus"/>): its document, and which squads count as horse squads.
/// </summary>
public class HorseCensusTests
{
    static readonly HorseConfig Shipped = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));

    static HorseCensus Sample() => new(Tick: 9000, GameHours: 51.5, LoadedZones: ["18.31", "19.31"], RequestedZones: ["18.31", "19.31", "20.31"],
        Biomes: [new CensusBiome("Vain", "Some", 0.35f, HerdWeight: 4, Weights: 33, SpawnAmount: 1, ZoneNames: ["17.31", "18.31", "18.32"], OtherSquads: 7)],
        Squads: [new CensusSquad("wild", "aow_wild_horse_herd", "18.31", "Vain", "Wildlife", Members: 5, Loaded: true)],
        Horses:
        [
            new CensusHorse("c:12.0", "War Horse", "18.31", "Vain", "Wildlife", Wild: true, Squad: "aow_wild_horse_herd", Age: 0.83f, AgeWord: "prime",
                Speed: 1.07f, Strength: 0.98f, Fear: 1.02f, Seasoned: 0, Battles: 0, Panic: 0, Athletics: 34.2f, StrengthStat: 39.1f, Toughness: 20, Alive: true),
        ]);

    [Fact]
    public void The_census_document_holds_what_it_was_given()
    {
        using var doc = JsonDocument.Parse(Sample().Json());
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("v").GetInt32());
        Assert.Equal(9000, root.GetProperty("tick").GetInt64());
        Assert.Equal(51.5, root.GetProperty("gameHours").GetDouble());
        Assert.Equal(["18.31", "19.31"], root.GetProperty("loadedZones").EnumerateArray().Select(z => z.GetString()));
        Assert.Equal(3, root.GetProperty("requestedZones").GetArrayLength());

        var biome = root.GetProperty("biomes")[0];
        Assert.Equal(("Vain", "Some", 3, 7), (biome.GetProperty("name").GetString(), biome.GetProperty("land").GetString(), biome.GetProperty("zones").GetInt32(), biome.GetProperty("otherSquads").GetInt32()));
        Assert.Equal(["17.31", "18.31", "18.32"], biome.GetProperty("zoneNames").EnumerateArray().Select(z => z.GetString())); // which zones of the map are this land's
        Assert.Equal(4.0 / 33, biome.GetProperty("herdShare").GetDouble(), 3);

        var squad = root.GetProperty("squads")[0];
        Assert.Equal(("wild", "aow_wild_horse_herd", "18.31", 5, true), (squad.GetProperty("kind").GetString(), squad.GetProperty("template").GetString(),
            squad.GetProperty("zone").GetString(), squad.GetProperty("members").GetInt32(), squad.GetProperty("loaded").GetBoolean()));

        var horse = root.GetProperty("horses")[0];
        Assert.Equal(("c:12.0", "Wildlife", true, "prime"), (horse.GetProperty("id").GetString(), horse.GetProperty("faction").GetString(), horse.GetProperty("wild").GetBoolean(), horse.GetProperty("ageWord").GetString()));
        Assert.Equal(1.07, horse.GetProperty("speed").GetDouble(), 3);
        Assert.Equal(34.2, horse.GetProperty("athletics").GetDouble(), 3);
    }

    [Fact]
    public void The_census_names_the_horse_trainers_and_whose_horse_each_broken_in_one_is()
    {
        var census = Sample() with
        {
            Trainers = [new CensusTrainer("c:40.2", "Old Wen", "18.31", "Vain", "Horse Traders", BeastTaming: 61.5f, Player: false, Taming: "c:12.0")],
            BrokenIn = 3,
            Mounted = 7,
            Horses = [Sample().Horses[0] with { Wild = false, Faction = "Horse Traders", Squad = "aow_faction_horses", Keeper = "c:40.2", Rider = "c:41.0" }],
        };
        using var doc = JsonDocument.Parse(census.Json());
        var root = doc.RootElement;
        Assert.Equal(3, root.GetProperty("brokenIn").GetInt32());
        Assert.Equal(7, root.GetProperty("mounted").GetInt32()); // times somebody who is no player's got on a horse
        var trainer = root.GetProperty("trainers")[0];
        Assert.Equal(("c:40.2", "Old Wen", "Horse Traders", false, "c:12.0"), (trainer.GetProperty("id").GetString(), trainer.GetProperty("name").GetString(),
            trainer.GetProperty("faction").GetString(), trainer.GetProperty("player").GetBoolean(), trainer.GetProperty("taming").GetString()));
        Assert.Equal(61.5, trainer.GetProperty("beastTaming").GetDouble(), 3);
        Assert.Equal("c:40.2", root.GetProperty("horses")[0].GetProperty("keeper").GetString());
        Assert.Equal("c:41.0", root.GetProperty("horses")[0].GetProperty("rider").GetString()); // who sits on it now

        // A census with no trainer about says so with an empty list, and a horse nobody keeps has no keeper.
        using var plain = JsonDocument.Parse(Sample().Json());
        Assert.Equal(0, plain.RootElement.GetProperty("trainers").GetArrayLength());
        Assert.Equal(0, plain.RootElement.GetProperty("brokenIn").GetInt32());
        Assert.Equal(0, plain.RootElement.GetProperty("mounted").GetInt32());
        Assert.Equal("", plain.RootElement.GetProperty("horses")[0].GetProperty("keeper").GetString());
        Assert.Equal("", plain.RootElement.GetProperty("horses")[0].GetProperty("rider").GetString());
    }

    [Fact]
    public void Its_numbers_read_the_same_on_a_machine_of_any_language()
    {
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("es-ES"); // where a decimal has a comma
        try
        {
            string json = Sample().Json();
            Assert.Contains("\"suitability\": 0.35", json);
            Assert.Contains("\"gameHours\": 51.5", json);
            Assert.DoesNotContain("0,35", json);
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
        }
    }

    [Fact]
    public void A_figure_is_written_to_three_places()
    {
        Assert.Equal(0.302f, HorseCensus.Round(0.30239999f));
        Assert.Equal(1.07f, HorseCensus.Round(1.0700001f));
        Assert.Equal(0, HorseCensus.Round(float.NaN)); // a figure the game could not give is no figure
    }

    [Fact]
    public void The_squads_that_have_horses_are_the_herds_the_stable_and_the_caravans_that_lead_them()
    {
        Assert.Equal("wild", Shipped.SquadKind("aow_wild_horse_herd", "Wild Horses"));
        Assert.Equal("wild", Shipped.SquadKind("aow_wild_horse_herd_many", "Wild Horses"));
        Assert.Equal("wild", Shipped.SquadKind("aow_wild_horse_herd_few", "Wild Horses"));
        Assert.Equal("stable", Shipped.SquadKind("aow_horse_traders", "Horse Traders"));
        Assert.Equal("caravan", Shipped.SquadKind("63537-rebirth.mod", "merchant nomads")); // by its name in the config, any case
        Assert.Null(Shipped.SquadKind("1302-gamedata.base", "Dust Bandit squad"));
        Assert.Null(Shipped.SquadKind(null, null));
    }

    [Fact]
    public void A_zone_is_named_as_the_game_names_it()
    {
        Assert.Equal("18.31", HorseCensus.ZoneName(18, 31));
        Assert.Equal("0.63", HorseCensus.ZoneName(0, 63));
    }
}
