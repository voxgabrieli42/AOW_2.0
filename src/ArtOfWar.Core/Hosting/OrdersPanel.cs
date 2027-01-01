using System.Globalization;

namespace ArtOfWar.Core.Hosting;

public enum OrdersTab { Nation, Army, Court, Table }

/// <summary>
/// What the Art of War window can ask for without the desktop client (<see cref="Desk.WarDesk"/>), over the game's own connection: which tab, which army and place are chosen, and the request each
/// button makes. It knows what a player may see (<see cref="StrategicView"/>, <see cref="CitizenView"/>) and nothing of the world's rules: whether an order
/// is allowed is the server's to say, and its answer comes back as a <see cref="ReplyView"/>.
/// </summary>
public sealed class OrdersPanel
{
    public const int Shown = 8;

    public OrdersTab Tab { get; set; }

    /// <summary>The army and the place the buttons act on, as the player chose them.</summary>
    public int? Army { get; set; }

    public int? Place { get; set; }

    /// <summary>What a war table piece is, and its number or label, a court member's number, and a rank or a job: as typed.</summary>
    public string Kind { get; set; } = OrderForms.Points[0];

    public string Member { get; set; } = "";

    public string Piece { get; set; } = "";

    public string Word { get; set; } = "";

    /// <summary>The last answer taken from the server, so that a new one is noticed (<see cref="ReplyView.Serial"/>).</summary>
    public (int Serial, bool Ok, string Text)? Said { get; private set; }

    /// <summary>What the window says it did, until the server's answer comes.</summary>
    public string Sent { get; set; } = "";

    /// <summary>
    /// The title line: whom the player serves and in what rank.
    /// </summary>
    public static string Who(StrategicView? view, CitizenView? you)
    {
        if (view is null) return "The nations are not in this game.";

        return you is null
            ? "You serve no nation. Enter one below, or found one from your own town (nation found <name>, in the console)."
            : $"{you.Name}, {you.Title} of {view.Nation(you.Nation)?.Name ?? "a fallen nation"}.";
    }

    /// <summary>
    /// The player's own armies, the largest first.
    /// </summary>
    public static IReadOnlyList<ArmyView> Armies(StrategicView? view, CitizenView? you) =>
        view is null || you is null ? [] : [.. view.Armies.Where(a => a.Faction == you.Nation).OrderByDescending(a => a.Troops).ThenBy(a => a.Id)];

    /// <summary>
    /// The nations a player may still enter: those that no player leads.
    /// </summary>
    public static IReadOnlyList<NationView> Open(StrategicView? view) => view is null ? [] : [.. view.Nations.Where(n => n.Ai && n.Places > 0).OrderByDescending(n => n.Places).ThenBy(n => n.Id)];

    /// <summary>
    /// The places an army may be sent to, the nearest first: the ones its nation does not hold come before its own at the same distance.
    /// </summary>
    public static IReadOnlyList<PlaceView> Targets(StrategicView? view, ArmyView? army, int? nation)
    {
        if (view is null || army is null) return [];

        double Far(PlaceView p) => Math.Pow(p.MapX - army.MapX, 2) + Math.Pow(p.MapY - army.MapY, 2);
        return [.. view.Places.Where(p => p.Id != army.Site).OrderBy(Far).ThenBy(p => p.Owner == nation).Take(Shown)];
    }

    /// <summary>
    /// Takes the answer meant for this player, once; true when it is a new one.
    /// </summary>
    public bool Hear(ReplyView? reply)
    {
        if (reply is null || Said is { } was && was.Serial == reply.Serial && was.Text == reply.Text) return false;

        Said = (reply.Serial, reply.Ok, reply.Text);
        Sent = "";
        return true;
    }

    /// <summary>
    /// One line for the window's foot: the answer if there is one, or that the order is on its way.
    /// </summary>
    public string Status => Sent.Length > 0 ? Sent : Said is { } s ? "Server: " + s.Text : "";

