using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CraftDeck.Services;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T? Load<T>(string text) => JsonSerializer.Deserialize<T>(text, Options);

    public static string Save(object value) => JsonSerializer.Serialize(value, Options);

    public static JsonDocument Document(string text) => JsonDocument.Parse(EscapeInStrings(text));

    public static string EscapeInStrings(string text)
    {
        var first = text.AsSpan().IndexOfAny("\t\r\n");
        if (first < 0)
        {
            for (var i = 0; i < text.Length; i++)
                if (text[i] < ' ') { first = i; break; }
        }
        if (first < 0) return text;

        var sb = new StringBuilder(text.Length + 16);
        sb.Append(text, 0, first);
        var inString = false;
        var escaped = false;
        for (var i = first; i < text.Length; i++)
        {
            var c = text[i];
            if (!inString)
            {
                if (c == '"') inString = true;
                sb.Append(c);
                continue;
            }
            if (escaped)
            {
                sb.Append(c);
                escaped = false;
                continue;
            }
            if (c == '\\')
            {
                sb.Append(c);
                escaped = true;
                continue;
            }
            if (c == '"')
            {
                inString = false;
                sb.Append(c);
                continue;
            }
            if (c < ' ')
            {
                sb.Append(c switch
                {
                    '\t' => "\\t",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    _ => "\\u" + ((int)c).ToString("x4"),
                });
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }
}
