using System.Text.Json;
using System.Text.Json.Serialization;

namespace InventorDxfExporter.Core;

internal enum BomStageEdit { Add, Remove, Replace, Clear }

// Editing a code or name must not detach assignments, including suppressed parts.
internal sealed record BomStage(string Code, string Name)
{
    [JsonRequired]
    public Guid Id { get; init; } = Guid.NewGuid();
    internal string Key => Id.ToString("N");
    public override string ToString() => $"{Code} – {Name}";
}

/// <summary>One assembly's working copy. Only the command writes it to Inventor.</summary>
internal sealed class BomStages
{
    public const string Unassigned = "Chưa gán";
    private sealed record Snapshot(int Version, BomStage[] Catalog, Dictionary<string, Guid[]> Parts);
    private static readonly JsonSerializerOptions Options = new()
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private readonly string? _directory;
    private readonly Dictionary<string, BomStage[]> _parts = new(StringComparer.OrdinalIgnoreCase);

    private BomStages(string assemblyPath)
    {
        if (!string.IsNullOrWhiteSpace(assemblyPath))
            _directory = Path.GetDirectoryName(Path.GetFullPath(assemblyPath));
    }

    public IReadOnlyList<BomStage> Catalog { get; private set; } = [];

    private string Resolve(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (Path.IsPathRooted(path) && !Path.IsPathFullyQualified(path))
            throw new InvalidDataException("Đường dẫn chi tiết trong phân công không đầy đủ.");
        return _directory is null ? Path.GetFullPath(path) : Path.GetFullPath(path, _directory);
    }

    public IReadOnlyList<BomStage> For(string documentPath) =>
        _parts.GetValueOrDefault(Resolve(documentPath)) ?? [];

    public void SetFor(string documentPath, IEnumerable<BomStage> stages)
    {
        var path = Resolve(documentPath);
        var ids = stages.Select(stage => stage.Id).ToHashSet();
        var selected = Catalog.Where(stage => ids.Contains(stage.Id)).ToArray();
        if (selected.Length != ids.Count)
            throw new ArgumentException("Công đoạn không có trong danh mục.");
        if (selected.Length == 0) _parts.Remove(path);
        else _parts[path] = selected;
    }

    public int AssignmentCount(Guid id) => _parts.Values.Count(list => list.Any(stage => stage.Id == id));

    public void Edit(IReadOnlyList<ExportItem> targets, BomStageEdit mode, IReadOnlyList<BomStage> chosen)
    {
        foreach (var item in targets)
        {
            var existing = For(item.DocumentPath);
            SetFor(item.DocumentPath, mode switch
            {
                BomStageEdit.Add => existing.Concat(chosen),
                BomStageEdit.Remove => existing.Except(chosen),
                BomStageEdit.Replace => chosen,
                BomStageEdit.Clear => [],
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            });
        }
    }

    public void SetCatalog(IEnumerable<BomStage> stages)
    {
        var catalog = stages.Select(stage => stage with { Code = stage.Code.Trim(), Name = stage.Name.Trim() }).ToArray();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Unassigned };
        var ids = new HashSet<Guid>();
        foreach (var stage in catalog)
        {
            if (stage.Id == Guid.Empty || !ids.Add(stage.Id))
                throw new ArgumentException("Định danh công đoạn bị thiếu hoặc trùng.");
            if (stage.Code.Length == 0 || stage.Name.Length == 0 || stage.Code.Any(char.IsControl) || stage.Name.Any(char.IsControl))
                throw new ArgumentException("Nhập đầy đủ mã và tên công đoạn trên một dòng.");
            if (!codes.Add(stage.Code)) throw new ArgumentException($"Mã công đoạn “{stage.Code}” bị trùng.");
            if (!names.Add(stage.Name)) throw new ArgumentException($"Tên công đoạn “{stage.Name}” đã được sử dụng.");
        }

        Catalog = catalog;
        foreach (var path in _parts.Keys.ToArray())
            SetFor(path, _parts[path].Where(stage => ids.Contains(stage.Id)));
    }

    public string Serialize()
    {
        // Saved assemblies can move with their part folders. Another drive, or
        // a new assembly without a directory yet, requires an absolute path.
        var parts = _parts.OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(entry => _directory is null ? entry.Key : Path.GetRelativePath(_directory, entry.Key),
                entry => entry.Value.Select(stage => stage.Id).ToArray(), StringComparer.OrdinalIgnoreCase);
        return JsonSerializer.Serialize(new Snapshot(1, Catalog.ToArray(), parts), Options);
    }

    public static BomStages Parse(string json, string assemblyPath)
    {
        var stages = new BomStages(assemblyPath);
        if (string.IsNullOrEmpty(json)) return stages;
        try
        {
            var data = JsonSerializer.Deserialize<Snapshot>(json, Options);
            if (data is not { Version: 1, Catalog: not null, Parts: not null } ||
                data.Catalog.Any(stage => stage is not { Code: not null, Name: not null }))
                throw new InvalidDataException("Dữ liệu phân công trong cụm lắp ráp bị thiếu hoặc khác phiên bản.");

            stages.SetCatalog(data.Catalog);
            var byId = stages.Catalog.ToDictionary(stage => stage.Id);
            foreach (var (path, ids) in data.Parts)
            {
                if (ids is not { Length: > 0 } || ids.Distinct().Count() != ids.Length || ids.Any(id => !byId.ContainsKey(id))
                    || (stages._directory is null && !Path.IsPathFullyQualified(path))
                    || stages._parts.ContainsKey(stages.Resolve(path)))
                    throw new InvalidDataException("Dữ liệu phân công bị trùng hoặc tham chiếu không hợp lệ.");
                stages.SetFor(path, ids.Select(id => byId[id]));
            }
            return stages;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidDataException("Không đọc được phân công trong cụm lắp ráp. " + ex.Message, ex);
        }
    }
}
