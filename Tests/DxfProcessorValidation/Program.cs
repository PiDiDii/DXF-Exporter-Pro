using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using ClosedXML.Excel;
using System.Globalization;
using System.Text.Json;

HoleMatcherValidation.Run();
BulkPropertyValidation.Run();
DxfSelectionValidation.Run();
BomSelectionValidation.Run();
BomGroupingValidation.Run();
BomWriterValidation.Run();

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
Require(fallbackOptions.Contains("AcadVersion=2010", StringComparison.Ordinal), "The compatible 2010 DXF version was not selected.");
var infoTextSettings = new ExportSettings { InfoTextPosition = DxfInfoPosition.Below };
Require(DxfLayerOptionsBuilder.Build(infoTextSettings).Contains("AcadVersion=2010", StringComparison.Ordinal),
    "MTEXT output must use the compatible 2010 DXF version.");
Require(fallbackOptions.Contains("BendUpLayer=IV_BEND_UP", StringComparison.Ordinal), "The selected bend-up layer was not mapped.");
Require(fallbackOptions.Contains("BendDownLayer=IV_BEND_DOWN", StringComparison.Ordinal), "The selected bend-down layer was not mapped.");
Require(fallbackOptions.Contains("InvisibleLayers=IV_TOOL_CENTER;IV_Tool_center;IV_ARC_CENTERS;IV_TANGENT;IV_FEATURE_PROFILES;IV_UNCONSUMED_SKETCHES;IV_ROLL_TANGENT;IV_ROLL;IV_MARK_SURFACE", StringComparison.Ordinal),
    "The fallback options do not hide every unchecked layer.");
Require(!fallbackOptions.Contains("LineType=", StringComparison.Ordinal), "DXF options must omit unsupported line-type settings.");
Require(!DxfLayerOptionsBuilder.GetInvisibleLayers(layerSettings).Contains("TEXT_MARK", StringComparer.OrdinalIgnoreCase),
    "The Part Number layer should be enabled by default.");
var hiddenPartNumberLayer = new ExportSettings();
hiddenPartNumberLayer.LayerSettings["TEXT_MARK"] = "False";
Require(DxfLayerOptionsBuilder.GetInvisibleLayers(hiddenPartNumberLayer).Contains("TEXT_MARK", StringComparer.OrdinalIgnoreCase),
    "The Part Number layer could not be disabled in layer settings.");
Require(DxfLayerOptionsBuilder.GetLayerColor(new ExportSettings(), "TEXT_MARK") == 1,
    "The Part Number layer must use red ACI color 1.");
var sharedLayerNames = new ExportSettings();
sharedLayerNames.LayerNameSettings["IV_OUTER_PROFILE"] = "SHARED_PROFILE";
sharedLayerNames.LayerNameSettings["IV_INTERIOR_PROFILES"] = "SHARED_PROFILE";
var sharedLayerOptions = DxfLayerOptionsBuilder.Build(sharedLayerNames);
Require(sharedLayerOptions.Contains("OuterProfileLayer=SHARED_PROFILE", StringComparison.Ordinal)
    && sharedLayerOptions.Contains("InteriorProfilesLayer=SHARED_PROFILE", StringComparison.Ordinal),
    "Different source layers must be allowed to target one shared output layer name.");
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
callerSettings.LayerNameSettings["IV_OUTER_PROFILE"] = "PROFILE";
callerSettings.LayerSettings["IV_TOOL_CENTER"] = "False";
callerSettings.LayerColorSettings["IV_MARK_SURFACE"] = "3";
callerSettings.MergeDxfFiles = true;
callerSettings.DxfMergeSpacing = 300;
callerSettings.DxfMergeSpacingY = 180;
callerSettings.DxfMergeOrientation = "Kết hợp ngang + dọc";
callerSettings.DxfMergeSheetsPerRow = 2;
callerSettings.InsertTextMarkAtCenter = true;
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
Require(callerSettings.LayerNameSettings["IV_OUTER_PROFILE"] == "PROFILE"
    && workingSettings.LayerNameSettings["IV_OUTER_PROFILE"] == "PROFILE",
    "Output layer names were not copied through ExportSettingsSnapshot.");
Require(workingSettings.MergeDxfFiles && workingSettings.DxfMergeSpacingX == 300
    && workingSettings.DxfMergeSpacingY == 180
    && workingSettings.DxfMergeOrientation == "Kết hợp ngang + dọc"
    && workingSettings.DxfMergeSheetsPerRow == 2,
    "DXF merge settings were not copied through ExportSettingsSnapshot.");
var legacySpacingSnapshot = JsonSerializer.Deserialize<ExportSettingsSnapshot>("{\"DxfMergeSpacing\":475}")
    ?? throw new InvalidDataException("Legacy merge settings could not be deserialized.");
var migratedSpacingSettings = new ExportSettings();
legacySpacingSnapshot.Apply(migratedSpacingSettings);
Require(migratedSpacingSettings.DxfMergeSpacingX == 475 && migratedSpacingSettings.DxfMergeSpacingY == 475,
    "A legacy single-spacing setting was not migrated to both layout axes.");
var legacyPartNumberSnapshot = JsonSerializer.Deserialize<ExportSettingsSnapshot>("{\"LayerSettings\":{\"DXF_PART_NUMBER\":\"False\"}}")
    ?? throw new InvalidDataException("Legacy Part Number layer settings could not be deserialized.");
var migratedPartNumberSettings = new ExportSettings();
legacyPartNumberSnapshot.Apply(migratedPartNumberSettings);
Require(migratedPartNumberSettings.LayerSettings.TryGetValue("TEXT_MARK", out var migratedPartNumberEnabled)
    && migratedPartNumberEnabled == "False",
    "The legacy DXF_PART_NUMBER layer toggle was not migrated to TEXT_MARK.");
Require(callerSettings.InsertTextMarkAtCenter && workingSettings.InsertTextMarkAtCenter,
    "The center Text_Mark setting was not copied through ExportSettingsSnapshot.");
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
var filteredItems = DxfExportFilter.FilterItems(mergeSortItems, new[] { "ss400" }, new[] { "T1.2" });
Require(filteredItems.Count == 2 && filteredItems.All(item => item.Material == "SS400" && item.Thickness == "T1.2"),
    "The material and thickness filters must be combined and compared case-insensitively.");
