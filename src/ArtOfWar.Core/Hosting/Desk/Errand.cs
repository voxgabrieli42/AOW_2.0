using System.Text.Json.Nodes;

namespace ArtOfWar.Core.Hosting.Desk;

/// <param name="Value">What goes into the order: a number, a word or a yes. Null: the question is left out of it.</param>
public sealed record Choice(string Text, string More = "", object? Value = null);

/// <summary>
/// What an order still needs to know. <paramref name="Key"/> is the order's field; <paramref name="Typed"/> asks for words instead of a choice.
/// </summary>
/// <param name="Places">The choices are places, so the map can be clicked to answer.</param>
public sealed record Question(string Title, string Key, IReadOnlyList<Choice> Choices, bool Typed = false, bool Places = false);

/// <summary>
/// An order on its way to being complete: questions are asked one after another (each made when its turn comes, as it may depend on the answers before
/// it), and then it is done.
/// </summary>
public sealed class Errand
{
    readonly Queue<Func<JsonObject, Question>> _asks;
    readonly Action<JsonObject> _done;

    public JsonObject Draft { get; }

    public Question? Asking { get; private set; }

    public Errand(JsonObject draft, IEnumerable<Func<JsonObject, Question>> asks, Action<JsonObject> done)
    {
        (Draft, _asks, _done) = (draft, new(asks), done);
        Next();
    }

    void Next()
    {
        Asking = _asks.TryDequeue(out var ask) ? ask(Draft) : null;
        if (Asking is null) _done(Draft);
    }

    public void Answer(object? value)
    {
        if (Asking is not { } q) return;

        if (value is not null) Told.Put(Draft, q.Key, value);
        Next();
    }
}
