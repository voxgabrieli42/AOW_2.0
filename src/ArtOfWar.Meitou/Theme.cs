using System.Numerics;
using ArtOfWar.Core.Hosting.Desk;
using Meitou.Game.Ui;

namespace ArtOfWar.MeitouMod;

/// <summary>
/// The look of the desktop client (client/desktop/renderer/style.css) for the window inside the game: black lacquer, cinnabar and old gold around rice
/// paper. The pictures are drawn by tools/meitou/theme/make.js.
/// </summary>
sealed class Theme
{
    public static readonly Vector4 Lacquer = Hex(0x1f1510), Slips = Hex(0x1b120d), Paper = Hex(0xecdfc2), PaperInk = Hex(0x2a1d14), Mute = Hex(0x6e5a44), Cinnabar = Hex(0xb8321f), RedDeep = Hex(0x7d1a10),
        Gold = Hex(0xc9a24a), GoldLight = Hex(0xe5c977), Bronze = Hex(0x8a6a3a), Jade = Hex(0x4f7f67), JadeDeep = Hex(0x2f5d48), OldGold = Hex(0x7a5614), Light = Hex(0xf6e7cf), Unowned = Hex(0x8d8474), Gauge = Hex(0x2a1d14), Amber = Hex(0xe0992e);

    readonly string _folder;

    public Theme(UiRegistration registration, string folder)
    {
        _folder = folder;
        registration.AddFallbackFont(Path.Combine("ui", "aow-han.ttf"));
        string Style(string name, Vector4 back, Vector4 text, Vector4? hover = null, string align = "Left Top") =>
            registration.RegisterStyle(name, new UiStyle { Background = back, Text = text, Hover = hover, Active = hover, TextAlign = align });
        Frame = Style("frame", Gold, Light);
        Dark = Style("dark", Lacquer, Light);
        Wood = Style("wood", Slips, Light);
        Sheet = Style("sheet", Paper, PaperInk);
        Clear = Style("clear", Vector4.Zero, PaperInk);
        Middle = Style("middle", Vector4.Zero, PaperInk, align: "Center");
        Right = Style("right", Vector4.Zero, PaperInk, align: "Right Top");
        Panel = Style("panel", Hex(0xf4ead3, 0.8f), PaperInk);
        Edge = Style("edge", Hex(0x8a6a3a, 0.65f), PaperInk);
        Rule = Style("rule", Hex(0x8a6a3a, 0.4f), PaperInk);
        Card = Style("card", Hex(0xfaf2df), PaperInk);
        CardOpen = Style("card.open", Hex(0xfaf2df), PaperInk, Hex(0xf6e2ae));
        CardChosen = Style("card.chosen", Hex(0xf3dc9c), PaperInk, Hex(0xf6e2ae));
        Button = Style("button", Hex(0xe2d1ad), PaperInk, Hex(0xf6e2ae), "Center");
        ButtonMain = Style("button.main", Cinnabar, Light, Hex(0xd2452b), "Center");
        Close = Style("close", Vector4.Zero, GoldLight, Cinnabar, "Center");
        Field = Style("field", Hex(0xfffaec), PaperInk);
        Hit = Style("hit", Vector4.Zero, PaperInk);
        Track = Style("track", Hex(0x4a3524), PaperInk);
        Fill = Style("fill", Amber, PaperInk);
        FillGood = Style("fill.good", Jade, PaperInk);
        FillBad = Style("fill.bad", Cinnabar, PaperInk);
        Label = Style("label", Hex(0xf4ead3, 0.72f), PaperInk, align: "Center");
    }

    public string Frame { get; }
    public string Dark { get; }
    public string Wood { get; }
    public string Sheet { get; }
    public string Clear { get; }
    public string Middle { get; }
    public string Right { get; }
    public string Panel { get; }
    public string Edge { get; }
    public string Rule { get; }
    public string Card { get; }
    public string CardOpen { get; }
    public string CardChosen { get; }
    public string Button { get; }
    public string ButtonMain { get; }
    public string Close { get; }
    public string Field { get; }
    public string Hit { get; }
    public string Track { get; }
    public string Fill { get; }
    public string FillGood { get; }
    public string FillBad { get; }
    public string Label { get; }

    /// <summary>
    /// A picture of the mod's own, by its name.
    /// </summary>
    public string Picture(string name) => Path.Combine(_folder, "ui", name + ".png");

    public static Vector4 Ink(Tone tone) => tone switch { Tone.Mute => Mute, Tone.Good => JadeDeep, Tone.Bad => Cinnabar, Tone.Gold => OldGold, _ => PaperInk };

    public string Bar(Tone tone) => tone switch { Tone.Good => FillGood, Tone.Bad => FillBad, _ => Fill };

    public static Vector4 Of((double R, double G, double B) c) => Vector4.Clamp(new((float)c.R, (float)c.G, (float)c.B, 1), Vector4.Zero, Vector4.One);

    static Vector4 Hex(int rgb, float alpha = 1) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);
}
