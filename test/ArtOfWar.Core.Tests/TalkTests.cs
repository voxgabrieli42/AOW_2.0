using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Tests;

public class TalkTests
{
    static readonly JsonElement Trace = Golden.Load("talk");

    public static TheoryData<int> Docs => Golden.Indices(Trace.GetProperty("docs"));

    [Theory]
    [MemberData(nameof(Docs))]
    public void Answers_as_talk_js(int index)
    {
        var doc = JsonNode.Parse(Trace.GetProperty("docs")[index].GetRawText())!.AsObject();
        var texts = Trace.GetProperty("texts").EnumerateArray().ToList();
        var langs = Trace.GetProperty("langs").EnumerateArray().Select(l => l.ValueKind == JsonValueKind.Null ? null : l.GetString()).ToList();
        var replies = Trace.GetProperty("replies")[index];
        for (int t = 0; t < texts.Count; t++)
        {
            for (int l = 0; l < langs.Count; l++)
            {
                var text = JsonNode.Parse(texts[t].GetRawText());
                string want = replies[t][l].GetString()!;
                string got = Talk.Reply(doc, text, langs[l]);
                Assert.True(want == got, $"text {texts[t].GetRawText()}, lang {langs[l] ?? "none"}:\n want {want}\n  got {got}");
            }
        }
    }
}
