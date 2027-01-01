using System.Globalization;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// The nations' colours (strategic-server/src/colours.js): old pigments, taken in turn from the five phases (fire, wood, earth, water, metal),
/// so nations founded one after another look nothing alike. After the twelfth they come again lighter or darker. The desktop client, the
/// game's map and the war tables all take them from here, so a nation has one colour everywhere.
/// </summary>
public static class NationColours
{
    static readonly (int R, int G, int B)[] Pigments =
    [
        (201, 64, 44), // cinnabar: fire
        (92, 154, 124), // jade: wood
        (212, 172, 78), // old gold: earth
        (74, 114, 170), // azurite: water
        (214, 206, 188), // bone: metal
        (152, 72, 108), // mulberry
        (79, 163, 168), // celadon
        (168, 104, 52), // ochre
        (124, 104, 170), // wisteria
        (140, 150, 158), // tin
        (224, 138, 88), // apricot
        (140, 152, 62), // moss
    ];

    static readonly double[] Shades = [0, 0.32, -0.3, 0.16, -0.16]; // towards white, or towards black

    public static (int R, int G, int B) RgbOf(int id)
    {
        int n = Math.Max(0, id - 1);
        double shade = Shades[n / Pigments.Length % Shades.Length], to = shade > 0 ? 255 : 0;
        int Mix(int c) => (int)JsMath.Round(c + (to - c) * Math.Abs(shade));
        var (r, g, b) = Pigments[n % Pigments.Length];
        return (Mix(r), Mix(g), Mix(b));
    }

    public static string HexOf(int id)
    {
        var (r, g, b) = RgbOf(id);
        return string.Create(CultureInfo.InvariantCulture, $"#{r:x2}{g:x2}{b:x2}");
    }
}
