using ARealmRepopulated.Core.Json;
using ARealmRepopulated.Data.Appearance.Parser.Glamourer;
using ARealmRepopulated.Infrastructure;
using K4os.Compression.LZ4.Legacy;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Data.Appearance.Parser;

/// <summary>
/// A synchronisation file commonly used by modding plugins. Consists of an LZ4 stream with a short header, a json block and then the mod files.
/// Relevant for us is only the header as it contains a glamourer design.
/// </summary>
[AppearanceParser(Priority = 2, Extension = ".mcdf")]
public class McdfFileParser(ArrpItemData itemData) : IAppearanceParser {

    public NpcAppearanceData Parse(Stream data, NpcAppearanceData current)
        => GlmDesignReader.Read(ReadDesign(data), current, itemData);

    private static JsonObject ReadDesign(Stream data) {

        using var decompressed = new LZ4Stream(data, LZ4StreamMode.Decompress, LZ4StreamFlags.HighCompression | LZ4StreamFlags.IsolateInnerStream);
        using var reader = new BinaryReader(decompressed);

        // Data that is no LZ4 stream fails inside the decompressor.
        byte[] signature;
        try {
            signature = reader.ReadBytes(4);
        } catch (Exception ex) {
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the mcdf file contains no LZ4 stream", ex);
        }

        if (!signature.AsSpan().SequenceEqual("MCDF"u8))
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the mcdf file does not start with the 'MCDF' signature");

        // Skip the version byte
        reader.ReadByte();

        // Limit to 64 MB for the header, which is more than enough.
        var headerLength = reader.ReadInt32();
        if (headerLength is <= 0 or > 64 * 1024 * 1024)
            throw new AppearanceImportException(AppearanceImportFailure.Damaged, $"the mcdf file header exceed the length limit");

        JsonObject header;
        try {
            header = JsonNode.Parse(reader.ReadBytes(headerLength)) as JsonObject
                ?? throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the mcdf file header does not contain a json object");
        } catch (JsonException ex) {
            throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the mcdf file header is not readable json", ex);
        }

        var glmExport = header["GlamourerData"].GetStringOrNull();
        if (string.IsNullOrEmpty(glmExport))
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the mcdf file holds no appearance");

        return GlmExportParser.ReadGlmExport(glmExport);
    }
}
