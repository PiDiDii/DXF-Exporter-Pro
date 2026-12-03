using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using ClosedXML.Excel;
using System.Globalization;

var valid = new[]
{
    "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
    "0", "SECTION", "2", "ENTITIES",
    "0", "LINE", "8", "0", "10", "0", "20", "0", "11", "1", "21", "1",
    "0", "ENDSEC", "0", "EOF"
};
Require(DxfProcessor.ValidateDxfLines(valid), "A structurally valid DXF was rejected.");

var oddLineCount = valid.Concat(new[] { "trailing" }).ToArray();
Require(!DxfProcessor.ValidateDxfLines(oddLineCount), "An unpaired group value was accepted.");

var invalidGroupCode = valid.ToArray();
invalidGroupCode[0] = "not-a-code";
Require(!DxfProcessor.ValidateDxfLines(invalidGroupCode), "A nonnumeric group code was accepted.");

var emptyEntities = new[]
{
    "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
    "0", "SECTION", "2", "ENTITIES", "0", "ENDSEC", "0", "EOF"
};
Require(!DxfProcessor.ValidateDxfLines(emptyEntities), "An empty ENTITIES section was accepted.");
Require(FileNameBuilder.BuildFileName("T2", 3, "SS400", "PN-42") == "T2_Q3_SS400_PN-42.dxf",
    "The standard DXF filename must use the Part Number.");

var layerSettings = new ExportSettings();
layerSettings.LayerSettings["IV_BEND_UP"] = "True";
layerSettings.LayerSettings["IV_BEND_DOWN"] = "True";
var fallbackOptions = DxfLayerOptionsBuilder.Build(layerSettings);
Require(fallbackOptions.Contains("AcadVersion=R12", StringComparison.Ordinal), "R12 was not selected.");
Require(fallbackOptions.Contains("BendUpLayer=IV_BEND_UP", StringComparison.Ordinal), "The selected bend-up layer was not mapped.");
Require(fallbackOptions.Contains("BendDownLayer=IV_BEND_DOWN", StringComparison.Ordinal), "The selected bend-down layer was not mapped.");
Require(fallbackOptions.Contains("InvisibleLayers=IV_TOOL_CENTER;IV_Tool_center;IV_ARC_CENTERS;IV_TANGENT;IV_FEATURE_PROFILES;IV_UNCONSUMED_SKETCHES;IV_ROLL_TANGENT;IV_ROLL;IV_MARK_SURFACE", StringComparison.Ordinal),
    "The fallback options do not hide every unchecked layer.");
Require(!fallbackOptions.Contains("LineType=", StringComparison.Ordinal), "DXF options must omit unsupported line-type settings.");
var surfaceLayerEnabled = new ExportSettings();
surfaceLayerEnabled.LayerSettings["IV_MARK_SURFACE"] = "True";
Require(!DxfLayerOptionsBuilder.Build(surfaceLayerEnabled).Contains("IV_MARK_SURFACE", StringComparison.Ordinal),
    "An enabled surface-mark layer was incorrectly added to InvisibleLayers.");
var toolCenterEnabled = new ExportSettings();
toolCenterEnabled.LayerSettings["IV_TOOL_CENTER"] = "True";
var visibleToolCenterOptions = DxfLayerOptionsBuilder.Build(toolCenterEnabled);
Require(!visibleToolCenterOptions.Contains("InvisibleLayers=IV_TOOL_CENTER", StringComparison.Ordinal)
    && !visibleToolCenterOptions.Contains("IV_Tool_center", StringComparison.Ordinal),
    "An enabled tool-center layer was incorrectly hidden.");
Require(AciColorPalette.GetPreviewColor(1) == System.Drawing.Color.FromArgb(255, 0, 0)
    && AciColorPalette.GetPreviewColor(2) == System.Drawing.Color.FromArgb(255, 255, 0)
    && AciColorPalette.GetPreviewColor(3) == System.Drawing.Color.FromArgb(0, 255, 0)
    && AciColorPalette.GetPreviewColor(7) == System.Drawing.Color.White,
    "The ACI color palette primary swatches are incorrect.");
Require(Enumerable.Range(1, 255).All(colorIndex =>
        AciColorPalette.GetPreviewColor(colorIndex).A == 255),
    "One or more ACI palette indices did not produce an opaque color swatch.");
try
{
    AciColorPalette.GetPreviewColor(256);
    throw new InvalidOperationException("ACI palette indices above 255 should be rejected.");
}
catch (ArgumentOutOfRangeException)
{
}
Require(BomDimensionFormatter.Format(239.47, 105, "T1.5") == "239,47 x 105 x 1,5",
    "BOM dimensions must include thickness, omit units, and use decimal commas.");
Require(BomDimensionFormatter.Format(239, 105, "T_Khong_Xac_Dinh") == "239 x 105 x Chưa xác định",
    "An unknown sheet-metal thickness should be explicit in BOM dimensions.");
Require(BomDimensionFormatter.Format(null, 105, "T1.5") == string.Empty,
    "BOM dimensions should be blank when the flat-pattern size is unavailable.");
var vietnameseCulture = CultureInfo.GetCultureInfo("vi-VN");
Require(UiNumberParser.ParseDecimal("2,5", vietnameseCulture) == 2.5M,
    "Localized decimal-comma input was not accepted.");
Require(UiNumberParser.ParseDecimal("2.5", vietnameseCulture) == 2.5M,
    "Invariant decimal-point input was not accepted under vi-VN.");