var materialThicknessItems = new[]
{
    new ExportItem("zam-3.ipt", "ZAM 3 mm", "ZAM", "T3", 1),
    new ExportItem("ss400-2.ipt", "SS400 2 mm", "SS400", "T2", 1),
    new ExportItem("ss400-1.5.ipt", "SS400 1.5 mm", "SS400", "T1.5", 1)
};
Require(DxfExportFilter.FilterItems(materialThicknessItems, new[] { "SS400" }, new[] { "T3" }).Count == 0
    && DxfExportFilter.FilterItems(materialThicknessItems, new[] { "SS400" }, new[] { "T2" })
        .Single().DetailName == "SS400 2 mm",
    "The detail filter must never show a material/thickness combination that does not exist.");
Require(DxfExportFilter.GetThicknessChoices(
        DxfExportFilter.FilterItems(materialThicknessItems, new[] { "ZAM" }, null))
        .Select(choice => choice.Value).SequenceEqual(new[] { "T3" })
    && DxfExportFilter.GetMaterialChoices(
        DxfExportFilter.FilterItems(materialThicknessItems, null, new[] { "T1.5" }))
        .Select(choice => choice.Value).SequenceEqual(new[] { "SS400" }),
    "Material and thickness filter options must constrain each other to existing combinations.");
Require(DxfExportFilter.FilterItems(mergeSortItems, null, null).Count == mergeSortItems.Count
    && DxfExportFilter.FilterItems(mergeSortItems, Array.Empty<string>(), new[] { "T1.2" }).Count == 0,
    "Unfiltered export must include all items and an empty selection must include none.");
Require(!new ExportSettings { MergeDxfFiles = true, DeleteIndividualDxfAfterMerge = true }.ShouldWriteIndividualDxf
    && new ExportSettings { MergeDxfFiles = true, DeleteIndividualDxfAfterMerge = false }.ShouldWriteIndividualDxf
    && new ExportSettings { MergeDxfFiles = false, DeleteIndividualDxfAfterMerge = true }.ShouldWriteIndividualDxf,
    "Individual DXF output must be suppressed only when merging and delete-after-merge are both enabled.");
Require(DxfProcessor.RowLabelGutterWidth == 700
    && DxfProcessor.RowLabelTextHeight == 35
    && DxfProcessor.RowLabelLineGap == 100,
    "Combined row labels must use a 700 gutter, height 35, and 100 line gap.");
Require(DxfMergeLayout.CreateMergedOutputName(@"C:\Assemblies\LV3.1.iam", new[]
    {
        new ExportItem("a.ipt", "A", "SS400", "T1.5", 1),
        new ExportItem("b.ipt", "B", "SS400", "T1.5", 2)
    }) == "LV3.1_SS400_T1.5_Merged.dxf",
    "Merged DXF filename must include the Assembly stem, material, thickness, and Merged suffix.");
