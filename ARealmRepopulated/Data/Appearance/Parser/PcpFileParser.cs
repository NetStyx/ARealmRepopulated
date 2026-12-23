using ARealmRepopulated.Core.Json;
using ARealmRepopulated.Data.Appearance.Parser.Glamourer;
using ARealmRepopulated.Infrastructure;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ARealmRepopulated.Data.Appearance.Parser;

/// <summary>
/// A penumbra character package (PCP) is a zip archive with a character.json file containing a Glamourer design.
/// </summary>
[AppearanceParser(Priority = 3, Extension = ".pcp")]
public class PcpFileParser(ArrpItemData itemData) : IAppearanceParser {

    private const string CharacterFile = "character.json";
    private const string CharacterFileFallback = "collection.json";

    public NpcAppearanceData Parse(Stream data, NpcAppearanceData current)
        => GlmDesignReader.Read(ReadDesign(data), current, itemData);

    private static JsonObject ReadDesign(Stream data) {

        ZipArchive archive;
        try {
            archive = new ZipArchive(data, ZipArchiveMode.Read, leaveOpen: true);
        } catch (InvalidDataException ex) {
            throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the file is no zip archive", ex);
        }

        using (archive) {

            // older version seem to use collection.json instead of character.json
            var characterEntry = archive.GetEntry(CharacterFile)
                ?? archive.GetEntry(CharacterFileFallback)
                ?? throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, $"the pcp archive contains neither '{CharacterFile}' nor '{CharacterFileFallback}'");
            if (characterEntry.Length > 64 * 1024 * 1024)
                throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the character file exceed the length limit");

            JsonObject character;
            try {
                using var characterJson = characterEntry.Open();
                character = JsonNode.Parse(characterJson) as JsonObject
                    ?? throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the character file does not contain a json object");
            } catch (JsonException ex) {
                throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the character file is not readable json", ex);
            }

            var designEntry = character["Glamourer"] as JsonObject
                ?? throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "the character file holds no appearance");

            return designEntry["Design"] as JsonObject
                ?? throw new AppearanceImportException(AppearanceImportFailure.Damaged, "the appearance has no design");
        }
    }
}
