using System.Collections;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ARealmRepopulated.Core.Json;

public static class EmptyCollectionModifier {
    public static void Instance(JsonTypeInfo typeInfo) {
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
            return;

        foreach (var propertyInfo in typeInfo.Properties) {
            if (!typeof(ICollection).IsAssignableFrom(propertyInfo.PropertyType))
                continue;

            var ignoreAttribute = propertyInfo.AttributeProvider?.GetCustomAttributes(typeof(JsonIgnoreAttribute), true).OfType<JsonIgnoreAttribute>().FirstOrDefault();
            if (ignoreAttribute?.Condition != JsonIgnoreCondition.WhenWritingDefault)
                continue;

            propertyInfo.ShouldSerialize = static (_, value) => value is ICollection { Count: > 0 };
        }
    }
}
