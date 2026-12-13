using System.Globalization;
using System.Text.Json;

namespace ArtOfWar.Strategic.Tests;

/// <summary>
/// The golden traces written by tools/trace/run.sh from the Node strategic server; doubles are the hex digits of their IEEE-754 bits.
/// </summary>
static class Golden
{
    public static JsonElement Load(string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", name + ".json"))).RootElement;

    public static double FromBits(JsonElement e) => BitConverter.Int64BitsToDouble(unchecked((long)Convert.ToUInt64(e.GetString(), 16)));

    public static string Bits(double v) => unchecked((ulong)BitConverter.DoubleToInt64Bits(v)).ToString("x16");

    /// <summary>
    /// A JSON number, or the strings "NaN" and "Infinity" the traces use for values JSON cannot hold.
    /// </summary>
    public static double Number(JsonElement e) =>
        e.ValueKind == JsonValueKind.String ? double.Parse(e.GetString()!, CultureInfo.InvariantCulture) : e.GetDouble();

    public static TheoryData<int> Indices(JsonElement array)
    {
        var data = new TheoryData<int>();
        for (int i = 0; i < array.GetArrayLength(); i++) data.Add(i);
        return data;
    }
}
