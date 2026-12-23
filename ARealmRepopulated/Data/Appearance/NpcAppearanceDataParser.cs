using Dalamud.Plugin.Services;
using System.IO;
using System.Reflection;
using System.Text;

namespace ARealmRepopulated.Data.Appearance;

public class NpcAppearanceDataParser(IServiceProvider serviceProvider, IPluginLog log) {

    private readonly SortedDictionary<int, IAppearanceParser> _parsers = [];

    public void Initialize() {
        var currentAssembly = typeof(NpcAppearanceDataParser).Assembly;
        var parserInterface = typeof(IAppearanceParser);

        log.Debug("Enumerating available appearance parsers");
        var parserTypes = currentAssembly.GetTypes().Where(t => t.IsAssignableTo(parserInterface) && t != parserInterface);
        foreach (var parserType in parserTypes) {
            if (Attribute.GetCustomAttribute(parserType, typeof(AppearanceParserAttribute)) is AppearanceParserAttribute parserAttribute &&
                ActivatorUtilities.CreateInstance(serviceProvider, parserType) is IAppearanceParser parserInstance) {

                log.Debug($"Found {parserInstance.GetType().Name}");
                _parsers.Add(parserAttribute.Priority, parserInstance);
            }
        }
    }

    public AppearanceImportResult TryParseAppearanceFile(string filePath, NpcAppearanceData current) {
        Stream fileData;
        try {
            fileData = File.OpenRead(filePath);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            log.Warning("The file '{File}' could not be opened: {Reason}", [filePath, ex.Message]);
            return AppearanceImportResult.Failed(AppearanceImportFailure.FileNotReadable);
        }

        using (fileData) {
            try {
                var extension = Path.GetExtension(filePath);
                var dedicatedParser = _parsers.Values.FirstOrDefault(p => string.Equals(p.GetType().GetCustomAttribute<AppearanceParserAttribute>()?.Extension, extension, StringComparison.OrdinalIgnoreCase));

                var appearance = dedicatedParser != null
                    ? Parse(fileData, current, dedicatedParser)
                    : Parse(fileData, current);
                return AppearanceImportResult.Imported(appearance);
            } catch (AppearanceImportException ex) {
                log.Warning("The file '{File}' could not be imported: {Reason}", [filePath, ex.Message]);
                return AppearanceImportResult.Failed(ex.Failure);
            }
        }
    }

    public AppearanceImportResult TryParseAppearanceData(string appearance, NpcAppearanceData current) {
        using var data = new MemoryStream(Encoding.UTF8.GetBytes(appearance), writable: false);
        try {
            return AppearanceImportResult.Imported(Parse(data, current));
        } catch (AppearanceImportException ex) {
            log.Warning("The clipboard could not be imported: {Reason}", [ex.Message]);
            return AppearanceImportResult.Failed(ex.Failure);
        }
    }

    private NpcAppearanceData Parse(Stream data, NpcAppearanceData current) {
        foreach (var parser in _parsers.Values) {
            data.Position = 0;
            try {
                return Parse(data, current, parser);
            } catch (AppearanceImportException ex) when (ex.Failure == AppearanceImportFailure.UnknownFormat) {
                continue; // try the next parser
            }
        }

        throw new AppearanceImportException(AppearanceImportFailure.UnknownFormat, "The data stream could not be parsed by any available parser");
    }

    private NpcAppearanceData Parse(Stream data, NpcAppearanceData current, IAppearanceParser parser) {
        try {
            return parser.Parse(data, current);
        } catch (Exception ex) when (ex is not AppearanceImportException) {
            log.Warning(ex, "{Parser} failed to handle data stream", [parser.GetType().Name]);
            throw new AppearanceImportException(AppearanceImportFailure.Damaged, ex.Message, ex);
        }
    }
}

[AttributeUsage(AttributeTargets.Class)]
public class AppearanceParserAttribute : Attribute {
    public string? Extension { get; set; }
    public int Priority { get; set; } = 0;
}

// The formats we import:
// | Format     | App                       | Recognized by                        | Design inside                       |
// |------------|---------------------------|--------------------------------------|-------------------------------------|
// | .chara     | Brio, Anamnesis           | json object with Race                | none, a format of its own           |
// | .pcp       | Penumbra and Glamourer    | zip archive with character.json      | GLM State json, Glamourer.Design    |
// | .mcdf      | Mare Synchronos and forks | LZ4 stream starting with MCDF        | GLM export (State), GlamourerData   |
// | GLM export | Glamourer                 | base64, gzip behind the version byte | gzipped GLM Design or GLM State     |
//
// The Glamourer design json inside them:
// | Design     | App                       | Recognized by                        | Contains                            |
// |------------|---------------------------|--------------------------------------|-------------------------------------|
// | GLM Design | Glamourer/Designs         | has an Identifier                    | a saved design                      |
// | GLM State  | Glamourer/Actors          | has no Identifier                    | the current state of a character    |
//
// Version numbers are not checked. Data is imported when it has the shape the parser reads, so a new version that
// keeps that shape stays importable.
public interface IAppearanceParser {
    NpcAppearanceData Parse(Stream data, NpcAppearanceData current);
}

public enum AppearanceImportFailure {
    UnknownFormat,
    Damaged,
    FileNotReadable,
}

public sealed record AppearanceImportResult {
    public NpcAppearanceData? Appearance { get; private init; }
    public AppearanceImportFailure? Failure { get; private init; }

    public static AppearanceImportResult Imported(NpcAppearanceData appearance) => new() { Appearance = appearance };
    public static AppearanceImportResult Failed(AppearanceImportFailure failure) => new() { Failure = failure };
}

public class AppearanceImportException(AppearanceImportFailure failure, string message, Exception? innerException = null)
    : Exception(message, innerException) {

    public AppearanceImportFailure Failure { get; } = failure;
}