var callerSettings = new ExportSettings { OutputRoot = "original" };
callerSettings.LayerSettings["IV_TOOL_CENTER"] = "False";
callerSettings.LayerColorSettings["IV_MARK_SURFACE"] = "3";
callerSettings.MergeDxfFiles = true;
callerSettings.DxfMergeSpacing = 300;
callerSettings.DxfMergeOrientation = "Kết hợp ngang + dọc";
callerSettings.DxfMergeSheetsPerRow = 2;
callerSettings.CenterQuantityPartNumber = true;
callerSettings.DeleteIndividualDxfAfterMerge = true;
var workingSettings = new ExportSettings();
ExportSettingsSnapshot.From(callerSettings).Apply(workingSettings);
workingSettings.OutputRoot = "draft";
workingSettings.LayerSettings["IV_TOOL_CENTER"] = "True";
workingSettings.LayerColorSettings["IV_MARK_SURFACE"] = "5";
Require(callerSettings.OutputRoot == "original" && callerSettings.LayerSettings["IV_TOOL_CENTER"] == "False",
    "Editing an ExportSettings working copy changed the caller's settings.");
Require(callerSettings.LayerColorSettings["IV_MARK_SURFACE"] == "3"
    && workingSettings.LayerColorSettings["IV_MARK_SURFACE"] == "5",
    "Editing an ExportSettings working copy changed the caller's layer colors.");
Require(workingSettings.MergeDxfFiles && workingSettings.DxfMergeSpacing == 300
    && workingSettings.DxfMergeOrientation == "Kết hợp ngang + dọc"
    && workingSettings.DxfMergeSheetsPerRow == 2,
    "DXF merge settings were not copied through ExportSettingsSnapshot.");
Require(callerSettings.CenterQuantityPartNumber && workingSettings.CenterQuantityPartNumber,
    "The center quantity/Part Number setting was not copied through ExportSettingsSnapshot.");
Require(callerSettings.DeleteIndividualDxfAfterMerge && workingSettings.DeleteIndividualDxfAfterMerge,
    "The delete-individual-DXF setting was not copied through ExportSettingsSnapshot.");
var mergeSortItems = DxfMergeLayout.SortItems(new[]
{
    new ExportItem("zam-thin.ipt", "zam-thin", "ZAM", "T1.2", 1),
    new ExportItem("ss400-thick.ipt", "ss400-thick", "SS400", "T2", 1),
    new ExportItem("ss400-thin-high.ipt", "ss400-thin-high", "SS400", "T1.2", 5),
    new ExportItem("ss400-thin-low.ipt", "ss400-thin-low", "SS400", "T1.2", 2),
    new ExportItem("ss400-mid.ipt", "ss400-mid", "SS400", "T1.5", 1)
});
Require(mergeSortItems.Select(item => item.DocumentPath).SequenceEqual(new[]
    {
        "ss400-thin-low.ipt", "ss400-thin-high.ipt", "ss400-mid.ipt", "ss400-thick.ipt", "zam-thin.ipt"
    }),
    "Merged DXF items were not sorted by material, numeric thickness, then ascending quantity.");
Require(DxfMergeLayout.CreateCenterLabel(mergeSortItems[0]) == "ss400-thin-low - 02",
    "The center label must contain Part Number and quantity without SO LUONG/PART NUMBER prefixes.");
Require(DxfMergeLayout.CreatePartNumberLabel(new ExportItem(
        "apf.ipt", "APF detail", "ZAM", "T1.4", 1, PartNumber: "APF 5.1 T14")) == "APF 5.1 T14",
    "The separate Part Number label must contain only the Part Number without a title.");
Require(!new ExportSettings { MergeDxfFiles = true, DeleteIndividualDxfAfterMerge = true }.ShouldWriteIndividualDxf
    && new ExportSettings { MergeDxfFiles = true, DeleteIndividualDxfAfterMerge = false }.ShouldWriteIndividualDxf
    && new ExportSettings { MergeDxfFiles = false, DeleteIndividualDxfAfterMerge = true }.ShouldWriteIndividualDxf,
    "Individual DXF output must be suppressed only when merging and delete-after-merge are both enabled.");
Require(DxfProcessor.RowLabelGutterWidth == 700
    && DxfProcessor.RowLabelTextHeight == 35
    && DxfProcessor.RowLabelLineGap == 100,
    "Combined row labels must use a 700 gutter, height 35, and 100 line gap.");
Require(DxfMergeLayout.CreateMergedOutputName(@"C:\Assemblies\LV3.1.iam") == "LV3.1 - Merged_DXF.dxf",
    "Merged DXF filename must use the Assembly stem and Merged_DXF suffix.");
Require(DxfProcessor.CalculateCenterTextHeight(1000, 500, "LV50_117 - 12") <= DxfProcessor.CenterLabelMaxHeight
    && DxfProcessor.CenterLabelMaxHeight == 17.5,
    "Center text should be capped at half of the former 35 height.");
var smallCenterHeight = DxfProcessor.CalculateCenterTextHeight(100, 50, "LV50_117 - 12");
var largeCenterHeight = DxfProcessor.CalculateCenterTextHeight(1000, 500, "LV50_117 - 12");
Require(smallCenterHeight < largeCenterHeight,
    "Center text height must decrease for smaller parts.");
