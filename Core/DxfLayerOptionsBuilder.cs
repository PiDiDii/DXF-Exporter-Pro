using System.Text;

namespace InventorDxfExporter.Core;

public static class DxfLayerOptionsBuilder
{
    public static IReadOnlyList<DxfLayerOption> LayerOptions { get; } = Array.AsReadOnly(new DxfLayerOption[]
    {
        new("OuterProfileLayer", "IV_OUTER_PROFILE", "Đường bao ngoài", true),
        new("InteriorProfilesLayer", "IV_INTERIOR_PROFILES", "Đường bao trong / lỗ", true),
        new("BendUpLayer", "IV_BEND_UP", "Đường gấp lên (bend up)", true),
        new("BendDownLayer", "IV_BEND_DOWN", "Đường gấp xuống (bend down)", true),
        new("ToolCenterLayer", "IV_TOOL_CENTER", "Tâm dụng cụ (tool center)", false),
        new("ArcCentersLayer", "IV_ARC_CENTERS", "Tâm cung tròn", false),
        new("TangentLayer", "IV_TANGENT", "Đường tiếp tuyến", false),
        new("FeatureProfilesLayer", "IV_FEATURE_PROFILES", "Đường bao chi tiết đặc trưng", false),
        new("UnconsumedSketchesLayer", "IV_UNCONSUMED_SKETCHES", "Sketch chưa dùng đến", false),
        new("TangentRollLinesLayer", "IV_ROLL_TANGENT", "Tiếp tuyến đường cán", false),
        new("RollLinesLayer", "IV_ROLL", "Đường cán (roll line)", false),
        new(null, "IV_MARK_SURFACE", "Đánh dấu bề mặt", false),
        new(null, "DXF_INFO", "Nhãn vật tư và MTEXT thông tin", true),
        new(null, "TEXT_MARK", "Nhãn Part Number", true)
    });

    public static string Build(ExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var options = new StringBuilder("FLAT PATTERN DXF?AcadVersion=2010");
        foreach (var layer in LayerOptions)
        {
            if (layer.OptionKey is not null)
                options.Append('&').Append(layer.OptionKey).Append('=').Append(GetOutputName(settings, layer.Name));
        }

        var hiddenLayers = GetInvisibleLayers(settings);
        if (hiddenLayers.Count > 0)
            options.Append("&InvisibleLayers=").Append(string.Join(";", hiddenLayers));
        options.Append("&RebaseGeometry=True");
        return options.ToString();
    }

    public static IReadOnlyList<string> GetInvisibleLayers(ExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var hiddenLayers = new List<string>();
        foreach (var group in LayerOptions.GroupBy(layer => GetOutputName(settings, layer.Name), StringComparer.OrdinalIgnoreCase))
        {
            if (group.Any(layer => IsLayerEnabled(settings, layer.Name, layer.DefaultEnabled)))
                continue;

            hiddenLayers.Add(group.Key);
            if (group.Any(layer => layer.Name == "IV_TOOL_CENTER")
                && group.Key.Equals("IV_TOOL_CENTER", StringComparison.OrdinalIgnoreCase))
                hiddenLayers.Add("IV_Tool_center");
        }

        return hiddenLayers;
    }

    public static bool IsLayerEnabled(ExportSettings settings, string name, bool defaultValue)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.LayerSettings.TryGetValue(name, out var value))
            return defaultValue;

        return bool.TryParse(value, out var enabled) && enabled;
    }

    public static int? GetLayerColor(ExportSettings settings, string name)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (name.Equals("TEXT_MARK", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (!settings.LayerColorSettings.TryGetValue(name, out var value))
            return null;
        if (!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var colorIndex)
            || colorIndex is < 1 or > 255)
            throw new InvalidDataException($"Màu ACI của layer '{name}' phải là số nguyên từ 1 đến 255.");
        return colorIndex;
    }

    public static string GetOutputName(ExportSettings settings, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceName);
        return settings.LayerNameSettings.TryGetValue(sourceName, out var configuredName)
            ? ValidateLayerName(configuredName)
            : sourceName;
    }

    public static string ValidateLayerName(string? name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized)
            || normalized.Any(character => char.IsControl(character) || character is '&' or '=' or ';'))
            throw new InvalidDataException("Tên layer không được để trống hoặc chứa ký tự &, =, ; hay ký tự điều khiển.");
        return normalized;
    }

    public static IReadOnlyDictionary<string, string> GetLayerColors(ExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in LayerOptions)
        {
            var color = GetLayerColor(settings, layer.Name);
            if (color is not int colorIndex)
                continue;
            var outputName = GetOutputName(settings, layer.Name);
            if (colors.TryGetValue(outputName, out var existingColor)
                && existingColor != colorIndex.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw new InvalidDataException($"Các layer cùng tên '{outputName}' đang có màu khác nhau.");
            colors[outputName] = colorIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return colors;
    }

    public static string FormatColorChoice(int? colorIndex)
    {
        if (colorIndex is null)
            return "Mặc định";
        if (colorIndex is < 1 or > 255)
            throw new ArgumentOutOfRangeException(nameof(colorIndex), "Màu ACI phải nằm trong khoảng 1 đến 255.");
        var colorName = colorIndex.Value switch
        {
            1 => "Đỏ",
            2 => "Vàng",
            3 => "Xanh lá",
            4 => "Xanh lơ",
            5 => "Xanh dương",
            6 => "Tím",
            7 => "Trắng/Đen",
            8 => "Xám đậm",
            9 => "Xám nhạt",
            _ => "ACI"
        };
        return colorIndex <= 9
            ? $"{colorIndex} - {colorName}"
            : $"{colorIndex} - ACI";
    }
}

public sealed record DxfLayerOption(string? OptionKey, string Name, string Description, bool DefaultEnabled);
