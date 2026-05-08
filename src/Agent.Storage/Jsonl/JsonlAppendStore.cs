using System.Text.Json;

namespace Agent.Storage.Jsonl;

public sealed class JsonlAppendStore<T>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false
    };

    private readonly string _path;

    public JsonlAppendStore(string path)
    {
        _path = path;
    }

    public void Append(T record)
    {
        var directory = Path.GetDirectoryName(_path);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var line = JsonSerializer.Serialize(record, SerializerOptions);
        File.AppendAllText(_path, line + Environment.NewLine);
    }

    public IReadOnlyList<T> ReadAll()
    {
        if (!File.Exists(_path))
        {
            return Array.Empty<T>();
        }

        var records = new List<T>();

        foreach (var line in File.ReadLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var record = JsonSerializer.Deserialize<T>(line);

            if (record is not null)
            {
                records.Add(record);
            }
        }

        return records;
    }
}