var ss400ThinGroup = DxfMergeLayout.CreateLayoutGroupKey(mergeSortItems[0]);
var ss400MidGroup = DxfMergeLayout.CreateLayoutGroupKey(mergeSortItems[2]);
var zamThinGroup = DxfMergeLayout.CreateLayoutGroupKey(mergeSortItems[4]);
Require(ss400ThinGroup != ss400MidGroup && ss400MidGroup != zamThinGroup,
    "Different thicknesses or materials were assigned to the same combined-layout row group.");
Require(DxfMergeLayout.CreateRowLabel(mergeSortItems[0]) == "DO DAY: 1.2\nVAT LIEU: SS400",
    "The material row label did not include the expected thickness and material.");
var previousCulture = CultureInfo.CurrentCulture;
try
{
    CultureInfo.CurrentCulture = vietnameseCulture;
    Require(BomDimensionFormatter.FormatThicknessDisplay("T1.5") == "1,5",
        "Preview thickness formatting did not use the shared culture-aware formatter.");
}
finally
{
    CultureInfo.CurrentCulture = previousCulture;
}
BomTemplateWriter.ValidateCellAddress("XFD1048576");
try
{
    BomTemplateWriter.ValidateCellAddress("XFE1");
    throw new InvalidOperationException("Cell addresses beyond XFD must be rejected.");
}
catch (ArgumentOutOfRangeException)
{
}

