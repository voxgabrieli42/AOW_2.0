using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArtOfWar.Core.Js;

namespace ArtOfWar.Core;

/// <summary>
/// What the Red Caravaneer says when a player talks to him in the Trade tab (strategic-server/src/talk.js). He answers from what the
/// caravan knows about that player (the trade document caravan.js builds), in Spanish or English, the way hivers speak: of himself as "this
/// one". No language model: words he recognises, and the player's own numbers.
/// </summary>
public static class Talk
{
    static readonly Dictionary<string, (string En, string Es)> Lines = new()
    {
        ["hello"] = ("Greetings, {name}. This one keeps the depot of Crimson Caravan. Ask about your goods, prices, guards, insurance or routes.", "Saludos, {name}. Este guarda el depósito de Crimson Caravan. Pregunta por tu mercancía, precios, guardias, seguro o rutas."),
        ["thanks"] = ("This one only does what the Queen of roads asks. Go well.", "Este solo hace lo que pide la Reina de los caminos. Ve con bien."),
        ["bye"] = ("Go well, {name}. The caravan always arrives.", "Ve con bien, {name}. La caravana siempre llega."),
        ["who"] = ("This one is the Red Caravaneer, a hiver of Crimson Caravan. Red hivers carry what players trade, and they have never failed to arrive. Sometimes late. Never lost.", "Este es el Caravanero Rojo, hiver de Crimson Caravan. Los hivers rojos llevan lo que comercian los jugadores y nunca han dejado de llegar. A veces tarde. Nunca perdidos."),
        ["unknown"] = ("This one does not understand. Ask: where are my goods, what do you sell, how much, guards, insurance, routes, Discord.", "Este no entiende. Pregunta: dónde está mi mercancía, qué vendes, cuánto cuesta, guardias, seguro, rutas, Discord."),
        ["none"] = ("Nothing of yours is on the road. Make an offer in Offers; when somebody accepts, a hiver leaves at once.", "No tienes nada en camino. Haz una oferta en Ofertas; cuando alguien la acepte, sale un hiver enseguida."),
        ["fee"] = ("The messenger costs each side 3 % of what it receives, 10 cats at least. This one sells his own goods at {buy} % of their worth and buys yours at {sell} %.", "El mensajero cuesta a cada parte un 3 % de lo que recibe, 10 cats como mínimo. Este vende lo suyo al {buy} % de su valor y compra lo tuyo al {sell} %."),
        ["guards"] = ("A guard costs from {gf} cats and adds {gp} strength, up to {gm}. A mercenary costs from {mf} and adds {mp}, up to {mm}. Longer roads cost more. Hire them on the journey, in On the road.", "Un guardia cuesta desde {gf} cats y suma {gp} de fuerza, hasta {gm}. Un mercenario cuesta desde {mf} y suma {mp}, hasta {mm}. Los caminos largos cuestan más. Contrátalos en el viaje, en En camino."),
        ["insurance"] = ("Insurance pays whoever was to receive the goods everything that is stolen. It is bought before the hiver leaves, while he packs.", "El seguro paga a quien iba a recibir la mercancía todo lo que se roben. Se compra antes de que salga el hiver, mientras empaqueta."),
        ["routes"] = ("A trade route repeats a trade every so many days with a caravan company: Crimson Caravan is fast, Scarlet Haulers cheap, Vermilion Vanguard strong. Both depots must have the goods each time.", "Una ruta comercial repite un trato cada tantos días con una compañía de caravanas: Crimson Caravan es rápida, Scarlet Haulers barata y Vermilion Vanguard fuerte. Los dos depósitos deben tener la mercancía cada vez."),
        ["discord"] = ("This one also listens on Discord. Press Link Discord in Goods and write /link with the code there.", "Este también escucha en Discord. Pulsa Vincular Discord en Mercancía y escribe allí /link con el código."),
        ["linked"] = ("You are linked. On Discord this one tells you when your goods move, and takes your orders.", "Ya estás vinculado. En Discord este te avisa cuando se mueve tu mercancía, y acepta tus órdenes."),
        ["danger"] = ("Fights this one has won on the roads: {won}. Bandits are many, beak things and skin bandits fewer, and something worse comes now and then. Guards make it rarer; insurance makes it painless.", "Peleas que este ha ganado en los caminos: {won}. Los bandidos son muchos; los picudos y los bandidos de piel, menos; y de vez en cuando llega algo peor. Los guardias lo hacen más raro; el seguro, indoloro."),
        ["empty"] = ("This one has nothing to sell yet. He keeps what he takes from those he beats, and what players sell him.", "Este aún no tiene nada que vender. Guarda lo que quita a quienes vence, y lo que le venden los jugadores."),
        ["depot"] = ("In your depot: {cats} cats and {kinds} kinds of goods, worth {value} cats. Only what is in the depot can be traded.", "En tu depósito: {cats} cats y {kinds} tipos de mercancía, por valor de {value} cats. Solo se comercia con lo que hay en el depósito."),
        ["offers"] = ("{n} offers wait for your answer, in Offers.", "{n} ofertas esperan tu respuesta, en Ofertas."),
    };

