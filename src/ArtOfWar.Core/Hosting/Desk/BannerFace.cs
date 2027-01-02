using System.Globalization;

namespace ArtOfWar.Core.Hosting.Desk;

/// <summary>
/// What to draw for a nation's banner: the cloth, the brushed character of its emblem and its ink, and a stripe. The same as the desktop client draws
/// (client/desktop/renderer/banner.js): a nation that chose none flies its own colour, with an emblem that stays the same for its life.
/// </summary>
/// <remarks>
/// The window has the characters as one picture, <c>banner-han.png</c>, in the order of <see cref="Glyphs"/>: after a change here run
/// <c>node tools/meitou/theme/make.js banner-han</c>.
/// </remarks>
public sealed record BannerFace((double R, double G, double B) Field, int Glyph, (double R, double G, double B) Ink, (double R, double G, double B)? Stripe)
{
    /// <summary>Characters in a row of the picture, and rows.</summary>
    public const int Across = 4;

    static readonly (double R, double G, double B) Bronze = (0x8a / 255.0, 0x6a / 255.0, 0x3a / 255.0), Dark = (0x1f / 255.0, 0x15 / 255.0, 0x10 / 255.0), Paper = (0xec / 255.0, 0xdf / 255.0, 0xc2 / 255.0);

    public static readonly IReadOnlyList<(string Emblem, char Han)> Glyphs =
    [
        ("dragon", '龙'), ("bird", '凤'), ("tiger", '虎'), ("tortoise", '龟'), ("sun", '日'), ("moon", '月'), ("skull", '骨'), ("fist", '拳'),
        ("tower", '塔'), ("swords", '剑'), ("eye", '目'), ("hiver", '虫'), ("wheel", '轮'), ("horn", '角'), ("crown", '冠'), ("spear", '矛'),
    ];

    public static BannerFace Of(NationView nation)
    {
        if (nation.Banner is { } own)
        {
            for (int i = 0; i < Glyphs.Count; i++)
            {
                if (Glyphs[i].Emblem == own.Emblem) return new(Hex(own.Field) ?? Bronze, i, Hex(own.Color) ?? Paper, Hex(own.Stripe));
            }
        }
        var (r, g, b) = nation.Colour;
        bool light = 255 * (r * 0.299 + g * 0.587 + b * 0.114) > 125;
        return new(nation.Colour, Math.Max(0, nation.Id - 1) % Glyphs.Count, light ? Dark : Paper, null);
    }

    static (double R, double G, double B)? Hex(string? colour) =>
        colour is ['#', _, _, _, _, _, _] && int.TryParse(colour.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)
            ? ((rgb >> 16 & 255) / 255.0, (rgb >> 8 & 255) / 255.0, (rgb & 255) / 255.0) : null;
}