var tempDirectory = Path.Combine(Path.GetTempPath(), "DxfProcessorValidation-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempDirectory);
try
{
    var settingsRoundTripStore = new ExportSettingsStore(Path.Combine(tempDirectory, "export-settings.json"));
    settingsRoundTripStore.Save(callerSettings);
    var savedSettings = settingsRoundTripStore.Load();
    Require(savedSettings.LayerColorSettings.TryGetValue("IV_MARK_SURFACE", out var savedColor)
        && savedColor == "3",
        "A selected layer color was not persisted in the export settings.");

    var input = Path.Combine(tempDirectory, "input.dxf");
    var output = Path.Combine(tempDirectory, "output.dxf");
    File.WriteAllLines(input, valid, DxfProcessor.DxfEncoding());
    File.WriteAllText(output, "previous output");

    var mergeBounds = new[]
    {
        (MinX: 0.0, MinY: 0.0, MaxX: 100.0, MaxY: 50.0),
        (MinX: 10.0, MinY: 20.0, MaxX: 160.0, MaxY: 70.0),
        (MinX: 5.0, MinY: 5.0, MaxX: 55.0, MaxY: 45.0)
    };
    var horizontalOffsets = DxfProcessor.CalculateOffsets(mergeBounds, 300, "Hàng ngang (trái \u2192 phải)", 20);
    Require(horizontalOffsets.Count == 3
        && horizontalOffsets[0].X == 0
        && horizontalOffsets[1].X == 400
        && horizontalOffsets[2].X == 850,
        "Horizontal DXF merge layout offsets are incorrect.");
    var verticalOffsets = DxfProcessor.CalculateOffsets(mergeBounds, 300, "Hàng dọc (dưới \u2192 trên)", 20);
    Require(verticalOffsets.Count == 3
        && verticalOffsets[0].Y == 0
        && verticalOffsets[1].Y == 350
        && verticalOffsets[2].Y == 700,
        "Vertical DXF merge layout offsets are incorrect.");
    var gridOffsets = DxfProcessor.CalculateOffsets(mergeBounds, 300, "Kết hợp ngang + dọc", 2);
    Require(gridOffsets.Count == 3
        && gridOffsets[2].X == 0
        && gridOffsets[2].Y == 350,
        "Combined DXF merge layout offsets are incorrect.");
    var groupedOffsets = DxfProcessor.CalculateOffsets(
        mergeBounds,
        300,
        "Kết hợp ngang + dọc",
        20,
        new[] { ss400ThinGroup, ss400ThinGroup, ss400MidGroup });
    Require(groupedOffsets[0].Y == 0
        && groupedOffsets[1].Y == 0
        && groupedOffsets[2].X == 0
        && groupedOffsets[2].Y == 350,
        "A different material was placed on an existing material row.");
    var labeledOffsets = DxfProcessor.CalculateOffsets(
        mergeBounds,
        300,
        "Kết hợp ngang + dọc",
        20,
        new[] { ss400ThinGroup, ss400ThinGroup, ss400MidGroup },
        120);
    Require(labeledOffsets[0].X == 120
        && labeledOffsets[1].X == 520
        && labeledOffsets[2].X == 120
        && labeledOffsets[2].Y == 350,
        "Row labels did not reserve space before each combined-layout row.");
    var materialOffsets = DxfProcessor.CalculateOffsets(
        mergeBounds,
        300,
        "Kết hợp ngang + dọc",
        20,
        new[] { "SS400\0T1.2", "SS400\0T1.2", "ZAM\0T1.2" });
    Require(materialOffsets[0].Y == 0
        && materialOffsets[1].Y == 0
        && materialOffsets[2].X == 0
        && materialOffsets[2].Y == 350,
        "A new material did not start a new combined-layout row.");
    var continuedGroupOffsets = DxfProcessor.CalculateOffsets(
        mergeBounds,
        300,
        "Kết hợp ngang + dọc",
        2,
        new[] { "Steel", "Steel", "Steel" });
    Require(continuedGroupOffsets[2].X == 0
        && continuedGroupOffsets[2].Y == 350,
        "A material group exceeding the row limit did not continue on a new row.");
    var mergedInputA = Path.Combine(tempDirectory, "merge-a.dxf");
    var mergedInputB = Path.Combine(tempDirectory, "merge-b.dxf");
    var mergedInputC = Path.Combine(tempDirectory, "merge-c.dxf");
    var mergedOutput = Path.Combine(tempDirectory, "merged.dxf");
    File.WriteAllLines(mergedInputA, valid, DxfProcessor.DxfEncoding());
    File.WriteAllLines(mergedInputB, valid, DxfProcessor.DxfEncoding());
    File.WriteAllLines(mergedInputC, valid, DxfProcessor.DxfEncoding());
    new DxfProcessor().Merge(
        new[] { mergedInputA, mergedInputB, mergedInputC },
        mergedOutput,
        300,
        "Kết hợp ngang + dọc",
        20,
        new[] { "Steel", "Steel", "Aluminum" });
    var mergedLines = File.ReadAllLines(mergedOutput, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(mergedLines)
        && DxfProcessor.CountDxfEntities(mergedLines) == 3,
        "Merged DXF output was invalid or did not preserve every input entity.");
    Require(mergedLines.Contains("301"),
        "The merged DXF did not place the next material on its own row.");

    var labeledMergedOutput = Path.Combine(tempDirectory, "merged-with-labels.dxf");
    new DxfProcessor().Merge(
        new[] { mergedInputA, mergedInputB, mergedInputC },
        labeledMergedOutput,
        300,
        "Kết hợp ngang + dọc",
        20,
        new[] { ss400ThinGroup, ss400ThinGroup, ss400MidGroup },
        new[]
        {
            "DO DAY: 1.2\nVAT LIEU: SS400",
            "DO DAY: 1.2\nVAT LIEU: SS400",
            "DO DAY: 1.5\nVAT LIEU: SS400"
        },
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["DXF_INFO"] = "3" },
        new[] { "ss400-thin-low - 02", "ss400-thin-high - 05", "ss400-mid - 01" },
        new[] { "ss400-thin-low", "ss400-thin-high", "ss400-mid" });
    var labeledMergedLines = File.ReadAllLines(labeledMergedOutput, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(labeledMergedLines)
        && DxfProcessor.CountDxfEntities(labeledMergedLines) == 13,
        "The combined DXF did not add row labels, center labels, and separate Part Number labels.");
    Require(labeledMergedLines.Contains("DO DAY: 1.2")
        && labeledMergedLines.Contains("VAT LIEU: SS400")
        && labeledMergedLines.Contains("DO DAY: 1.5")
        && GetLayerProperty(labeledMergedLines, "DXF_INFO", "62") == "3",
        "The row labels or their selected DXF layer color were not preserved.");
    Require(labeledMergedLines.Contains("ss400-thin-low - 02")
        && labeledMergedLines.Contains("ss400-thin-high - 05")
        && labeledMergedLines.Contains("ss400-thin-low")
        && labeledMergedLines.Contains("ss400-thin-high")
        && labeledMergedLines.Contains("ss400-mid")
        && !labeledMergedLines.Contains("SO LUONG:")
        && !labeledMergedLines.Contains("PART NUMBER:")
        && GetLayerProperty(labeledMergedLines, "DXF_INFO", "62") == "3",
        "Center and separate Part Number labels must omit prefixes and preserve the DXF_INFO color.");
    var lowerPartNumber = FindTextEntity(labeledMergedLines, "ss400-thin-low");
    Require(Math.Abs(-double.Parse(lowerPartNumber.Y, CultureInfo.InvariantCulture)
            - double.Parse(lowerPartNumber.Height, CultureInfo.InvariantCulture)
            - DxfProcessor.PartNumberLabelGap) < 0.001
        && DxfProcessor.PartNumberLabelGap == 150,
        "The separate Part Number text must be placed 150 mm below its merged part.");
    Require(GetLayerTableCount(labeledMergedLines) == 1,
        "The new row-label layer was not reflected in the LAYER table count.");

    var layerInputA = Path.Combine(tempDirectory, "layer-merge-a.dxf");
    var layerInputB = Path.Combine(tempDirectory, "layer-merge-b.dxf");
    var layerInputC = Path.Combine(tempDirectory, "layer-merge-c.dxf");
    var layerMergedOutput = Path.Combine(tempDirectory, "layer-merged.dxf");
    File.WriteAllLines(layerInputA, valid, DxfProcessor.DxfEncoding());
    File.WriteAllLines(layerInputB, CreateLayerDxfForEntityLayer("IV_MARK_SURFACE", ("0", 7), ("IV_MARK_SURFACE", 3)), DxfProcessor.DxfEncoding());
    File.WriteAllLines(layerInputC, CreateLayerDxfForEntityLayer("IV_MARK_SURFACE", ("0", 7), ("IV_MARK_SURFACE", 5)), DxfProcessor.DxfEncoding());
    var layerWarnings = new DxfProcessor().Merge(
        new[] { layerInputA, layerInputB, layerInputC },
        layerMergedOutput,
        300,
        "Hàng ngang (trái \u2192 phải)",
        20);
    var layerMergedLines = File.ReadAllLines(layerMergedOutput, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(layerMergedLines)
        && DxfProcessor.CountDxfEntities(layerMergedLines) == 3,
        "Layer-table merging produced invalid DXF or lost source entities.");
    Require(GetLayerProperty(layerMergedLines, "IV_MARK_SURFACE", "62") == "3",
        "The IV_MARK_SURFACE layer color from the first source definition was not preserved.");
    Require(GetLayerTableCount(layerMergedLines) == 2,
        "The merged LAYER table count does not match the retained layer records.");
    Require(layerWarnings.Count == 1
        && layerWarnings[0].Contains("IV_MARK_SURFACE", StringComparison.Ordinal),
        "A conflicting layer definition was not reported while the merge continued.");

    var colorInput = Path.Combine(tempDirectory, "color-input.dxf");
    var colorOutput = Path.Combine(tempDirectory, "color-output.dxf");
    File.WriteAllLines(colorInput, CreateLayerDxfForEntityLayer("0", ("0", 7), ("IV_MARK_SURFACE", -7)), DxfProcessor.DxfEncoding());
    var colorOptions = new DxfProcessOptions("", "Giữ nguyên đường dài", 10, 3, 3, 3, false, "Căn giữa", 10, 15, -250) with
    {
        LayerColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["IV_MARK_SURFACE"] = "5" }
    };
    new DxfProcessor().Process(colorInput, colorOutput, colorOptions);
    var colorLines = File.ReadAllLines(colorOutput, DxfProcessor.DxfEncoding());
    Require(GetLayerProperty(colorLines, "IV_MARK_SURFACE", "62") == "-5",
        "Applying a selected ACI color did not preserve the layer's off state.");
    try
    {
        DxfProcessor.ApplyLayerColors(colorLines.ToList(), new Dictionary<string, string> { ["IV_MARK_SURFACE"] = "256" });
        throw new InvalidOperationException("An ACI color outside 1-255 should be rejected.");
    }
    catch (InvalidDataException)
    {
    }

    var options = new DxfProcessOptions("", "Giữ nguyên đường dài", 10, 3, 3, 3, false, "Căn giữa", 10, 15, -250);
    var malformedInput = Path.Combine(tempDirectory, "malformed.dxf");
    File.WriteAllLines(malformedInput, oddLineCount, DxfProcessor.DxfEncoding());
    try
    {
        new DxfProcessor().Process(malformedInput, output, options);
        throw new InvalidOperationException("Malformed DXF input should fail post-processing.");
    }
    catch (InvalidDataException)
    {
    }

    Require(File.ReadAllText(output) == "previous output", "A malformed DXF replaced the existing output.");
    new DxfProcessor().Process(input, output, options);
    Require(new DxfProcessor().Validate(output), "Post-processed DXF did not pass validation.");

    var layeredDxf = Path.Combine(tempDirectory, "layered.dxf");
    File.WriteAllLines(layeredDxf, CreateLayeredDxf(), DxfProcessor.DxfEncoding());
    var layerOptions = options with { ExcludedLayers = DxfLayerOptionsBuilder.GetInvisibleLayers(layerSettings) };
    new DxfProcessor().Process(layeredDxf, output, layerOptions);
    var filteredDxf = File.ReadAllLines(output, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(filteredDxf), "Layer filtering produced an invalid DXF.");
    Require(DxfProcessor.CountDxfEntities(filteredDxf) == 1
        && !filteredDxf.Any(line => line.Equals("IV_TOOL_CENTER", StringComparison.OrdinalIgnoreCase)
            || line.Equals("IV_Tool_center", StringComparison.OrdinalIgnoreCase)),
        "Unchecked tool-center geometry or layer records were retained in the output.");
    Require(filteredDxf.Contains("IV_OUTER_PROFILE"),
        "Layer filtering removed an enabled layer.");
    var layerTableCountIndex = Array.FindIndex(filteredDxf, line => line == "70");
    Require(layerTableCountIndex >= 0 && filteredDxf[layerTableCountIndex + 1] == "1",
        "Layer filtering did not update the LAYER table record count.");

    var blockLayeredDxf = Path.Combine(tempDirectory, "block-layered.dxf");
    File.WriteAllLines(blockLayeredDxf, CreateBlockLayeredDxf(), DxfProcessor.DxfEncoding());
    new DxfProcessor().Process(blockLayeredDxf, output, layerOptions);
    var filteredBlockDxf = File.ReadAllLines(output, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(filteredBlockDxf)
        && !filteredBlockDxf.Contains("IV_TOOL_CENTER", StringComparer.OrdinalIgnoreCase)
        && filteredBlockDxf.Contains("IV_OUTER_PROFILE")
        && filteredBlockDxf.Contains("BLOCK")
        && filteredBlockDxf.Contains("ENDBLK")
        && filteredBlockDxf.Count(line => line == "LINE") == 1,
        "Layer filtering did not preserve block structure while removing excluded block geometry.");

    var bendDxf = new List<string>
    {
        "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
        "0", "SECTION", "2", "ENTITIES",
        "0", "LINE", "8", "IV_BEND_UP", "10", "0", "20", "0", "11", "20", "21", "0",
        "0", "LINE", "8", "IV_BEND_UP", "10", "20", "20", "0", "11", "40", "21", "0",
        "0", "ENDSEC", "0", "EOF"
    };
    Require(DxfProcessor.ConvertBendLinesToEndMarks(bendDxf, options) == 1,
        "Contiguous bend lines were not grouped into one bend mark.");
    Require(DxfProcessor.ValidateDxfLines(bendDxf), "Bend-line post-processing produced an invalid DXF.");
    Require(DxfProcessor.CountDxfEntities(bendDxf) == 2, "Bend-line conversion did not produce the expected end marks.");

    var textDxf = CreateDxfWithTables();
    DxfProcessor.AddInfoTextToDxf(textDxf,
        new ExportItem("part.ipt", "Bracket", "SS400", "T2", 3, PartNumber: "PN-42"),
        "Căn giữa", 10, 15, -20);
    Require(DxfProcessor.ValidateDxfLines(textDxf), "TEXT insertion produced an invalid DXF.");
    Require(DxfProcessor.CountDxfEntities(textDxf) == 5, "TEXT insertion did not add exactly four entities.");
    Require(textDxf.Contains("DXF_INFO") && textDxf.Contains("DXF_INFO_STYLE"),
        "TEXT layer/style entries were not added to the DXF tables.");
    Require(textDxf.Any(line => string.Equals(line, "PART NUMBER: PN-42", StringComparison.Ordinal)),
        "DXF info text must use the Part Number instead of the detail name.");

    var retiredIniPath = Path.Combine(tempDirectory, "retired-settings.ini");
    File.WriteAllLines(retiredIniPath, ["OutputRoot=old-output"]);
    var exportSettingsPath = Path.Combine(tempDirectory, "ExportSettings.json");
    var exportSettingsStore = new ExportSettingsStore(exportSettingsPath);
    var exportSettings = exportSettingsStore.Load();
    Require(exportSettings.OutputRoot != "old-output",
        "Settings from the retired INI format must not be imported.");
    exportSettings.AddInfoText = true;
    exportSettings.CenterQuantityPartNumber = true;
    exportSettings.TextAlignment = "Căn trái";
    exportSettings.TextHeight = 12.5;
    exportSettings.TextLineGap = 22;
    exportSettings.TextYOffset = -375;
    exportSettings.ConvFilter = "BRACKET";
    exportSettings.ConvMode = 1;
    exportSettings.ConvWriteLog = false;
    exportSettings.ConvAssignInnerFaceAsASide = false;
    exportSettings.WriteDxfReport = false;
    exportSettings.DxfReportFolder = Path.Combine(tempDirectory, "reports");
    exportSettings.LayerSettings["IV_BEND_UP"] = "True";
    exportSettings.LayerSettings["IV_MARK_SURFACE"] = "True";
    exportSettingsStore.Save(exportSettings);
    var reloadedSettings = exportSettingsStore.Load();
    Require(reloadedSettings.AddInfoText && reloadedSettings.CenterQuantityPartNumber
        && reloadedSettings.TextAlignment == "Căn trái"
        && reloadedSettings.TextHeight == 12.5
        && reloadedSettings.TextLineGap == 22
        && reloadedSettings.TextYOffset == -375
        && reloadedSettings.ConvFilter == "BRACKET" && reloadedSettings.ConvMode == 1
        && !reloadedSettings.ConvWriteLog && !reloadedSettings.ConvAssignInnerFaceAsASide
        && !reloadedSettings.WriteDxfReport
        && reloadedSettings.DxfReportFolder == Path.Combine(tempDirectory, "reports")
        && reloadedSettings.LayerSettings["iv_bend_up"] == "True"
        && reloadedSettings.LayerSettings["iv_mark_surface"] == "True",
        "Application settings were not persisted in the current JSON format.");
    var legacySettingsPath = Path.Combine(tempDirectory, "legacy-ExportSettings.json");
    File.WriteAllText(legacySettingsPath, "{\"ConvFilter\":\"LEGACY\"}");
    var legacySettings = new ExportSettingsStore(legacySettingsPath).Load();
    Require(legacySettings.ConvWriteLog
        && legacySettings.ConvAssignInnerFaceAsASide
        && legacySettings.WriteDxfReport
        && string.IsNullOrEmpty(legacySettings.DxfReportFolder),
        "Existing settings without new toggle options must retain their previous enabled behavior.");

    var templatePath = Path.Combine(tempDirectory, "template.xlsx");
    var outputDirectory = Path.Combine(tempDirectory, "bom-output");
    using (var template = new XLWorkbook())
    {
        var firstSheet = template.Worksheets.Add("Template");
        firstSheet.Cell("A7").Value = "Project placeholder";
        firstSheet.Cell("M8").Value = "Date placeholder";
        firstSheet.Cell("A11").Value = "template STT";
        firstSheet.Cell("D11").Value = "image placeholder";
        firstSheet.Cell("Z11").Value = "untouched";
        template.Worksheets.Add("Other").Cell("A1").Value = "untouched sheet";
        template.SaveAs(templatePath);
    }

    var bomSettings = new BomExportSettings
    {
        TemplatePath = templatePath,
        OutputDirectory = outputDirectory,
        StartRow = 11,
        ProjectNameCell = "A7",
        ExportDateCell = "M8"
    };
    bomSettings.Columns.Add(new BomColumnMapping("Nhà cung cấp", false, "B"));
    foreach (var field in new[] { "Tên file", "Đường dẫn file", "Độ dày" })
        bomSettings.Columns.First(mapping => mapping.Field == field).Enabled = true;
    var bomSettingsPath = Path.Combine(tempDirectory, "saved-bom-settings.json");
    var bomSettingsStore = new BomExportSettingsStore(bomSettingsPath);
    bomSettingsStore.Save(bomSettings);
    var reloadedBomSettings = bomSettingsStore.Load();
    Require(reloadedBomSettings.SchemaVersion == 2
        && reloadedBomSettings.ProjectNameCell == "A7"
        && reloadedBomSettings.ExportDateCell == "M8"
        && reloadedBomSettings.Columns.All(mapping =>
            !mapping.Field.Equals("Nhà cung cấp", StringComparison.OrdinalIgnoreCase)),
        "BOM metadata cells or the updated settings schema were not persisted.");
    var settingsPath = Path.Combine(tempDirectory, "bom-settings.json");
    File.WriteAllText(settingsPath,
        "{\"TemplatePath\":\"template.xlsx\",\"OutputDirectory\":\"\",\"StartRow\":11,\"Columns\":[{\"Field\":\"Hình ảnh\",\"Enabled\":false,\"Column\":\"D\"}]}");
    var settingsStore = new BomExportSettingsStore(settingsPath);
    var migratedSettings = settingsStore.Load();
    Require(migratedSettings.Columns.First(mapping => mapping.Field == "Hình ảnh").Enabled,
        "An existing BOM configuration was not migrated to enable image export.");
    settingsStore.Save(migratedSettings);
    migratedSettings.Columns.First(mapping => mapping.Field == "Hình ảnh").Enabled = false;
    settingsStore.Save(migratedSettings);
    Require(!settingsStore.Load().Columns.First(mapping => mapping.Field == "Hình ảnh").Enabled,
        "A user's choice to disable image export was not preserved.");

    var bomOutput = BomTemplateWriter.Write(
        bomSettings,
        [new BomTemplateRow(
            1,
            "PN-42",
            BomDimensionFormatter.Format(100, 50, "T2.5"),
            "SS400",
            3,
            CreateTestImage(),
            "Bracket.ipt",
            @"C:\parts\Bracket.ipt",
            "2,5")],
        "LV2.0",
        new DateTime(2026, 11, 13));
    Require(File.Exists(bomOutput), "BOM template output was not created.");
    using (var result = new XLWorkbook(bomOutput))
    {
        var firstSheet = result.Worksheet(1);
        Require(firstSheet.Cell("A7").GetString() == "LV2.0", "Project metadata was not written to its configured cell.");
        Require(firstSheet.Cell("M8").GetString() == "13/11/2026", "Date metadata was not formatted or written to its configured cell.");
        Require(firstSheet.Cell("A11").GetValue<int>() == 1, "Sequence number was not written.");
        Require(firstSheet.Cell("C11").GetString() == "PN-42", "Part Number was not written to the BOM detail column.");
        Require(firstSheet.Cell("D11").GetString() == "image placeholder", "Image placeholder should remain untouched.");
        Require(firstSheet.Cell("E11").GetString() == "100 x 50 x 2,5",
            "The formatted dimensions were not written to the configured column.");
        Require(firstSheet.Cell("K11").GetString() == "SS400", "Material was not written to its configured column.");
        Require(firstSheet.Cell("M11").GetValue<int>() == 3, "Quantity was not written.");
        Require(firstSheet.Cell("N11").GetString() == "Bracket.ipt", "The source filename mapping was not written.");
        Require(firstSheet.Cell("O11").GetString() == @"C:\parts\Bracket.ipt", "The source path mapping was not written.");
        Require(firstSheet.Cell("P11").GetString() == "2,5", "The thickness mapping was not written.");
        Require(firstSheet.Pictures.Count == 1, "The BOM image was not embedded in the workbook.");
        Require(firstSheet.Row(11).Height >= 50, "The image row was not enlarged to display the image.");
        Require(firstSheet.Cell("Z11").GetString() == "untouched", "Unmapped template cells should remain untouched.");
        Require(result.Worksheets.Count == 2 && result.Worksheet(2).Cell("A1").GetString() == "untouched sheet",
            "The template's other worksheets should remain untouched.");
    }
    using (var original = new XLWorkbook(templatePath))
        Require(original.Worksheet(1).Cell("A11").GetString() == "template STT"
            && original.Worksheet(1).Cell("A7").GetString() == "Project placeholder",
            "The source template was modified.");

    Require(BomTemplateWriter.ColumnNumber("M") == 13 && BomTemplateWriter.ColumnNumber("AA") == 27,
        "Excel column conversion returned an incorrect index.");
    Require(BomExportSettings.CreateDefaultColumns().All(mapping =>
        !mapping.Field.Equals("Nhà cung cấp", StringComparison.OrdinalIgnoreCase)),
        "The supplier field should not be included in the default BOM mapping.");
    try
    {
        _ = BomTemplateWriter.ColumnNumber("XFE");
        throw new InvalidOperationException("Columns beyond XFD must be rejected.");
    }
    catch (ArgumentOutOfRangeException)
    {
    }
}
finally
{
    Directory.Delete(tempDirectory, recursive: true);
}

