namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// The one character on a nation's banner, as the lords of the Three Kingdoms flew their surnames: from the first word of its name that means something
/// (<see cref="Names"/> makes those names), so the crew, the remnant and the dissidents of one house fly the same one, each in its own colour.
/// </summary>
/// <remarks>
/// The window has them as one picture, <c>banner-han.png</c>, in the order of <see cref="Sheet"/>: after a change here run
/// <c>node tools/meitou/theme/make.js banner-han</c>.
/// </remarks>
public static class BannerHan
{
    /// <summary>A banner, for a nation whose name says nothing we know: a player's own.</summary>
    public const string Other = "旗";

    /// <summary>Characters in a row of the picture, and rows.</summary>
    public const int Across = 10;

    /// <summary>What a name begins with, and its character. The longest that fits a word is taken.</summary>
    static readonly (string Word, char Han)[] Words =
    [
        // houses
        ("Redhand", '掌'), ("Dustborn", '尘'), ("Ironwell", '井'), ("Saltcrow", '盐'), ("Blackglass", '璃'), ("Marrow", '髓'), ("Ashgrave", '灰'), ("Sunscar", '日'), ("Hollowbone", '骨'), ("Thornwick", '棘'),
        // warbands
        ("Crimson", '赤'), ("Iron", '铁'), ("Hungry", '饿'), ("Bleak", '荒'), ("Black", '黑'), ("Pale", '白'), ("Rusted", '锈'), ("Howling", '啸'), ("Scarred", '痕'), ("Broken", '破'),
        // the land
        ("Dust", '尘'), ("Sand", '沙'), ("Glass", '璃'), ("Dune", '丘'), ("Sun", '日'), ("Ash", '灰'), ("Gold", '金'), ("Wind", '风'), ("Grass", '草'), ("Long", '长'),
        ("Briar", '荆'), ("Thorn", '棘'), ("Moss", '苔'), ("Hollow", '谷'), ("Gloom", '幽'), ("Stone", '石'), ("Rook", '鸦'), ("Cairn", '冢'), ("Ridge", '岭'), ("Barrow", '墓'),
        ("Fen", '泽'), ("Mire", '泥'), ("Rot", '腐'), ("Bog", '沼'), ("Gnat", '蚊'), ("Peak", '峰'), ("Crag", '崖'), ("Anvil", '砧'), ("Frost", '霜'),
        // bands called after their founder's first name
        ("Ghast", '魂'), ("Orren", '欧'), ("Vael", '瓦'), ("Brannoch", '班'), ("Sirek", '西'), ("Tamsin", '谭'), ("Jorund", '乔'), ("Keth", '凯'), ("Maro", '罗'), ("Ysolde", '易'),
        ("Draven", '文'), ("Pell", '佩'), ("Hesk", '赫'), ("Ulwen", '乌'), ("Corvane", '科'), ("Nissa", '妮'),
        // places whose names are only sounds
        ("Kar", '卡'), ("Vesh", '维'), ("Tor", '托'), ("Mal", '马'), ("Dun", '敦'), ("Sar", '萨'), ("Brek", '布'), ("Ol", '奥'), ("Zan", '赞'), ("Hol", '霍'),
        ("Ren", '任'), ("Gar", '加'), ("Ith", '伊'), ("Nor", '诺'), ("Quel", '奎'), ("Mer", '梅'), ("Skar", '斯'), ("Bel", '贝'), ("Dra", '德'),
    ];

    /// <summary>Words that say what kind of nation it is or where it lies, not which.</summary>
    static readonly HashSet<string> Plain = ["The", "Free", "Cities", "of", "New", "Fallen", "Merchants'", "Pact", "Silent", "Hand", "Stonewrights", "Northern", "Southern", "Eastern", "Western", "Outer"];

    /// <summary>Every character once, in the order of the picture.</summary>
    public static readonly string Sheet = string.Concat(Words.Select(w => w.Han).Append(Other[0]).Distinct());

    public static string Of(string name)
    {
        foreach (string word in name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Plain.Contains(word)) continue;
            var best = Words.Where(w => word.StartsWith(w.Word, StringComparison.Ordinal)).OrderByDescending(w => w.Word.Length).FirstOrDefault();
            if (best.Word is not null) return best.Han.ToString();
        }
        return Other;
    }

    /// <summary>Where a character stands in the picture: its column and row.</summary>
    public static (int Column, int Row) Cell(string han)
    {
        int at = Math.Max(0, Sheet.IndexOf(han, StringComparison.Ordinal));
        return (at % Across, at / Across);
    }
}
