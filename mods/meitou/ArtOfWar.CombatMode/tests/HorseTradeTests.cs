using ArtOfWar.CombatMode.Rules;
using ArtOfWar.CombatMode.Sim;
using Xunit;

namespace ArtOfWar.CombatMode.Tests;

/// <summary>
/// What a horse looks like and what it is worth, and how the two kinds of dealer buy and sell.
/// </summary>
public class HorseTradeTests
{
    static readonly HorseRules Rules = new(new HorseTuning());

    const float Grown = 1;

    static long Worth(ulong id, float age = Grown, float experience = 0)
    {
        float size = Rules.Size(id);
        return Rules.Worth(Rules.Profile(age, experience, Rules.Breed(id), size), size, Rules.Beauty(id, age), age);
    }

    /// <summary>A horse with nothing remarkable about it, and one thing changed.</summary>
    static long Of(float speed = 1, float strength = 1, float fear = 1, float seasoned = 0, float size = 1, float beauty = 50, float age = Grown) =>
        Rules.Worth(new HorseProfile(speed, strength, fear, seasoned), size, beauty, age);

    #region Size and beauty

    [Fact]
    public void A_horse_keeps_its_size_and_two_horses_differ()
    {
        Assert.Equal(Rules.Size(7), Rules.Size(7));
        var sizes = Enumerable.Range(1, 500).Select(i => Rules.Size((ulong)i)).ToList();
        Assert.All(sizes, s => Assert.InRange(s, 0.92f, 1.08f));
        Assert.True(sizes.Max() - sizes.Min() > 0.12f);
        Assert.InRange(sizes.Average(), 0.99f, 1.01f);
    }

    [Fact]
    public void A_big_horse_is_stronger_and_no_faster()
    {
        var small = Rules.Profile(Grown, 0, HorseBreed.Average, size: 0.92f);
        var big = Rules.Profile(Grown, 0, HorseBreed.Average, size: 1.08f);
        Assert.True(big.Strength > small.Strength);
        Assert.Equal(small.Speed, big.Speed);
        Assert.Equal(Rules.Profile(Grown, 0, HorseBreed.Average), Rules.Profile(Grown, 0, HorseBreed.Average, size: 1));
    }

    [Fact]
    public void Most_horses_are_plain_enough_and_a_great_beauty_is_rare()
    {
        var beauties = Enumerable.Range(1, 4000).Select(i => Rules.Beauty((ulong)i, Grown)).ToList();
        Assert.All(beauties, b => Assert.InRange(b, 0, 100));
        Assert.InRange(beauties.Average(), 45, 55);
        Assert.InRange(beauties.Count(b => b >= 90) / 4000f, 0.005f, 0.04f);
    }

    [Fact]
    public void Beauty_is_at_its_best_in_the_prime_and_fades()
    {
        ulong id = Enumerable.Range(1, 200).Select(i => (ulong)i).MaxBy(i => Rules.Beauty(i, Grown));
        Assert.True(Rules.Beauty(id, 1.5f) < Rules.Beauty(id, Grown));
        Assert.True(Rules.Beauty(id, 0) < Rules.Beauty(id, Grown));
    }

    #endregion

    #region Worth

    [Fact]
    public void Speed_strength_size_and_beauty_each_raise_the_price_and_speed_most()
    {
        long plain = Of();
        Assert.InRange(plain, 11_000, 13_000);
        long fast = Of(speed: 1.1f), strong = Of(strength: 1.1f), big = Of(size: 1.1f), fair = Of(beauty: 60);
        foreach (long better in new[] { fast, strong, big, fair }) Assert.True(better > plain);
        Assert.True(fast > strong && fast > big);
        Assert.True(Of(beauty: 95) > plain * 17 / 10);
    }

    [Fact]
    public void A_steady_or_seasoned_horse_costs_more_than_a_flighty_one()
    {
        Assert.True(Of(fear: 0.5f) > Of());
        Assert.True(Of(fear: 1.5f) < Of());
        Assert.True(Of(seasoned: 0.8f) > Of());
    }

    [Fact]
    public void A_foal_and_an_old_horse_are_cheap()
    {
        Assert.True(Of(age: 0.1f) < Of() * 6 / 10);
        Assert.True(Of(age: 1.5f) < Of() / 2);
        Assert.Equal(Of(age: 0.9f), Of(age: 1.1f));
    }

    [Fact]
    public void Among_grown_horses_a_few_are_sought_after_and_cost_several_times_the_others()
    {
        var all = Enumerable.Range(1, 4000).Select(i => Worth((ulong)i)).Order().ToList();
        long median = all[2000];
        Assert.InRange(median, 7_000, 15_000);
        float prized = all.Count(w => Rules.Rank(w) >= HorseRank.Prized) / 4000f;
        Assert.InRange(prized, 0.01f, 0.08f);
        Assert.True(all[^1] > median * 4, $"the best costs {all[^1]}, the middle one {median}");
        Assert.True(all[0] >= 500);
    }

    [Fact]
    public void A_price_is_a_round_sum()
    {
        foreach (int i in Enumerable.Range(1, 50)) Assert.Equal(0, Worth((ulong)i) % 50);
    }

    [Theory]
    [InlineData(3_000, HorseRank.Nag)]
    [InlineData(12_000, HorseRank.Common)]
    [InlineData(22_000, HorseRank.Fine)]
    [InlineData(36_000, HorseRank.Prized)]
    [InlineData(70_000, HorseRank.Heavenly)]
    public void A_horse_has_a_name_for_what_it_is_worth(long worth, HorseRank rank)
    {
        Assert.Equal(rank, Rules.Rank(worth));
    }