Console.WriteLine("DXF structure and BOM template validation checks passed.");

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static (string X, string Y, string Height) FindTextEntity(IReadOnlyList<string> lines, string text)
{
    var inEntities = false;
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        var code = lines[index].Trim();
        var value = lines[index + 1].Trim();
        if (code == "2" && value.Equals("ENTITIES", StringComparison.OrdinalIgnoreCase))
        {
            inEntities = true;
            continue;
        }
        if (!inEntities || code != "0" || !value.Equals("TEXT", StringComparison.OrdinalIgnoreCase))
            continue;

        string? x = null;
        string? y = null;
        string? height = null;
        for (var property = index + 2; property < lines.Count - 1 && lines[property].Trim() != "0"; property += 2)
        {
            var propertyCode = lines[property].Trim();
            if (propertyCode == "10") x = lines[property + 1].Trim();
            else if (propertyCode == "20") y = lines[property + 1].Trim();
            else if (propertyCode == "40") height = lines[property + 1].Trim();
            else if (propertyCode == "1"
                && lines[property + 1].Trim().Equals(text, StringComparison.Ordinal))
                return (x ?? throw new InvalidDataException("TEXT entity is missing X."),
                    y ?? throw new InvalidDataException("TEXT entity is missing Y."),
                    height ?? throw new InvalidDataException("TEXT entity is missing height."));
        }
    }
    throw new InvalidOperationException("Could not find TEXT entity: " + text);
}

