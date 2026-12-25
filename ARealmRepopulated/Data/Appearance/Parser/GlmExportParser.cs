using ARealmRepopulated.Data.Appearance.Parser.Glamourer;
using ARealmRepopulated.Infrastructure;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Data.Appearance.Parser;

/// <summary>
/// Clipboard exports of Glamourer are base64 strings starting with a version byte and then continuing with a gzip compressed json.
/// </summary>
[AppearanceParser(Priority = 4)]
public class GlmExportParser(ArrpItemData itemData) : IAppearanceParser {

    public NpcAppearanceData Parse(Stream data, NpcAppearanceData current) {

        if (data.Length > 1024 * 1024)
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, $"the data has {data.Length} bytes, too many for a GLM export");

        using var reader = new StreamReader(data, Encoding.UTF8, leaveOpen: true);
        return GlmDesignReader.Read(ReadGlmExport(reader.ReadToEnd()), current, itemData);
    }

    public static JsonObject ReadGlmExport(string glmExport) {

        byte[] data;
        try {
            data = Convert.FromBase64String(glmExport);
        } catch (FormatException ex) {
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the design is not base64 text", ex);
        }

        if (data.Length < 3 || data[1] != 0x1F || data[2] != 0x8B)
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the design has no gzip stream behind its first byte");

        try {
            // skip the version byte and decompress the rest
            using var compressed = new MemoryStream(data, 1, data.Length - 1);
            using var json = new GZipStream(compressed, CompressionMode.Decompress);
            return JsonNode.Parse(json) as JsonObject
                ?? throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the design does not contain a json object");
        } catch (Exception ex) when (ex is JsonException or InvalidDataException) {
            throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the design is not readable", ex);
        }
    }
}