    #endregion

    #region Dealers

    [Theory]
    [InlineData(DealerKind.Stable)]
    [InlineData(DealerKind.Nomads)]
    public void A_dealer_asks_more_than_they_pay(DealerKind kind)
    {
        Assert.True(Rules.Ask(12_000, kind) > Rules.Pays(12_000, kind));
        Assert.True(Rules.Pays(12_000, kind) > 0);
        Assert.Equal(0, Rules.Ask(12_000, kind) % 50);
        Assert.Equal(0, Rules.Pays(12_000, kind) % 50);
    }

    [Fact]
    public void Nomads_sell_cheaper_and_pay_less_and_have_less_room()
    {
        Assert.True(Rules.Ask(12_000, DealerKind.Nomads) < Rules.Ask(12_000, DealerKind.Stable));
        Assert.True(Rules.Pays(12_000, DealerKind.Nomads) < Rules.Pays(12_000, DealerKind.Stable));
        Assert.True(Rules.Room(DealerKind.Nomads, has: 0) < Rules.Room(DealerKind.Stable, has: 0));
        Assert.Equal(0, Rules.Room(DealerKind.Nomads, has: 50));
        Assert.Equal(Rules.Room(DealerKind.Stable, 0) - 3, Rules.Room(DealerKind.Stable, 3));
    }

    [Fact]
    public void A_deal_is_closed_at_the_price_the_buyer_was_shown_or_not_at_all()
    {
        Assert.Null(HorseRules.NoDeal(near: true, room: 2, money: 20_000, price: 12_000, shown: 12_000, sells: false));
        Assert.Equal(HorseMoment.NoMoney, HorseRules.NoDeal(near: true, room: 2, money: 11_999, price: 12_000, shown: 12_000, sells: false));
        Assert.Equal(HorseMoment.OtherPrice, HorseRules.NoDeal(near: true, room: 2, money: 20_000, price: 12_500, shown: 12_000, sells: false));
        Assert.Equal(HorseMoment.TooFar, HorseRules.NoDeal(near: false, room: 2, money: 20_000, price: 12_000, shown: 12_000, sells: false));
    }

    [Fact]
    public void Somebody_who_sells_needs_no_money_and_the_dealer_needs_room()
    {
        Assert.Null(HorseRules.NoDeal(near: true, room: 1, money: 0, price: 6_000, shown: 6_000, sells: true));
        Assert.Equal(HorseMoment.NoRoom, HorseRules.NoDeal(near: true, room: 0, money: 0, price: 6_000, shown: 6_000, sells: true));
        Assert.Null(HorseRules.NoDeal(near: true, room: 0, money: 20_000, price: 12_000, shown: 12_000, sells: false)); // their stable being full is no matter to a buyer
    }

    #endregion

    #region Who deals

    static readonly HorseConfig Config = HorseConfig.Load(Path.Combine(AppContext.BaseDirectory, "config", "horses.json"));

    [Fact]
    public void A_stable_is_a_dealer_with_a_house_in_a_town_and_the_same_people_on_the_road_are_nomads()
    {
        Assert.Equal(DealerKind.Stable, Config.DealerOf("aow_horse_stable", "Horse Stable", inTown: true));
        Assert.Equal(DealerKind.Stable, Config.DealerOf("aow_horse_traders", "Horse Traders", inTown: true)); // those a save has in a town already
        Assert.Equal(DealerKind.Nomads, Config.DealerOf("aow_horse_traders", "Horse Traders", inTown: false));
        Assert.Equal(DealerKind.Nomads, Config.DealerOf("63537-rebirth.mod", "Merchant Nomads", inTown: false));
    }

    [Fact]
    public void Armies_trainers_and_herds_deal_in_no_horses()
    {
        Assert.Null(Config.DealerOf("aow_horse_trainer", "Horse Trainer", inTown: true));
        Assert.Null(Config.DealerOf("aow_wild_horse_herd_many", "Wild Horses", inTown: false));
        Assert.Null(Config.DealerOf("1161-gamedata.base", "Caravan", inTown: false));
        Assert.Null(Config.DealerOf(null, null, inTown: false));
    }

    [Fact]
    public void Whoever_keeps_a_stable_knows_the_trade_and_the_census_counts_them()
    {
        Assert.True(Config.IsTradeSquad("aow_horse_stable"));
        Assert.Equal("stable", Config.SquadKind("aow_horse_stable", "Horse Stable"));
    }

    [Fact]
    public void Nomads_lead_fewer_horses_than_a_stable_keeps()
    {
        Assert.True(Config.Stable.Horses.Max < Config.Stable.House.Horses.Max);
        Assert.True(Config.Stable.Horses.Max <= new HorseTuning().NomadsRoom && Config.Stable.House.Horses.Max <= new HorseTuning().StableRoom);
    }

    [Fact]
    public void Nomads_deal_in_goods_as_well_as_horses()
    {
        // The game's own animal trader of the road has no word for it in their talk, as the one of a town has: only the mark of a trader gives the
        // right-click "Trade" its row, and the saddles and blueprints of a camp or a caravan a buyer.
        Assert.True(Config.Stable.Trader.Bools.GetValueOrDefault("is trader"));
    }

    #endregion
}
