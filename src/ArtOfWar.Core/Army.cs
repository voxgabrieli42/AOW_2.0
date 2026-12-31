using System.Text.Json.Nodes;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// Something with a garrison: a site, or the stand-in armies.js passes to <see cref="Sim.Capture"/> when an army takes a place.
/// </summary>
public interface IGarrison
{
    double Garrison { get; set; }
}

/// <summary>
/// A mobile force (armies.js <c>raiseArmy</c>), its units (units.js) and what it took along (battle.js).
/// </summary>
public sealed class Army
{
    public int Id { get; init; }

    public int Faction { get; set; }

    public int? General { get; set; }

    public double Troops { get; set; }

    /// <summary>
    /// Troops of the capital army that march with it, or null.
    /// </summary>
    public double? Elite { get; set; }

    public double Morale { get; set; }

    public double Supply { get; set; }

    public int Site { get; set; }

    public List<int> Path { get; set; } = [];

    public int Progress { get; set; }

    /// <summary>
    /// idle, march, attack, siege or return.
    /// </summary>
    public string Mission { get; set; } = "idle";

    public int? Target { get; set; }

    public int Born { get; init; }

    public int IdleSince { get; set; }

    public int Fought { get; set; }

    /// <summary>
    /// The equipment by kind (battle.js KIT), in the order it was listed, or null.
    /// </summary>
    public JsMap<string, double>? Kit { get; set; }

    public bool? Levy { get; init; }

    public bool? Detached { get; init; }

    public string? Name { get; init; }

    public List<Unit>? Units { get; set; }

    public int? NextUnit { get; set; }

    public Incoming? Incoming { get; set; }

    public double? Wounded { get; set; }

    /// <summary>
    /// The day the fear of punishment stops steadying the troops (<c>discipline</c>), or null.
    /// </summary>
    public int? Discipline { get; set; }

    /// <summary>
    /// Ordered across the land of nations at peace with it, which is war on each as it comes in (<c>cross</c>): true until it stops, else null.
    /// </summary>
    public bool? Cross { get; set; }

    /// <summary>
    /// The horses it rides (horses.js), half its men at most; null for an army that never had any.
    /// </summary>
    public double? Horses { get; set; }

    /// <summary>
    /// Fields of a save this model does not know, kept and written back as they were.
    /// </summary>
    public JsonObject? Extra { get; set; }
}

/// <summary>
/// A high commander on the way to take over an army.
/// </summary>
public sealed record Incoming(int Member, int At);

/// <summary>
/// A unit of an army (units.js <c>newUnit</c>): its troops, its leader and its own order.
/// </summary>
public sealed class Unit
{
    public int Id { get; init; }

    public string Name { get; set; } = "";

    public double N { get; set; }

    public string Order { get; set; } = "line";

    public required UnitLeader Leader { get; set; }

    public bool Special { get; set; }

    /// <summary>
    /// recruit, trained, veteran or crack once battles have taught it; null until then.
    /// </summary>
    public string? Train { get; set; }

    /// <summary>
    /// The day its panic ends; 0 once it has calmed, null if it never panicked.
    /// </summary>
    public int? Panic { get; set; }

    public double? Xp { get; set; }

    /// <summary>
    /// Members who serve in it without leading it.
    /// </summary>
    public List<int>? Men { get; set; }
}

/// <summary>
/// Who leads a unit: a made-up officer, or a member of the court (<see cref="Member"/> id).
/// </summary>
public sealed record UnitLeader(string Name, double Skill, int? Member);
