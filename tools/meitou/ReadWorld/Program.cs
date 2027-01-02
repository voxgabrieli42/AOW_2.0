using System.Security.Cryptography;
using System.Text;
using ArtOfWar.Core;
using ArtOfWar.Core.Hosting;

// Meitou keeps a code mod's save data in <save>/meitou-mods/<mod id>.dat as a container: "MTMD", format, entry count, then each entry as a name
// (length-prefixed) and a length-prefixed block. The mod's own stream, which starts with the "AoW1" magic, is the block of the entry "art-of-war".
string? target = args.FirstOrDefault(a => !a.StartsWith("--"));
if (target is null) { Console.Error.WriteLine("usage: ReadWorld <save folder | art-of-war.dat> [--step <days>]"); return 2; }
int step = args.Contains("--step") ? int.Parse(args[Array.IndexOf(args, "--step") + 1]) : 0;
string file = Directory.Exists(target) ? Path.Combine(target, "meitou-mods", "art-of-war.dat") : target;

byte[] block;
using (var reader = new BinaryReader(File.OpenRead(file), Encoding.UTF8))
{
    if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "MTMD") { Console.Error.WriteLine("not a Meitou mod-data container"); return 1; }
    int format = reader.ReadInt32(), count = reader.ReadInt32();
    block = [];
    for (int i = 0; i < count; i++)
    {
        string name = reader.ReadString();
        int length = reader.ReadInt32();
        byte[] data = reader.ReadBytes(length);
        if (name == "art-of-war") block = data;
    }
    if (block.Length == 0) { Console.Error.WriteLine("no art-of-war entry"); return 1; }
}

string settings = Environment.GetEnvironmentVariable("AOW_SETTINGS") ?? "";
var host = new StrategicHost(settings.Length > 0 ? HostSettings.Load(settings) : new HostSettings()) { Careful = true };
try { host.Read(new MemoryStream(block)); }
catch (InvalidDataException e) { Console.WriteLine($"{{\"readable\":false,\"why\":\"{e.Message}\"}}"); return 1; }
if (host.World is not { } world) { Console.WriteLine("{\"readable\":true,\"world\":false}"); return 0; }

string Digest() => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(",", host.HashParts().Select(p => p.ToString("R")))))).ToLowerInvariant()[..16];
var view = host.View()!;
long before = world.Tick;
string hash = Digest();
string report = $"{{\"readable\":true,\"bytes\":{block.Length},\"tick\":{before},\"seed\":{world.Seed},\"nations\":{view.Nations.Count},\"places\":{view.Places.Count},\"hash\":\"{hash}\",\"trouble\":{(host.Trouble is null ? "null" : $"\"{host.Trouble}\"")}";
if (step > 0)
{
    for (int i = 0; i < step; i++) Sim.Step(world);
    report += $",\"stepped\":{step},\"tickAfter\":{world.Tick},\"hashAfter\":\"{Digest()}\"";
}
Console.WriteLine(report + "}");
return 0;