Require(DxfMergeLayout.CreateMergedOutputName(@"C:\Assemblies\LV3.1.iam", new[]
    {
        new ExportItem("a.ipt", "A", "SS400", "T1.5", 1),
        new ExportItem("b.ipt", "B", "ZAM", "T2", 2)
    }) == "LV3.1_Mixed_Mixed_Merged.dxf",
    "Merged DXF filename must identify varying materials and thicknesses without mislabeling the combined output.");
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
    Require(savedSettings.LayerNameSettings.TryGetValue("IV_OUTER_PROFILE", out var savedLayerName)
        && savedLayerName == "PROFILE",
        "A custom output layer name was not persisted in the export settings.");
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
    var independentSpacingOffsets = DxfProcessor.CalculateOffsets(
        mergeBounds,
        100,
        250,
        "Kết hợp ngang + dọc",
        2,
        new[] { "Steel", "Steel", "Aluminum" });
    Require(independentSpacingOffsets[1].X == 200
        && independentSpacingOffsets[2].X == 0
        && independentSpacingOffsets[2].Y == 300,
        "Independent X/Y spacing was not applied to horizontal placement and row separation.");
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
    var mergedEntityHandles = GetEntityHandles(mergedLines);
    Require(mergedEntityHandles.Count == DxfProcessor.CountDxfEntities(mergedLines)
        && mergedEntityHandles.Distinct(StringComparer.OrdinalIgnoreCase).Count() == mergedEntityHandles.Count
        && GetDxfHandleValues(mergedLines).Distinct(StringComparer.OrdinalIgnoreCase).Count() == GetDxfHandleValues(mergedLines).Count
        && ParseHexHandle(GetHeaderVariableValue(mergedLines, "$HANDSEED")) > GetDxfHandleValues(mergedLines)
            .Select(ParseHexHandle).DefaultIfEmpty(0UL).Max(),
        "Merged entities and table records must have unique handles and a valid $HANDSEED.");

    var handledDxfA = Path.Combine(tempDirectory, "handled-merge-a.dxf");
    var handledDxfB = Path.Combine(tempDirectory, "handled-merge-b.dxf");
    var handledMergeOutput = Path.Combine(tempDirectory, "handled-merge-output.dxf");
    File.WriteAllLines(handledDxfA, CreateHandledDxf("20", "10", "60"), DxfProcessor.DxfEncoding());
    File.WriteAllLines(handledDxfB, CreateHandledDxf("20", "11", "60"), DxfProcessor.DxfEncoding());
    var handleMergeWarnings = new DxfProcessor().Merge(
        new[] { handledDxfA, handledDxfB }, handledMergeOutput, 300,
        "Hàng ngang (trái \u2192 phải)", 20);
    var handledMergeLines = File.ReadAllLines(handledMergeOutput, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(handledMergeLines)
        && handleMergeWarnings.Count == 0
        && GetEntityHandles(handledMergeLines).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2
        && GetDxfHandleValues(handledMergeLines).Distinct(StringComparer.OrdinalIgnoreCase).Count() == GetDxfHandleValues(handledMergeLines).Count
        && ParseHexHandle(GetHeaderVariableValue(handledMergeLines, "$HANDSEED")) > GetDxfHandleValues(handledMergeLines)
            .Select(ParseHexHandle).DefaultIfEmpty(0UL).Max()
        && GetEntityOwnerHandles(handledMergeLines).All(handle => handle == "70")
        && GetTableRecordProperty(handledMergeLines, "STYLE", "Standard", "5") == "55"
        && GetGroupCodeValues(handledMergeLines, "340").Contains("55"),
        "Merging source files must remap copied IDs while preserving existing symbol-table handles and their references.");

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
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DXF_INFO"] = "3",
            ["TEXT_MARK"] = "1"
        },
        new[] { "ss400-thin-low - 02", "ss400-thin-high - 05", "ss400-mid - 01" },
        new[] { "ss400-thin-low", "ss400-thin-high", "ss400-mid" });
    var labeledMergedLines = File.ReadAllLines(labeledMergedOutput, DxfProcessor.DxfEncoding());
    Require(DxfProcessor.ValidateDxfLines(labeledMergedLines)
        && DxfProcessor.CountDxfEntities(labeledMergedLines) == 13
        && GetEntityHandles(labeledMergedLines).Count == 13
        && GetEntityHandles(labeledMergedLines).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 13,
        "The combined DXF did not add row labels, center labels, and separate Part Number labels with unique handles.");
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
        && GetLayerProperty(labeledMergedLines, "DXF_INFO", "62") == "3"
        && GetLayerProperty(labeledMergedLines, "TEXT_MARK", "62") == "1",
        "Center labels and Part Number labels must use their separate configured layers and colors.");
    var lowerPartNumber = FindTextEntity(labeledMergedLines, "ss400-thin-low");
    Require(Math.Abs(-double.Parse(lowerPartNumber.Y, CultureInfo.InvariantCulture)
            - double.Parse(lowerPartNumber.Height, CultureInfo.InvariantCulture)
            - DxfProcessor.PartNumberLabelGap) < 0.001
        && DxfProcessor.PartNumberLabelGap == 300
        && lowerPartNumber.Layer == "TEXT_MARK",
        "The separate Part Number text must use its dedicated layer and sit 300 mm below its merged part.");
    Require(GetLayerTableCount(labeledMergedLines) == 2,
        "The row-label and Part Number layers were not reflected in the LAYER table count.");
    var mergedHandleValues = GetDxfHandleValues(labeledMergedLines);
    var mergedTablesComplete = AreTableRecordsComplete(labeledMergedLines);
    Require(mergedTablesComplete
        && mergedHandleValues.Distinct(StringComparer.OrdinalIgnoreCase).Count() == mergedHandleValues.Count,
        $"Merged tables must have consistent counts and unique handles. Complete={mergedTablesComplete}; "
        + $"layers={string.Join(',', GetTableRecordNames(labeledMergedLines, "LAYER"))}/{GetLayerTableCount(labeledMergedLines)}; "
        + $"styles={string.Join(',', GetTableRecordNames(labeledMergedLines, "STYLE"))}/{GetTableRecordCount(labeledMergedLines, "STYLE")}; "
        + $"handles={mergedHandleValues.Count}/{mergedHandleValues.Distinct(StringComparer.OrdinalIgnoreCase).Count()}.");

    var existingTextMarkInput = Path.Combine(tempDirectory, "existing-text-mark.dxf");
    var existingTextMarkOutput = Path.Combine(tempDirectory, "existing-text-mark-merged.dxf");
    File.WriteAllLines(existingTextMarkInput,
        CreateLayerDxfForEntityLayer("TEXT_MARK", ("0", 7), ("TEXT_MARK", 7)), DxfProcessor.DxfEncoding());
    new DxfProcessor().Merge(
        new[] { existingTextMarkInput }, existingTextMarkOutput, 0,
        "Hàng ngang (trái \u2192 phải)", 1, partNumberLabels: new[] { "PN-RED" });
    var existingTextMarkLines = File.ReadAllLines(existingTextMarkOutput, DxfProcessor.DxfEncoding());
    Require(GetLayerProperty(existingTextMarkLines, "TEXT_MARK", "62") == "1"
        && FindTextEntity(existingTextMarkLines, "PN-RED").Layer == "TEXT_MARK",
        "An existing TEXT_MARK layer must be reset to red and contain the separate Part Number label.");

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
        && layerWarnings[0].Contains("IV_MARK_SURFACE", StringComparison.Ordinal)
        && !layerWarnings[0].Contains("layer-merge-", StringComparison.Ordinal),
        "Conflicting layer definitions must be reported once in a concise summary.");

    var colorInput = Path.Combine(tempDirectory, "color-input.dxf");
    var colorOutput = Path.Combine(tempDirectory, "color-output.dxf");
    File.WriteAllLines(colorInput, CreateLayerDxfForEntityLayer("0", ("0", 7), ("IV_MARK_SURFACE", -7)), DxfProcessor.DxfEncoding());
    var options = new DxfProcessOptions("", "Giữ nguyên đường dài", 10, 3, 3, 3,
        DxfInfoPosition.Hidden, "Căn giữa", 10, -250);
    var colorOptions = options with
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

    ValidateInfoPositions(tempDirectory, options);
    var textDxf = CreateDxfWithTables();
    DxfProcessor.AddInfoTextToDxf(textDxf,
        new ExportItem("part.ipt", "Bracket", "SS400", "T2", 3, PartNumber: "PN-42"),
        "Căn giữa", 10, -20);
    Require(DxfProcessor.ValidateDxfLines(textDxf), "MTEXT insertion produced an invalid DXF.");
    Require(DxfProcessor.CountDxfEntities(textDxf) == 2, "The information block was not inserted as one MTEXT entity.");
    Require(textDxf.Contains("DXF_INFO") && textDxf.Contains("DXF_INFO_STYLE"),
        "MTEXT layer/style entries were not added to the DXF tables.");
    Require(FindEntityProperty(textDxf, "MTEXT", "1") == "DO DAY: 2\\PSO LUONG: 3\\PVAT LIEU: SS400\\PPART NUMBER: PN-42",
        "The default information block must include Part Number even with the red mark disabled.");
    Require(GetEntityPropertyValues(textDxf, "MTEXT", "100")
            .SequenceEqual(new[] { "AcDbEntity", "AcDbMText" })
        && GetEntityHandles(textDxf).Count == DxfProcessor.CountDxfEntities(textDxf)
        && GetDxfHandleValues(textDxf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == GetDxfHandleValues(textDxf).Count
        && ParseHexHandle(GetHeaderVariableValue(textDxf, "$HANDSEED")) > GetDxfHandleValues(textDxf)
            .Select(ParseHexHandle).DefaultIfEmpty(0UL).Max(),
        "Generated MTEXT must include its DXF subclass markers, a unique handle, and an updated $HANDSEED.");
    var customTextDxf = CreateDxfWithTables();
    AddDuplicateTextStyleRecords(customTextDxf, "Text_Mark_CNC");
    DxfProcessor.AddInfoTextToDxf(customTextDxf,
        new ExportItem("part.ipt", "Bracket", "SS400", "T2", 3, PartNumber: "PN-42"),
        "Căn giữa", 12.5, -20, "CUSTOM_INFO", "TEXT_MARK", addCenterTextMark: true);
    Require(FindEntityProperty(customTextDxf, "MTEXT", "7") == "DXF_INFO_STYLE"
        && FindEntityProperty(customTextDxf, "MTEXT", "8") == "CUSTOM_INFO"
        && FindEntityProperty(customTextDxf, "MTEXT", "1") == "DO DAY: 2\\PSO LUONG: 3\\PVAT LIEU: SS400\\PPART NUMBER: PN-42"
        && FindEntityProperty(customTextDxf, "MTEXT", "41") == "250"
        && FindEntityProperty(customTextDxf, "MTEXT", "73") == "2"
        && FindEntityProperty(customTextDxf, "MTEXT", "44") == "1.2"
        && FindTextEntity(customTextDxf, "PN-42").Layer == "TEXT_MARK"
        && FindTextEntity(customTextDxf, "PN-42").Style == "Text_Mark_CNC"
        && GetLayerProperty(customTextDxf, "TEXT_MARK", "62") == "1"
        && customTextDxf.Contains("Text_Mark_CNC")
        && GetEntityPropertyValues(customTextDxf, "MTEXT", "100")
            .SequenceEqual(new[] { "AcDbEntity", "AcDbMText" })
        && GetEntityPropertyValues(customTextDxf, "TEXT", "100")
            .SequenceEqual(new[] { "AcDbEntity", "AcDbText", "AcDbText" })
        && GetEntityHandles(customTextDxf).Count == DxfProcessor.CountDxfEntities(customTextDxf)
        && GetDxfHandleValues(customTextDxf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == GetDxfHandleValues(customTextDxf).Count
        && GetTableRecordNames(customTextDxf, "STYLE").Count == 2
        && GetTableRecordNames(customTextDxf, "STYLE").Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2
        && GetTableRecordCount(customTextDxf, "STYLE") == 2
        && GetTableRecordCount(customTextDxf, "LAYER") == 2
        && AreTableRecordsComplete(customTextDxf),
        "Text insertion must deduplicate styles and normalize symbol-table handles, owners, subclasses, and counts.");

    var retiredIniPath = Path.Combine(tempDirectory, "retired-settings.ini");
    File.WriteAllLines(retiredIniPath, ["OutputRoot=old-output"]);
    var exportSettingsPath = Path.Combine(tempDirectory, "ExportSettings.json");
    var exportSettingsStore = new ExportSettingsStore(exportSettingsPath);
    var exportSettings = exportSettingsStore.Load();
    Require(exportSettings.OutputRoot != "old-output",
        "Settings from the retired INI format must not be imported.");
    exportSettings.InfoTextPosition = DxfInfoPosition.Center;
    exportSettings.InsertTextMarkAtCenter = true;
    exportSettings.TextAlignment = "Căn trái";
    exportSettings.TextHeight = 12.5;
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
    Require(reloadedSettings.InfoTextPosition == DxfInfoPosition.Center && reloadedSettings.InsertTextMarkAtCenter
        && reloadedSettings.TextAlignment == "Căn trái"
        && reloadedSettings.TextHeight == 12.5
        && reloadedSettings.TextYOffset == -375
        && reloadedSettings.ConvFilter == "BRACKET" && reloadedSettings.ConvMode == 1
        && !reloadedSettings.ConvWriteLog && !reloadedSettings.ConvAssignInnerFaceAsASide
        && !reloadedSettings.WriteDxfReport
        && reloadedSettings.DxfReportFolder == Path.Combine(tempDirectory, "reports")
        && reloadedSettings.LayerSettings["iv_bend_up"] == "True"
        && reloadedSettings.LayerSettings["iv_mark_surface"] == "True",
        "Application settings were not persisted in the current JSON format.");
    var legacyCenterSettings = JsonSerializer.Deserialize<ExportSettingsSnapshot>(
        "{\"CenterQuantityPartNumber\":true}")
        ?? throw new InvalidDataException("Legacy center-label settings could not be deserialized.");
    var migratedCenterSettings = new ExportSettings();
    legacyCenterSettings.Apply(migratedCenterSettings);
    Require(migratedCenterSettings.InsertTextMarkAtCenter,
        "The previous center-label setting was not migrated to the center Text_Mark option.");
    var legacySettingsPath = Path.Combine(tempDirectory, "legacy-ExportSettings.json");
    File.WriteAllText(legacySettingsPath, "{\"ConvFilter\":\"LEGACY\"}");
    var legacySettings = new ExportSettingsStore(legacySettingsPath).Load();
    Require(legacySettings.InfoTextPosition == DxfInfoPosition.Below
        && legacySettings.ConvWriteLog
        && legacySettings.ConvAssignInnerFaceAsASide
        && legacySettings.WriteDxfReport
        && string.IsNullOrEmpty(legacySettings.DxfReportFolder),
        "Existing settings without new toggle options must retain their previous enabled behavior.");
    foreach (bool addInfo in new[] { true, false })
    {
        File.WriteAllText(legacySettingsPath, JsonSerializer.Serialize(new
        {
            AddInfoText = addInfo, InsertTextMarkAtCenter = !addInfo
        }));
        var store = new ExportSettingsStore(legacySettingsPath);
        var migrated = store.Load();
        var expectedPosition = addInfo ? DxfInfoPosition.Below : DxfInfoPosition.Hidden;
        Require(migrated.InfoTextPosition == expectedPosition && migrated.InsertTextMarkAtCenter == !addInfo,
            "Legacy DXF information and red Part Number choices must migrate independently.");
        store.Save(migrated);
        var saved = store.Load();
        Require(saved.InfoTextPosition == expectedPosition && saved.InsertTextMarkAtCenter == !addInfo,
            "Saving migrated DXF options changed their behavior.");
    }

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
    Require(reloadedBomSettings.SchemaVersion == 3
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
    Require(Path.GetFileName(bomOutput) == "BOM_LV2.0_13-11-26.xlsx",
        "BOM filename must preserve the source document's base name, including dots, and use dd-MM-yy.");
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

    var laterToday = new DateTime(2026, 11, 13, 23, 59, 59);
    var originalBom = File.ReadAllBytes(bomOutput);
    var prompts = new List<string>();
    try
    {
        BomTemplateWriter.Write(bomSettings, [], "LV2.0", laterToday,
            confirmOverwrite: path => { prompts.Add(path); return false; });
        throw new InvalidOperationException("Declining a BOM overwrite must cancel the export.");
    }
    catch (OperationCanceledException) { }
    Require(prompts.SequenceEqual([bomOutput]) && File.ReadAllBytes(bomOutput).SequenceEqual(originalBom),
        "Declining overwrite should leave the existing workbook untouched.");

    using (File.Open(bomOutput, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        try
        {
            BomTemplateWriter.Write(bomSettings, [], "LV2.0", laterToday, confirmOverwrite: _ => true);
            throw new InvalidOperationException("A locked BOM should not be replaced.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    Require(File.ReadAllBytes(bomOutput).SequenceEqual(originalBom)
        && Directory.GetFiles(outputDirectory).Length == 1,
        "A failed overwrite should preserve the BOM and remove any temporary workbook.");

    var replacedBom = BomTemplateWriter.Write(bomSettings,
        [new BomTemplateRow(1, "PN-43", "100 x 50 x 2,5", "SS400", 5)], "LV2.0", laterToday,
        confirmOverwrite: path => path == bomOutput);
    Require(replacedBom == bomOutput && Directory.GetFiles(outputDirectory).Length == 1,
        "An approved overwrite should reuse the same BOM path without automatic suffixes.");
    using (var updated = new XLWorkbook(replacedBom))
        Require(updated.Worksheet(1).Cell("C11").GetString() == "PN-43", "Overwrite did not update the workbook.");

    var spacedName = BomTemplateWriter.Write(bomSettings, [], "Nắp hộp 2.1", new DateTime(2027, 1, 2));
    Require(Path.GetFileName(spacedName) == "BOM_Nắp hộp 2.1_02-01-27.xlsx",
        "The filename must preserve spaces and Unicode and pad day and month to two digits.");
    var conflictingSettings = new BomExportSettings { TemplatePath = bomOutput, OutputDirectory = outputDirectory };
    try
    {
        BomTemplateWriter.Write(conflictingSettings, [], "LV2.0", laterToday,
            confirmOverwrite: _ => throw new Exception("A source template must never be offered for replacement."));
        throw new Exception("The BOM writer must reject a destination matching its own template.");
    }
    catch (InvalidOperationException) { }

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

static void ValidateInfoPositions(string directory, DxfProcessOptions defaults)
{
    var processor = new DxfProcessor();
    var input = Path.Combine(directory, "info-source.dxf");
    File.WriteAllLines(input, CreateDxfWithTables(), DxfProcessor.DxfEncoding());
    string[] numbers = ["PN-42", "PN-43"];
    var outputs = numbers.Select(number => Path.Combine(directory, number + ".dxf")).ToArray();
    var merged = Path.Combine(directory, "info-merged.dxf");

    foreach (var position in new[] { DxfInfoPosition.Below, DxfInfoPosition.Center, DxfInfoPosition.Hidden })
    foreach (var red in new[] { false, true })
    {
        var options = defaults with { InfoTextPosition = position, InsertTextMarkAtCenter = red, TextAlignment = "Căn trái" };
        var showInfo = position != DxfInfoPosition.Hidden;
        var textCount = (showInfo ? 1 : 0) + (red ? 1 : 0);
        for (var index = 0; index < numbers.Length; index++)
        {
            var item = new ExportItem("part.ipt", "Bracket", "SS400", "T2", 3, PartNumber: numbers[index]);
            var result = processor.Process(input, outputs[index], options, item);
            Require(result.Valid && result.TextEntitiesAdded == textCount,
                $"Unexpected label count for {position}, red={red}.");
            CheckLabels(outputs[index], [numbers[index]]);
        }
        processor.Merge(outputs, merged, 300, "Hàng ngang (trái → phải)", 2);
        CheckLabels(merged, numbers);

        void CheckLabels(string path, string[] parts)
        {
            var lines = File.ReadAllLines(path, DxfProcessor.DxfEncoding());
            var context = $"{Path.GetFileName(path)}, {position}, red={red}";
            var entities = GetGroupCodeValues(lines, "0");
            Require(DxfProcessor.ValidateDxfLines(lines)
                && entities.Count(value => value == "LINE") == parts.Length
                && entities.Count(value => value == "MTEXT") == (showInfo ? parts.Length : 0)
                && entities.Count(value => value == "TEXT") == (red ? parts.Length : 0),
                $"Geometry or label count changed in {context}.");
            foreach (var number in parts)
            {
                var content = position == DxfInfoPosition.Below
                    ? @"DO DAY: 2\PSO LUONG: 3\PVAT LIEU: SS400\PPART NUMBER: " + number
                    : @"SO LUONG: 3\PPART NUMBER: " + number;
                Require(!showInfo || lines.Contains(content), $"Wrong information for {number} in {context}.");
                Require(!red || (FindTextEntity(lines, number).Layer == "TEXT_MARK"
                    && GetLayerProperty(lines, "TEXT_MARK", "62") == "1"), $"Missing red {number} in {context}.");
            }
            var bottom = double.Parse(FindEntityProperty(lines, "LINE", "20")!, CultureInfo.InvariantCulture);
            if (red)
            {
                List<string> Marks(string code) => GetEntityPropertyValues(lines, "TEXT", code);
                Require(Marks("72").SequenceEqual(Enumerable.Repeat("1", parts.Length))
                    && Marks("73").SequenceEqual(Enumerable.Repeat("2", parts.Length))
                    && Marks("10").SequenceEqual(Marks("11")) && Marks("20").SequenceEqual(Marks("21")),
                    $"Red mark insertion and middle-center alignment points must match in {context}.");
                var leftEdges = GetEntityPropertyValues(lines, "LINE", "10");
                for (var i = 0; i < parts.Length; i++)
                {
                    var mark = FindTextEntity(lines, parts[i]);
                    var x = double.Parse(mark.X, CultureInfo.InvariantCulture);
                    var markY = double.Parse(mark.Y, CultureInfo.InvariantCulture);
                    Require(x == double.Parse(leftEdges[i], CultureInfo.InvariantCulture) + 50
                        && (position == DxfInfoPosition.Center || markY == bottom + 25),
                        $"Red Part Number is not centered on {parts[i]} in {context}.");
                }
            }
            if (!showInfo) return;
            string? Info(string code) => FindEntityProperty(lines, "MTEXT", code);
            Require(Info("8") == "DXF_INFO" && Info("41") == "250" && Info("73") == "2" && Info("44") == "1.5",
                $"Expected DXF_INFO with 250 mm width and exact 25 mm spacing in {context}.");
            var y = double.Parse(Info("20")!, CultureInfo.InvariantCulture);
            if (position == DxfInfoPosition.Below)
            {
                Require(y < bottom, $"Information must sit below the part in {context}.");
            }
            else
            {
                // The first part spans (0, 0) to (100, 50). Ignore the negative Y offset in center mode.
                Require(Info("71") == "5" && double.Parse(Info("10")!, CultureInfo.InvariantCulture) == 50,
                    $"Center mode must use the middle-center attachment in {context}.");
                if (red)
                {
                    var mark = FindTextEntity(lines, parts[0]);
                    var infoBottom = y - (options.TextHeight + ExportSettings.InfoLineSpacing) / 2;
                    var markTop = double.Parse(mark.Y, CultureInfo.InvariantCulture)
                        + double.Parse(mark.Height, CultureInfo.InvariantCulture) / 2;
                    Require(infoBottom > markTop, $"Centered information overlaps the red mark in {context}.");
                }
                else Require(y == 25, $"Information is not centered vertically in {context}.");
            }
        }
    }

    var both = defaults with { InfoTextPosition = DxfInfoPosition.Center, InsertTextMarkAtCenter = true };
    var bracket = new ExportItem("part.ipt", "Bracket", "SS400", "T2", 3, PartNumber: "PN-42");
    processor.Process(input, outputs[0], both with { ExcludedLayers = ["TEXT_MARK"] }, bracket);
    var infoOnly = File.ReadAllLines(outputs[0], DxfProcessor.DxfEncoding());
    Require(FindEntityProperty(infoOnly, "MTEXT", "1") == @"SO LUONG: 3\PPART NUMBER: PN-42"
        && FindEntityProperty(infoOnly, "TEXT", "1") is null,
        "Excluding TEXT_MARK must keep the Part Number in the information block.");
    processor.Process(input, outputs[1], both with { ExcludedLayers = ["DXF_INFO"] }, bracket);
    var markOnly = File.ReadAllLines(outputs[1], DxfProcessor.DxfEncoding());
    Require(FindEntityProperty(markOnly, "MTEXT", "1") is null && FindTextEntity(markOnly, "PN-42").Layer == "TEXT_MARK",
        "Excluding DXF_INFO must keep the independent red Part Number.");
}

static (string X, string Y, string Height, string Layer, string Style) FindTextEntity(
    IReadOnlyList<string> lines, string text)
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
        string? layer = null;
        string? style = null;
        var matchesText = false;
        for (var property = index + 2; property < lines.Count - 1 && lines[property].Trim() != "0"; property += 2)
        {
            var propertyCode = lines[property].Trim();
            if (propertyCode == "10") x = lines[property + 1].Trim();
            else if (propertyCode == "20") y = lines[property + 1].Trim();
            else if (propertyCode == "40") height = lines[property + 1].Trim();
            else if (propertyCode == "8") layer = lines[property + 1].Trim();
            else if (propertyCode == "7") style = lines[property + 1].Trim();
            else if (propertyCode == "1"
                && lines[property + 1].Trim().Equals(text, StringComparison.Ordinal))
                matchesText = true;
        }
        if (matchesText)
        {
            return (x ?? throw new InvalidDataException("TEXT entity is missing X."),
                y ?? throw new InvalidDataException("TEXT entity is missing Y."),
                height ?? throw new InvalidDataException("TEXT entity is missing height."),
                layer ?? throw new InvalidDataException("TEXT entity is missing layer."),
                style ?? string.Empty);
        }
    }
    throw new InvalidOperationException("Could not find TEXT entity: " + text);
}

static string? FindEntityProperty(IReadOnlyList<string> lines, string entityName, string propertyCode)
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
        if (!inEntities || code != "0" || !value.Equals(entityName, StringComparison.OrdinalIgnoreCase))
            continue;

        for (var property = index + 2; property < lines.Count - 1 && lines[property].Trim() != "0"; property += 2)
            if (lines[property].Trim() == propertyCode)
                return lines[property + 1].Trim();
    }
    return null;
}

static void AddDuplicateTextStyleRecords(List<string> lines, string styleName)
{
    for (var index = 0; index < lines.Count - 5; index += 2)
    {
        if (lines[index].Trim() != "0"
            || !lines[index + 1].Trim().Equals("TABLE", StringComparison.OrdinalIgnoreCase)
            || lines[index + 2].Trim() != "2"
            || !lines[index + 3].Trim().Equals("STYLE", StringComparison.OrdinalIgnoreCase))
            continue;

        var end = index + 4;
        while (end < lines.Count - 1
            && !(lines[end].Trim() == "0"
                && lines[end + 1].Trim().Equals("ENDTAB", StringComparison.OrdinalIgnoreCase)))
            end += 2;
        var record = new[]
        {
            "0", "STYLE", "2", styleName, "70", "0", "40", "0", "41", "1",
            "50", "0", "71", "0", "42", "10", "3", "txt.shx", "4", ""
        };
        lines.InsertRange(end, record);
        lines.InsertRange(end + record.Length, record);
        return;
    }

    throw new InvalidOperationException("Could not find STYLE table to create duplicate fixture entries.");
}

static List<string> GetTableRecordNames(IReadOnlyList<string> lines, string tableName)
{
    var names = new List<string>();
    var inTables = false;
    var inTargetTable = false;
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        var code = lines[index].Trim();
        var value = lines[index + 1].Trim();
        if (code == "2" && value.Equals("TABLES", StringComparison.OrdinalIgnoreCase))
        {
            inTables = true;
            continue;
        }
        if (inTables && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            break;
        if (!inTables)
            continue;
        if (code == "0" && value.Equals("TABLE", StringComparison.OrdinalIgnoreCase))
        {
            inTargetTable = index + 3 < lines.Count
                && lines[index + 2].Trim() == "2"
                && lines[index + 3].Trim().Equals(tableName, StringComparison.OrdinalIgnoreCase);
            continue;
        }
        if (inTargetTable && code == "0" && value.Equals("ENDTAB", StringComparison.OrdinalIgnoreCase))
            inTargetTable = false;
        else if (inTargetTable && code == "0" && value.Equals(tableName, StringComparison.OrdinalIgnoreCase))
        {
            var nameIndex = index + 2;
            while (nameIndex < lines.Count - 1 && lines[nameIndex].Trim() != "0")
            {
                if (lines[nameIndex].Trim() == "2")
                {
                    names.Add(lines[nameIndex + 1].Trim());
                    break;
                }
                nameIndex += 2;
            }
        }
    }
    return names;
}

static string? GetTableRecordProperty(
    IReadOnlyList<string> lines,
    string tableName,
    string recordName,
    string propertyCode)
{
    var inTables = false;
    var inTargetTable = false;
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        var code = lines[index].Trim();
        var value = lines[index + 1].Trim();
        if (code == "2" && value.Equals("TABLES", StringComparison.OrdinalIgnoreCase))
        {
            inTables = true;
            continue;
        }
        if (inTables && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            break;
        if (!inTables)
            continue;
        if (code == "0" && value.Equals("TABLE", StringComparison.OrdinalIgnoreCase))
        {
            inTargetTable = index + 3 < lines.Count
                && lines[index + 2].Trim() == "2"
                && lines[index + 3].Trim().Equals(tableName, StringComparison.OrdinalIgnoreCase);
            continue;
        }
        if (!inTargetTable || code != "0" || !value.Equals(tableName, StringComparison.OrdinalIgnoreCase))
            continue;

        var end = index + 2;
        while (end < lines.Count - 1 && lines[end].Trim() != "0")
            end += 2;
        var name = (string?)null;
        string? propertyValue = null;
        for (var property = index + 2; property < end; property += 2)
        {
            if (lines[property].Trim() == "2")
                name = lines[property + 1].Trim();
            if (lines[property].Trim() == propertyCode)
                propertyValue = lines[property + 1].Trim();
        }
        if (string.Equals(name, recordName, StringComparison.OrdinalIgnoreCase))
            return propertyValue;
        index = end - 2;
    }
    return null;
}

static List<string> GetGroupCodeValues(IReadOnlyList<string> lines, string groupCode)
{
    var values = new List<string>();
    for (var index = 0; index < lines.Count - 1; index += 2)
        if (lines[index].Trim() == groupCode)
            values.Add(lines[index + 1].Trim());
    return values;
}

static int GetTableRecordCount(IReadOnlyList<string> lines, string tableName)
{
    var count = 0;
    var inTables = false;
    var inTargetTable = false;
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        var code = lines[index].Trim();
        var value = lines[index + 1].Trim();
        if (code == "2" && value.Equals("TABLES", StringComparison.OrdinalIgnoreCase))
        {
            inTables = true;
            continue;
        }
        if (inTables && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            break;
        if (!inTables)
            continue;
        if (code == "0" && value.Equals("TABLE", StringComparison.OrdinalIgnoreCase))
        {
            inTargetTable = index + 3 < lines.Count
                && lines[index + 2].Trim() == "2"
                && lines[index + 3].Trim().Equals(tableName, StringComparison.OrdinalIgnoreCase);
            continue;
        }
        if (!inTargetTable)
            continue;
        if (code == "0" && value.Equals("ENDTAB", StringComparison.OrdinalIgnoreCase))
            break;
        if (code == "0")
            count++;
    }
    return count;
}

static bool AreTableRecordsComplete(IReadOnlyList<string> lines)
{
    foreach (var tableName in new[] { "LAYER", "STYLE" })
    {
        var names = GetTableRecordNames(lines, tableName);
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count
            || GetTableRecordCount(lines, tableName) != names.Count)
            return false;

        var inTables = false;
        var inTargetTable = false;
        string? tableHandle = null;
        for (var index = 0; index < lines.Count - 1; index += 2)
        {
            var code = lines[index].Trim();
            var value = lines[index + 1].Trim();
            if (code == "2" && value.Equals("TABLES", StringComparison.OrdinalIgnoreCase))
            {
                inTables = true;
                continue;
            }
            if (inTables && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
                break;
            if (!inTables)
                continue;
            if (code == "0" && value.Equals("TABLE", StringComparison.OrdinalIgnoreCase))
            {
                inTargetTable = index + 3 < lines.Count
                    && lines[index + 2].Trim() == "2"
                    && lines[index + 3].Trim().Equals(tableName, StringComparison.OrdinalIgnoreCase);
                if (inTargetTable)
                {
                    var end = index + 4;
                    while (end < lines.Count - 1 && lines[end].Trim() != "0")
                        end += 2;
                    tableHandle = null;
                    var hasSymbolTableSubclass = false;
                    for (var header = index + 4; header < end - 1; header += 2)
                    {
                        if (lines[header].Trim() == "5")
                            tableHandle = lines[header + 1].Trim();
                        else if (lines[header].Trim() == "100"
                            && lines[header + 1].Trim().Equals("AcDbSymbolTable", StringComparison.OrdinalIgnoreCase))
                            hasSymbolTableSubclass = true;
                    }
                    if (tableHandle is null || !hasSymbolTableSubclass)
                        return false;
                }
                continue;
            }
            if (!inTargetTable)
                continue;
            if (code == "0" && value.Equals("ENDTAB", StringComparison.OrdinalIgnoreCase))
            {
                inTargetTable = false;
                continue;
            }
            if (code != "0" || !value.Equals(tableName, StringComparison.OrdinalIgnoreCase))
                continue;

            var recordEnd = index + 2;
            while (recordEnd < lines.Count - 1 && lines[recordEnd].Trim() != "0")
                recordEnd += 2;
            string? recordHandle = null;
            string? ownerHandle = null;
            var subclasses = new List<string>();
            for (var property = index + 2; property < recordEnd - 1; property += 2)
            {
                var propertyCode = lines[property].Trim();
                if (propertyCode == "5")
                    recordHandle = lines[property + 1].Trim();
                else if (propertyCode == "330")
                    ownerHandle = lines[property + 1].Trim();
                else if (propertyCode == "100")
                    subclasses.Add(lines[property + 1].Trim());
            }
            var expectedSubclass = tableName == "LAYER" ? "AcDbLayerTableRecord" : "AcDbTextStyleTableRecord";
            if (recordHandle is null || ownerHandle != tableHandle
                || !subclasses.Contains("AcDbSymbolTableRecord", StringComparer.OrdinalIgnoreCase)
                || !subclasses.Contains(expectedSubclass, StringComparer.OrdinalIgnoreCase))
                return false;
        }
    }
    return true;
}

static List<string> GetEntityPropertyValues(IReadOnlyList<string> lines, string entityName, string propertyCode)
{
    var values = new List<string>();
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
        if (inEntities && code == "0" && value == "ENDSEC") break;
        if (!inEntities || code != "0" || !value.Equals(entityName, StringComparison.OrdinalIgnoreCase))
            continue;

        for (var property = index + 2; property < lines.Count - 1 && lines[property].Trim() != "0"; property += 2)
            if (lines[property].Trim() == propertyCode)
                values.Add(lines[property + 1].Trim());
    }
    return values;
}

static List<string> GetEntityHandles(IReadOnlyList<string> lines)
{
    var handles = new List<string>();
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
        if (inEntities && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            break;
        if (inEntities && code == "5")
            handles.Add(value);
    }
    return handles;
}

static List<string> GetEntityOwnerHandles(IReadOnlyList<string> lines)
{
    var handles = new List<string>();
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
        if (inEntities && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            break;
        if (inEntities && code == "330")
            handles.Add(value);
    }
    return handles;
}

static List<string> GetDxfHandleValues(IReadOnlyList<string> lines)
{
    var handles = new List<string>();
    var section = string.Empty;
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        var code = lines[index].Trim();
        var value = lines[index + 1].Trim();
        if (code == "0" && value.Equals("SECTION", StringComparison.OrdinalIgnoreCase)
            && index + 3 < lines.Count && lines[index + 2].Trim() == "2")
            section = lines[index + 3].Trim();
        else if (code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            section = string.Empty;
        else if (code is "5" or "105"
            && !(section.Equals("HEADER", StringComparison.OrdinalIgnoreCase)
                && index >= 2 && lines[index - 2].Trim() == "9"
                && lines[index - 1].Trim().Equals("$HANDSEED", StringComparison.OrdinalIgnoreCase)))
            handles.Add(value);
    }
    return handles;
}

static string GetHeaderVariableValue(IReadOnlyList<string> lines, string variableName)
{
    var inHeader = false;
    for (var index = 0; index < lines.Count - 1; index += 2)
    {
        var code = lines[index].Trim();
        var value = lines[index + 1].Trim();
        if (code == "2" && value.Equals("HEADER", StringComparison.OrdinalIgnoreCase))
        {
            inHeader = true;
            continue;
        }
        if (inHeader && code == "0" && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            break;
        if (inHeader && code == "9" && value.Equals(variableName, StringComparison.OrdinalIgnoreCase)
            && index + 3 < lines.Count && lines[index + 2].Trim() == "5")
            return lines[index + 3].Trim();
    }
    throw new InvalidDataException($"Missing HEADER variable {variableName}.");
}

static ulong ParseHexHandle(string handle) =>
    ulong.Parse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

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

static List<string> CreateHandledDxf(string entityHandle, string layerHandle, string handseed) =>
[
    "0", "SECTION", "2", "HEADER",
    "9", "$ACADVER", "1", "AC1024",
    "9", "$HANDSEED", "5", handseed,
    "0", "ENDSEC",
    "0", "SECTION", "2", "TABLES",
    "0", "TABLE", "2", "LAYER", "5", "2", "330", "1", "70", "1",
    "0", "LAYER", "5", layerHandle, "330", "2", "2", "0", "70", "0", "62", "7", "6", "CONTINUOUS",
    "0", "ENDTAB",
    "0", "TABLE", "2", "STYLE", "5", "3", "330", "1", "70", "1",
    "0", "STYLE", "5", "55", "330", "3", "100", "AcDbSymbolTableRecord",
    "100", "AcDbTextStyleTableRecord", "2", "Standard", "70", "0", "40", "0",
    "41", "1", "50", "0", "71", "0", "42", "2.5", "3", "txt", "4", "",
    "0", "ENDTAB", "0", "ENDSEC",
    "0", "SECTION", "2", "ENTITIES",
    "0", "LINE", "5", entityHandle, "330", "70",
    "100", "AcDbEntity", "8", "0",
    "100", "AcDbLine", "10", "0", "20", "0", "30", "0",
    "11", "100", "21", "50", "31", "0",
    "0", "ENDSEC",
    "0", "SECTION", "2", "OBJECTS",
    "0", "MLEADERSTYLE", "5", "60", "330", "0", "100", "AcDbMLeaderStyle", "340", "55",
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