    /// <summary>
    /// The first match wins; words in both languages.
    /// </summary>
    static readonly (string Topic, Regex Re)[] Topics =
    [
        ("where", JsRegex.Create(@"\b(where|when|eta|arriv\w*|my goods|track|d[oó]nde|cu[aá]ndo|lleg\w*|env[ií]o\w*|mi mercanc[ií]a|paquete)\b")),
        ("sell", JsRegex.Create(@"\b(sell|buy|shop|wares|have|stock|vend\w*|compr\w*|tienes|tienda|ofreces|art[ií]culos?|objetos?)\b")),
        ("guards", JsRegex.Create(@"\b(guard\w*|mercenar\w*|escort\w*|escolta\w*|protec\w*)\b")),
        ("insurance", JsRegex.Create(@"\b(insur\w*|asegur\w*|seguro)\b")),
        ("fee", JsRegex.Create(@"\b(fee|cost\w*|price\w*|how much|tarifa|precio\w*|cu[aá]nto|cobras?)\b")),
        ("routes", JsRegex.Create(@"\b(route\w*|caravans?|compan\w*|ruta\w*|caravanas?|compa[nñ][ií]a\w*)\b")),
        ("discord", JsRegex.Create(@"\b(discord|link|vincul\w*)\b")),
        ("danger", JsRegex.Create(@"\b(bandit\w*|danger\w*|safe\w*|attack\w*|robb\w*|bandid\w*|peligr\w*|asalt\w*|rob[oa]\w*)")),
        ("depot", JsRegex.Create(@"\b(depot|cats|money|dep[oó]sito|dinero)\b")),
        ("offers", JsRegex.Create(@"\b(offers?|deals?|ofertas?|tratos?)\b")),
        ("who", JsRegex.Create(@"\b(who|your name|what are you|qui[eé]n|c[oó]mo te llamas|qu[eé] eres)\b")),
        ("thanks", JsRegex.Create(@"\b(thanks?|thank you|gracias)\b")),
        ("bye", JsRegex.Create(@"\b(bye|goodbye|farewell|adi[oó]s|hasta luego)\b")),
        ("hello", JsRegex.Create(@"\b(hi|hello|hey|greetings|hola|buenas|saludos)\b")),
    ];

    static readonly Regex Spanish = JsRegex.Create(@"[ñáéíóú¿¡]|\b(hola|d[oó]nde|cu[aá]nto|qu[eé]|mercanc[ií]a|gracias|vendes|tienes|seguro|guardias?|bandid\w*|peligr\w*|ruta\w*|precio\w*|adi[oó]s|caravanas?)\b");
    static readonly Regex Placeholder = JsRegex.Create(@"\{(\w+)\}");
    static readonly Regex Thousands = JsRegex.Create(@"\B(?=(\d{3})+$)");

