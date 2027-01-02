// The two places the helm reaches past Meitou's public mod API, as combat mode's HostBridge does, each behind a try so a game update that moves
// them leaves the helm on the keys only: whether a key is held now (the game's own input state), and the Vulkan host's Silk.NET input for a
// gamepad (GameLoop._silkInput; the Metal host has none). Needs MeitouPublicized (the csproj); checked against MeitouClient v0.31.1.
using Meitou.Game.Host.Input;
using Meitou.Modding;
using Silk.NET.Input;
using Key = Meitou.Game.Host.Input.Key;

namespace ArtOfWar.Naval.Host;

static class HelmInput
{
    public static bool Held(ModFrame frame, Key key)
    {
        try
        {
            return frame._host.Session.Input.IsHeld(Binding.Of(key));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static IGamepad? Pad(ModFrame frame)
    {
        try
        {
            return frame._host.GameLoop?._silkInput?.Gamepads.FirstOrDefault(p => p.IsConnected);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
