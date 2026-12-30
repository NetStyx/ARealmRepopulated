using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ARealmRepopulated.Core.Json;

public static class JsonOptions {
    public static readonly JsonSerializerOptions ArrpDefaults = new() {
        Converters = { new Vector3Converter(), new Vector4Converter(), new JsonStringEnumConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver {
            Modifiers = { NullStringModifier.Instance, DefaultValueModifier.Instance, EmptyCollectionModifier.Instance }
        }
    };

    public static readonly JsonSerializerOptions CharacterFileDefaults = new(ArrpDefaults) {
        RespectNullableAnnotations = true,
    };

    public static readonly JsonSerializerOptions CharaFileDefaults = new(JsonSerializerDefaults.Web) {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}