    /// <summary>
    /// <c>talk(d, text, lang)</c>: the reply to <paramref name="text"/> (any JSON value, read as JavaScript's <c>String</c> would). The
    /// language is <paramref name="lang"/> when it is "es" or "en", otherwise guessed from the words.
    /// </summary>
    public static string Reply(JsonObject d, JsonNode? text, string? lang)
    {
        string raw = text is null ? "" : JsValue.ToJsString(text);
        string q = JsString.ToLowerCase(raw.Length > 300 ? raw[..300] : raw);
        string l = lang is "es" or "en" ? lang : Spanish.IsMatch(q) ? "es" : "en";
        var y = d["you"]!.AsObject();
        var k = d["keeper"] as JsonObject ?? new JsonObject { ["goods"] = new JsonArray(), ["buy"] = 1.25, ["sell"] = 0.6, ["won"] = 0 };
        if (JsString.Trim(q).Length == 0) return Say(l, "hello", ("name", Opt(y["name"])));

        string topic = Topics.FirstOrDefault(t => t.Re.IsMatch(q)).Topic ?? "unknown";
        var shipments = d["shipments"]!.AsArray();
        switch (topic)
        {
            case "where":
                if (shipments.Count == 0) return Say(l, "none");
                return string.Join(" ", shipments.Take(3).Select(s => Where(l, s!.AsObject())));
            case "sell":
            {
                var goods = k["goods"]!.AsArray();
                if (goods.Count == 0) return Say(l, "empty");
                var sorted = goods.Select(g => g!.AsObject()).ToList()
                    .SortJs((a, b) => JsValue.ToNumber(b["price"]) * JsValue.ToNumber(b["n"]) - JsValue.ToNumber(a["price"]) * JsValue.ToNumber(a["n"]));
                string best = string.Join(", ", sorted.Take(4).Select(g =>
                    $"{(JsValue.ToNumber(g["n"]) > 1 ? $"{N(l, g["n"])} × " : "")}{Template(g, "name")} ({N(l, g["price"])} cats)"));
                return l == "es"
                    ? $"Este tiene: {best}. Están a la derecha; haz clic para comprar. También compra lo de tu depósito, a la izquierda."
                    : $"This one has: {best}. They are on the right; click to buy. He also buys what is in your depot, on the left.";
            }
            case "guards":
            {
                var e = d["rules"]!["escort"]!;
                return Say(l, "guards", ("gf", N(l, e["guard"]!["fee"])), ("gp", Opt(e["guard"]!["power"])), ("gm", Opt(e["guard"]!["most"])),
                    ("mf", N(l, e["mercenary"]!["fee"])), ("mp", Opt(e["mercenary"]!["power"])), ("mm", Opt(e["mercenary"]!["most"])));
            }
            case "insurance":
            {
                var s = shipments.FirstOrDefault(x => x!["premium"] is not null);
                return Say(l, "insurance") + (s is null ? ""
                    : l == "es" ? $" Asegurar a {Template(s, "hiver")} cuesta ahora {N(l, s["premium"])} cats."
                    : $" Insuring {Template(s, "hiver")} costs {N(l, s["premium"])} cats now.");
            }
            case "fee":
                return Say(l, "fee", ("buy", Number(JsMath.Round(JsValue.ToNumber(k["buy"]) * 100))),
                    ("sell", Number(JsMath.Round(JsValue.ToNumber(k["sell"]) * 100))));
            case "routes":
            {
                int active = d["routes"]!.AsArray().Count(r => JsValue.IsString(r!["state"], out string st) && st == "active");
                return Say(l, "routes") + (active == 0 ? "" : l == "es" ? $" Tienes {active} en marcha." : $" You have {active} running.");
            }
            case "discord":
                return Say(l, JsValue.Truthy(y["discord"]) ? "linked" : "discord");
            case "danger":
                return Say(l, "danger", ("won", N(l, k["won"])));
            case "depot":
                return Say(l, "depot", ("cats", N(l, y["depotCats"])), ("kinds", Number(y["depot"]!.AsArray().Count)), ("value", N(l, y["depotValue"])));
            case "offers":
            {
                int waiting = d["trades"]!.AsArray().Count(x => JsValue.Truthy(x!["forMe"]));
                return waiting > 0 ? Say(l, "offers", ("n", Number(waiting)))
                    : l == "es" ? "Nadie te ha hecho ninguna oferta ahora mismo. Haz tú una en Ofertas." : "Nobody has an offer for you right now. Make one in Offers.";
            }
            default:
                return Say(l, topic, ("name", Opt(y["name"])));
        }
    }

