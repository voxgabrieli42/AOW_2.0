// The C# side of the parity probe (tools/parity/node-probe.mjs is the Node side): `hashes <seed> <bots> <ticks>` prints one hash a day,
// tick 0 being the new world; `dump <seed> <bots> <tick>` prints the canonical text of that day.
using ArtOfWar.Core;

string mode = args[0];
var w = Sim.CreateWorld(new WorldOptions(Seed: double.Parse(args[1]), Bots: int.Parse(args[2])));
int ticks = int.Parse(args[3]), last = 0;
using var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = false };
if (mode == "hashes")
{
    stdout.WriteLine(WorldJson.Hash(WorldJson.DayText(w, last)));
    last = w.Seq;
    for (int t = 1; t <= ticks; t++)
    {
        try
        {
            Sim.Step(w);
        }
        catch (Exception e)
        {
            stdout.WriteLine($"exception at tick {t}: {e}");
            break;
        }
        stdout.WriteLine(WorldJson.Hash(WorldJson.DayText(w, last)));
        last = w.Seq;
    }
}
else
{
    for (int t = 1; t <= ticks; t++)
    {
        last = w.Seq;
        Sim.Step(w);
    }
    stdout.WriteLine(WorldJson.DayText(w, ticks == 0 ? 0 : last));
}
