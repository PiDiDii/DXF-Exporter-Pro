using Inventor;
using Tracking = Inventor.PropertiesForDesignTrackingPropertiesEnum;

namespace InventorDxfExporter.Services;

/// <summary>Bound to the root assembly for one BOM dialog on Inventor's STA.</summary>
internal sealed class BomAssemblyService(AssemblyDocument assembly)
{
    private const string DesignTracking = "{32853F0F-3444-11d1-9E93-0060B03C1CA6}";
    private const string SetName = "InventorDxfExporter_Bom";
    private const string AssignmentName = "StageAssignments";
    private string? _lastRead;

    public string OrderName => ReadProperty(Tracking.kProjectDesignTrackingProperties);
    public string StockNumber => ReadProperty(Tracking.kStockNumberDesignTrackingProperties);

    private string ReadProperty(Tracking id) =>
        (string?)assembly.PropertySets[DesignTracking].ItemByPropId[(int)id].Value ?? string.Empty;

    public string ReadAssignments()
    {
        _lastRead = null;
        _lastRead = ReadValue(assembly.AttributeSets, out _);
        return _lastRead;
    }

    private static string ReadValue(AttributeSets sets, out AttributeSet? set)
    {
        set = sets.NameIsUsed[SetName] ? sets[SetName] : null;
        if (set is null || !set.NameIsUsed[AssignmentName]) return string.Empty;
        var attribute = set[AssignmentName];
        if (attribute.ValueType != ValueTypeEnum.kStringType || attribute.Value is not string value
            || string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException("Dữ liệu công đoạn trong cụm lắp ráp không hợp lệ.");
        return value;
    }

    // Only the explicit Apply action may change the assembly. Saving it is a separate user action.
    public void ApplyAssignments(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        if (_lastRead is null)
            throw new InvalidOperationException("Hãy tải danh sách công đoạn trước khi áp dụng.");

        var sets = assembly.AttributeSets;
        var current = ReadValue(sets, out var set);
        if (current != _lastRead)
            throw new InvalidOperationException("Công đoạn trong cụm lắp ráp đã thay đổi. Hãy tải lại trước khi ghi.");
        if (current == json) return;
        if (!assembly.IsModifiable)
            throw new InvalidOperationException("Cụm lắp ráp tổng hiện không cho phép chỉnh sửa công đoạn.");
        // Inventor can allow in-memory edits even when the file itself is read-only.
        var path = assembly.FullFileName;
        if (!string.IsNullOrEmpty(path) && System.IO.File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
            throw new InvalidOperationException("Tệp cụm lắp ráp tổng ở chế độ chỉ đọc. Không thể áp dụng công đoạn.");

        if (current.Length == 0)
        {
            set ??= sets.Add(SetName, false);
            set.Add(AssignmentName, ValueTypeEnum.kStringType, json);
        }
        else
            set![AssignmentName].Value = json;

        if (ReadValue(sets, out _) != json)
            throw new InvalidOperationException("Dữ liệu công đoạn vừa ghi không khớp. Hãy tải lại để kiểm tra.");
        _lastRead = json;
    }
}