static byte[] CreateTestImage()
{
    using var image = new System.Drawing.Bitmap(2, 2);
    using var stream = new MemoryStream();
    image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
    return stream.ToArray();
}

static string[] CreateLayerDxfForEntityLayer(string entityLayer, params (string Name, int Color)[] layers)
{
    var lines = new List<string>
    {
        "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
        "0", "SECTION", "2", "TABLES",
        "0", "TABLE", "2", "LAYER", "70", layers.Length.ToString(CultureInfo.InvariantCulture)
    };
    foreach (var layer in layers)
    {
        lines.AddRange(new[]
        {
            "0", "LAYER", "2", layer.Name, "70", "0",
            "62", layer.Color.ToString(CultureInfo.InvariantCulture), "6", "CONTINUOUS"
        });
    }
    lines.AddRange(new[]
    {
        "0", "ENDTAB", "0", "ENDSEC",
        "0", "SECTION", "2", "ENTITIES",
        "0", "LINE", "8", entityLayer,
        "10", "0", "20", "0", "11", "1", "21", "1",
        "0", "ENDSEC", "0", "EOF"
    });
    return lines.ToArray();
}

static string? GetLayerProperty(IReadOnlyList<string> lines, string layerName, string propertyCode)
{
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        if (lines[index].Trim() != "0"
            || !lines[index + 1].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
            continue;
        var end = index + 2;
        while (end < lines.Count - 1 && lines[end].Trim() != "0")
            end += 2;
        var name = (string?)null;
        string? value = null;
        for (var property = index + 2; property < end; property += 2)
        {
            if (lines[property].Trim() == "2")
                name = lines[property + 1].Trim();
            if (lines[property].Trim() == propertyCode)
                value = lines[property + 1].Trim();
        }
        if (string.Equals(name, layerName, StringComparison.OrdinalIgnoreCase))
            return value;
        index = end - 2;
    }
    return null;
}

