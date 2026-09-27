using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Photo.Library.Core;

/// <summary>
/// Marks a type whose JSON names are camelCase (serde <c>rename_all = "camelCase"</c>).
/// Unmarked types use snake_case, which is serde's default for Rust field names.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
public sealed class CamelCaseAttribute : Attribute;

/// <summary>
/// PascalCase to snake_case exactly as the Rust field names were written:
/// every capital letter starts a new word (EFNumber -> e_f_number).
/// </summary>
public sealed class RustSnakeCaseNamingPolicy : JsonNamingPolicy
{
    public override string ConvertName(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }
}

/// <summary>PascalCase to camelCase by lowercasing only the first character.</summary>
public sealed class SimpleCamelCaseNamingPolicy : JsonNamingPolicy
{
    public override string ConvertName(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}

public static class Json
{
    static readonly RustSnakeCaseNamingPolicy Snake = new();
    static readonly SimpleCamelCaseNamingPolicy Camel = new();

    public static readonly JsonSerializerOptions Options = CreateOptions(indented: false);
    public static readonly JsonSerializerOptions Pretty = CreateOptions(indented: true);

    static JsonSerializerOptions CreateOptions(bool indented)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = indented,
            PropertyNamingPolicy = Snake,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            IncludeFields = false,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ApplyNaming } },
        };
        options.Converters.Add(new FloatConverter());
        options.Converters.Add(new DoubleConverter());
        return options;
    }

    static void ApplyNaming(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object) return;
        bool camel = info.Type.IsDefined(typeof(CamelCaseAttribute), inherit: false);
        foreach (var prop in info.Properties)
        {
            if (prop.AttributeProvider?.IsDefined(typeof(JsonPropertyNameAttribute), false) == true)
                continue;
            if (prop.AttributeProvider is System.Reflection.MemberInfo member)
                prop.Name = camel ? Camel.ConvertName(member.Name) : Snake.ConvertName(member.Name);
        }
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static string SerializePretty<T>(T value) => JsonSerializer.Serialize(value, Pretty);
    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

    /// <summary>serde_json writes non-finite floats as null; mirror that instead of throwing.</summary>
    sealed class FloatConverter : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) =>
            reader.TokenType == JsonTokenType.Null ? 0f : reader.GetSingle();
        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions o)
        {
            if (float.IsFinite(value)) writer.WriteNumberValue(value); else writer.WriteNullValue();
        }
    }

    sealed class DoubleConverter : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) =>
            reader.TokenType == JsonTokenType.Null ? 0d : reader.GetDouble();
        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions o)
        {
            if (double.IsFinite(value)) writer.WriteNumberValue(value); else writer.WriteNullValue();
        }
    }
}
