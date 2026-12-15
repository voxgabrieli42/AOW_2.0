namespace ArtOfWar.Core;

/// <summary>
/// The players' trade (strategic-server/src/trade.js). Only its daily step is called by the simulation, and it does nothing until a person
/// trades: a world of computer-led nations and scripted players never has a market.
/// </summary>
public static class Trade
{
    public static void StepCaravans(World w)
    {
        if (w.Trade is null) return;
        throw new NotSupportedException("trade.js (the players' market) is not ported yet: a world with a market cannot be stepped in C#");
    }
}