static int GetLayerTableCount(IReadOnlyList<string> lines)
{
    for (var index = 0; index < lines.Count - 5; index += 2)
    {
        if (lines[index].Trim() != "0"
            || !lines[index + 1].Trim().Equals("TABLE", StringComparison.OrdinalIgnoreCase)
            || lines[index + 2].Trim() != "2"
            || !lines[index + 3].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
            continue;
        for (var header = index + 4; header < lines.Count - 1; header += 2)
        {
            if (lines[header].Trim() == "0")
                break;
            if (lines[header].Trim() == "70"
                && int.TryParse(lines[header + 1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
                return count;
        }
    }
    return -1;
}

static List<string> CreateDxfWithTables() =>
[
    "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
    "0", "SECTION", "2", "TABLES",
    "0", "TABLE", "2", "LAYER", "70", "0", "0", "ENDTAB",
    "0", "TABLE", "2", "STYLE", "70", "0", "0", "ENDTAB",
    "0", "ENDSEC",
    "0", "SECTION", "2", "ENTITIES",
    "0", "LINE", "8", "0", "10", "0", "20", "0", "11", "100", "21", "50",
    "0", "ENDSEC", "0", "EOF"
];

static List<string> CreateLayeredDxf() =>
[
    "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
    "0", "SECTION", "2", "TABLES",
    "0", "TABLE", "2", "LAYER", "70", "3",
    "0", "LAYER", "2", "IV_OUTER_PROFILE", "70", "0", "62", "7", "6", "CONTINUOUS",
    "0", "LAYER", "2", "IV_TOOL_CENTER", "70", "0", "62", "7", "6", "CONTINUOUS",
    "0", "LAYER", "2", "IV_Tool_center", "70", "0", "62", "7", "6", "CONTINUOUS",
    "0", "ENDTAB", "0", "ENDSEC",
    "0", "SECTION", "2", "ENTITIES",
    "0", "LINE", "8", "IV_OUTER_PROFILE", "10", "0", "20", "0", "11", "100", "21", "50",
    "0", "LINE", "8", "IV_TOOL_CENTER", "10", "1", "20", "1", "11", "2", "21", "2",
    "0", "LINE", "8", "IV_Tool_center", "10", "3", "20", "3", "11", "4", "21", "4",
    "0", "ENDSEC", "0", "EOF"
];

static List<string> CreateBlockLayeredDxf() =>
[
    "0", "SECTION", "2", "HEADER", "0", "ENDSEC",
    "0", "SECTION", "2", "BLOCKS",
    "0", "BLOCK", "8", "0", "2", "SAMPLE", "70", "0", "10", "0", "20", "0", "30", "0",
    "0", "LINE", "8", "IV_TOOL_CENTER", "10", "0", "20", "0", "11", "1", "21", "1",
    "0", "LINE", "8", "IV_OUTER_PROFILE", "10", "2", "20", "2", "11", "3", "21", "3",
    "0", "ENDBLK", "8", "0",
    "0", "ENDSEC",
    "0", "SECTION", "2", "ENTITIES",
    "0", "INSERT", "8", "IV_OUTER_PROFILE", "2", "SAMPLE", "10", "0", "20", "0",
    "0", "ENDSEC", "0", "EOF"
];