    static string Where(string l, JsonObject s)
    {
        bool back = JsValue.ToNumber(s["leg"]) > 0;
        string late = JsValue.Truthy(s["late"]) ? (l == "es" ? $" Va con {N(l, s["late"])} días de retraso." : $" He is {N(l, s["late"])} days late.") : "";
        string at = l == "es" ? $"cerca de {Template(s, "near")}" : $"near {Template(s, "near")}";
        string hiver = Template(s, "hiver"), to = Template(s, "to"), from = Template(s, "from");
        if (back)
        {
            return l == "es"
                ? $"{hiver} ya entregó en {to} y vuelve a {from}, {at}: llega en {Time(l, s["secondsBack"])}.{late}"
                : $"{hiver} delivered in {to} and is coming back to {from}, {at}: there in {Time(l, s["secondsBack"])}.{late}";
        }
        if (JsValue.IsString(s["doing"], out string doing) && doing == "packing")
        {
            return l == "es"
                ? $"{hiver} está empaquetando en {from}; sale en {Time(l, s["secondsToLeave"])} y llega a {to} en {Time(l, s["secondsThere"])}."
                : $"{hiver} is packing in {from}; he leaves in {Time(l, s["secondsToLeave"])} and reaches {to} in {Time(l, s["secondsThere"])}.";
        }
        return l == "es"
            ? $"{hiver} va hacia {to}, {at}: llega en {Time(l, s["secondsThere"])} y vuelve en {Time(l, s["secondsBack"])}.{late}"
            : $"{hiver} is on the way to {to}, {at}: there in {Time(l, s["secondsThere"])}, back in {Time(l, s["secondsBack"])}.{late}";
    }

    /// <summary>
    /// A line of <see cref="Lines"/> with its <c>{key}</c>s filled; a key without a value is left empty.
    /// </summary>
    static string Say(string l, string key, params (string Key, string Value)[] values)
    {
        var line = l == "es" ? Lines[key].Es : Lines[key].En;
        return Placeholder.Replace(line, m => values.FirstOrDefault(v => v.Key == m.Groups[1].Value).Value ?? "");
    }

    /// <summary>
    /// <c>n(l, x)</c>: rounded, with "," (English) or "." (Spanish) between thousands.
    /// </summary>
    static string N(string l, JsonNode? x) => Thousands.Replace(Number(JsMath.Round(JsValue.ToNumber(x))), l == "es" ? "." : ",");

    /// <summary>
    /// <c>time(l, s)</c>: seconds as "45 s", "12 min" or "2 h 5 min"; null when the world stands still.
    /// </summary>
    static string Time(string l, JsonNode? seconds)
    {
        if (seconds is null) return l == "es" ? "cuando el mundo vuelva a moverse" : "when the world moves again";

        double s = Math.Max(0, JsMath.Round(JsValue.ToNumber(seconds)));
        if (s < 90) return $"{Number(s)} s";
        if (s < 5400) return $"{Number(JsMath.Round(s / 60))} min";
        double h = Math.Floor(s / 3600), m = JsMath.Round(s % 3600 / 60);
        return $"{Number(h)} h" + (m != 0 && !double.IsNaN(m) ? $" {Number(m)} min" : "");
    }

    static string Number(double v) => JsNumber.ToString(v);

    /// <summary>
    /// <c>String(v ?? '')</c>.
    /// </summary>
    static string Opt(JsonNode? v) => v is null ? "" : JsValue.ToJsString(v);

    /// <summary>
    /// A property in a template literal: "undefined" when it is missing, "null" when it is null.
    /// </summary>
    static string Template(JsonNode o, string key) =>
        o is JsonObject obj && obj.TryGetPropertyValue(key, out var v) ? JsValue.ToJsString(v) : "undefined";
}
