using System.Text.Json;
using ArtOfWar.Core.Hosting;

namespace ArtOfWar.Core.Tests;

public class ViewCodecTests
{
    static byte[] Encode(StrategicView view)
    {
        using var buffer = new MemoryStream();
        using (var w = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true)) StrategicViewCodec.Write(w, view);
        return buffer.ToArray();
    }

    static StrategicView Decode(byte[] bytes) => StrategicViewCodec.Read(new BinaryReader(new MemoryStream(bytes)));

    static string Text(StrategicView v) => JsonSerializer.Serialize(v, new JsonSerializerOptions { IncludeFields = true });

    [Fact]
    public void A_grown_worlds_view_arrives_as_it_was_sent()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 7, Bots: 3));
        bool battles = false, next = false, lord = false, colony = false, unowned = false;
        for (int i = 0; i < 60; i++)
        {
            Sim.Run(w, 10);
            var view = StrategicHost.MakeView(w, new HostSettings(), epoch: i + 1);
            var got = Decode(Encode(view));
            Assert.Equal(Text(view), Text(got));
            Assert.Equal(view.Nations.Select(n => n.Colour), got.Nations.Select(n => n.Colour));
            battles |= view.Battles.Count > 0;
            next |= view.Armies.Any(a => a.Next is not null);
            lord |= view.Nations.Any(n => n.Lord is not null);
            colony |= view.Places.Any(p => p.Colony is not null);
            unowned |= view.Places.Any(p => p.Owner is null);
        }
        Assert.True(battles && next && lord && colony && unowned, $"the worlds checked hold every kind of thing: battles {battles}, marches {next}, vassals {lord}, colonies {colony}, free places {unowned}");
    }

    [Fact]
    public void Two_views_in_turn_are_each_written_as_themselves()
    {
        var w = Sim.CreateWorld(new WorldOptions(Seed: 7));
        var first = StrategicHost.MakeView(w, new HostSettings(), 1);
        Sim.Run(w, 5);
        var second = StrategicHost.MakeView(w, new HostSettings(), 1);
        byte[] a = Encode(first), b = Encode(second);
        Assert.NotEqual(a, b);
        Assert.Equal(a, Encode(first));
        Assert.Equal(b, Encode(second));
    }

    [Fact]
    public void Damaged_bytes_throw_and_do_not_hang()
    {
        byte[] bytes = Encode(StrategicHost.MakeView(Sim.CreateWorld(new WorldOptions(Seed: 7)), new HostSettings(), 1));
        for (int cut = 0; cut < bytes.Length; cut += 97) Assert.Throws<EndOfStreamException>(() => Decode(bytes[..cut]));
        byte[] huge = [.. bytes];
        BitConverter.TryWriteBytes(huge.AsSpan(20), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => Decode(huge));
    }
}
