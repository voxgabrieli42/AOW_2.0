namespace ArtOfWar.Together.Guests;

/// <summary>
/// The creators' mods this one serves (docs/MODS.md has who made them, and what of Art of War each one meets).
/// </summary>
public static class Known
{
    public static readonly Guest[] All =
    [
        // Practice fights between one's own people, for their skills. A bout between prisoners needs a cage of the clan's own.
        new("SparringMeitou", "0.4.0")
        {
            Commands =
            [
                new("SparringMeitou.SparCommand") { Own = ["A", "B"] },
                new("SparringMeitou.TeamSparCommand") { Own = ["A", "B"] },
                new("SparringMeitou.StopSparCommand") { Own = ["Who"] },
            ],
            Turns = [new("SparringMeitou.SparSystem", "IsPlayers", "cage")],
        },

        // Storehouses, their haulers and the limits on what machines make. A scan looks around one storehouse: only at its own clan's things.
        new("storage", "0.1.42")
        {
            Commands =
            [
                new("Storage.SetFilterCommand") { Sites = ["Storehouse"] },
                new("Storage.SetNodeActiveCommand") { Sites = ["Storehouse"] },
                new("Storage.SetFlowOrderCommand") { Sites = ["Storehouse"] },
                new("Storage.SetPickUpCommand") { Sites = ["Storehouse"] },
                new("Storage.PlaceNodeCommand") { Sites = ["Storehouse"] },
                new("Storage.CopyNodeCommand") { Sites = ["Storehouse"] },
                new("Storage.LinkCommand") { Sites = ["Storehouse", "From", "To"] },
                new("Storage.RescanCommand") { Sites = ["Storehouse"] },
                new("Storage.AssignHaulersCommand") { Sites = ["Storehouse"] },
                new("Storage.GoToStorageCommand") { Own = ["Who"], Sites = ["Site"] },
                new("Storage.Holds.SetHoldCommand") { Sites = ["Site"] },
            ],
            Turns =
            [
                new("Storage.Network.NetworkScan", "Scan", "storehouse"),
                new("Storage.StorageSystem", "Apply", "command"),
                new("Storage.Holds.HoldSystem", "Set", "set"),
            ],
        },

        // Posts, training, breeding and beast capsules. An animal fetches from the machines of the clan whose storage it serves.
        new("husbandry", "0.11.34")
        {
            Commands = [new("Husbandry.Capsules.ThrowCapsuleCommand") { Own = ["Throwers"] }],
            Turns = [new("Husbandry.Training.Fetching", "Holds", "store")],
        },
        new("animal.behaviors", "0.2.5"),

        // Tiredness. Auto-Sleep is one switch for the whole world, so players cannot turn it: it stays as the server has it.
        new("kenzzz", "0.12.0"),

        new("kenshi.races", "0.24.19"),
    ];
}
