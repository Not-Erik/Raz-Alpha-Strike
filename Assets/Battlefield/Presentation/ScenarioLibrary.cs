using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AlphaStrike.Battlefield
{
    internal sealed class ScenarioLibrary
    {
        internal const int Limit = 4 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new(false, true);
        private readonly string directory;
        private readonly MapLibrary maps;

        internal ScenarioLibrary(string directory, MapLibrary maps)
        { this.directory = Path.GetFullPath(directory); this.maps = maps; }

        internal string[] List() => Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.json").Select(Path.GetFileNameWithoutExtension)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
        internal string Original(string name) => File.Exists(PathFor(name)) ? ReadText(PathFor(name)) : null;
        internal ScenarioFile Load(string name)
        {
            var file = Decode(Original(name) ?? throw new FileNotFoundException("This scenario no longer exists."));
            if (!string.Equals(file.Name, name, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Scenario name and filename differ.");
            return file;
        }

        internal ScenarioFile Save(ScenarioFile draft, string name, string expected, bool fork)
        {
            var file = draft.Copy();
            file.Name = ArmyFile.CheckedSaveName(name);
            if (fork) file.Id = Guid.NewGuid();
            file.Validate(maps);
            Directory.CreateDirectory(directory);
            using var gate = new FileStream(Path.Combine(directory, ".library.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (!string.Equals(Original(name), expected, StringComparison.Ordinal))
                throw new IOException("The saved scenario changed. Review it and confirm again.");
            ArmyLibrary.WriteAtomic(PathFor(name), Bytes(file), expected != null);
            return file;
        }

        internal ScenarioFile Import(string path) => Decode(ReadText(ExchangePath(path)));
        internal void Export(ScenarioFile draft, string path)
        {
            draft.Validate(maps);
            ArmyLibrary.WriteAtomic(ExchangePath(path), Bytes(draft), replacing: false);
        }

        private ScenarioFile Decode(string text)
        {
            using var stream = new StringReader(text.TrimStart('\uFEFF'));
            using var reader = new JsonTextReader(stream) { MaxDepth = 32, DateParseHandling = DateParseHandling.None };
            var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read() || data["version"]?.Type != JTokenType.Integer || (int)data["version"] != 1)
                throw new InvalidDataException("Unsupported scenario format or extra JSON content.");
            var file = data.ToObject<ScenarioFile>(JsonSerializer.Create(ScenarioFile.Format));
            file.Validate(maps);
            return file;
        }

        private static string ReadText(string path)
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length > Limit) throw new InvalidDataException("Scenario files are limited to 4 MiB.");
            using var reader = new StreamReader(input, Utf8, detectEncodingFromByteOrderMarks: false);
            return reader.ReadToEnd();
        }

        private static byte[] Bytes(ScenarioFile file)
        {
            var bytes = Utf8.GetBytes(file.Encode() + "\n");
            if (bytes.Length > Limit) throw new InvalidDataException("Scenario files are limited to 4 MiB.");
            return bytes;
        }

        private string PathFor(string name) => Path.Combine(directory, ArmyFile.CheckedSaveName(name) + ".json");

        private static string ExchangePath(string path)
        {
            path = path?.Trim().Trim('"');
            if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
                !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Enter an absolute path to a .json file.");
            return Path.GetFullPath(path);
        }
    }
}