    // ───────────── What the buttons ask ─────────────

    static (CitizenRequest? Request, string? Error) Need(int? army, int? place, Func<int, int, CitizenRequest> make, bool needPlace = true) =>
        army is not int a ? (null, "Choose one of your armies first.") : needPlace && place is not int p ? (null, "Choose a place first.") : (make(a, place ?? 0), null);

    public (CitizenRequest? Request, string? Error) March(StrategicView? view) => Need(Army, Place, OrderForms.March);

    /// <summary>
    /// The march to a place of another nation: when it is at war with it the army attacks, when not the server says what the road would be.
    /// </summary>
    public (CitizenRequest? Request, string? Error) Attack(StrategicView? view, CitizenView? you)
    {
        if (Place is int p && view?.Places.FirstOrDefault(x => x.Id == p) is { } place && (place.Owner is null || place.Owner == you?.Nation)) return (null, "An attack is on a place of another nation.");

        return Need(Army, Place, OrderForms.March);
    }

    public (CitizenRequest? Request, string? Error) Hold() => Need(Army, 0, (a, _) => OrderForms.Hold(a), needPlace: false);

    public (CitizenRequest? Request, string? Error) Retreat() => Need(Army, 0, (a, _) => OrderForms.Retreat(a), needPlace: false);

    static bool Number(string s, out int n) => int.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out n);

    /// <summary>
    /// An order to the court: <paramref name="what"/> is promote, demote, job, fire, jail or release; the rank or job is <see cref="Word"/>.
    /// </summary>
    public (CitizenRequest? Request, string? Error) Order(string what)
    {
        if (!Number(Member, out int member)) return (null, "Type the member's number (the Court button lists them).");

        string word = Word.Trim().ToLowerInvariant();
        switch (what)
        {
            case "promote" or "demote":
                return OrderForms.Ranks.Contains(word) ? (what == "promote" ? OrderForms.Promote(member, word) : OrderForms.Demote(member, word), null) : (null, $"Type a rank: {string.Join(", ", OrderForms.Ranks)}.");
            case "job":
                return Hierarchy.Jobs.Contains(word) ? (OrderForms.Job(member, word), null) : (null, $"Type a job: {string.Join(", ", Hierarchy.Jobs)}.");
            case "fire": return (OrderForms.Fire(member), null);
            case "jail": return (OrderForms.Jail(member), null);
            case "release": return (OrderForms.Release(member), null);
            default: return (null, "Unknown order.");
        }
    }

    /// <summary>
    /// What a button at the war table asks: look, mark the chosen place with <see cref="Kind"/>, move a piece there, name a piece, take it away or clear
    /// the player's own.
    /// </summary>
    public (CitizenRequest? Request, string? Error) Table(string what)
    {
        if (Army is not int army) return (null, "Choose one of your armies first.");

        switch (what)
        {
            case "list": return (OrderForms.Table(), null);
            case "view": return (OrderForms.Table(army), null);
            case "clear": return (OrderForms.Clear(army), null);
            case "mark":
                return Place is not int place ? (null, "Choose a place first.")
                    : OrderForms.Points.Contains(Kind) ? (OrderForms.Mark(army, Kind, place, Word.Trim()), null) : (null, $"Pieces: {string.Join(", ", OrderForms.Points)}.");
            case "move": return Number(Piece, out int moved) ? Place is int to ? (OrderForms.MovePiece(army, moved, to), null) : (null, "Choose a place first.") : (null, "Type the piece's number.");
            case "label": return Number(Piece, out int named) ? (OrderForms.Label(army, named, Word.Trim()), null) : (null, "Type the piece's number.");
            case "remove": return Number(Piece, out int gone) ? (OrderForms.Remove(army, gone), null) : (null, "Type the piece's number.");
            default: return (null, "Unknown button.");
        }
    }
}
