# Inventor API Verification Rules

This is the evidence gate for code, examples, reviews, and AI-generated API guidance. A plausible member name, an API from another Inventor release, or a successful web search is not verification.

## Required verification workflow

Before using an Inventor API:

1. Confirm the target is Inventor 2027 and inspect the actual project target framework, references, add-in manifest, and architecture. Do not infer project configuration from installed SDKs.
2. Find the exact 2027 object/interface and member in the installed Inventor 2027 API Help or SDK.
3. Confirm the C#-visible spelling, overload, parameter order/types, optional arguments, return type, enum names/values, and applicable document/object context. For COM APIs, check the interop projection rather than translating VBA syntax by guesswork.
4. Check preconditions, state requirements, lifecycle/thread constraints, exceptions, and failure behavior where documented.
5. Prefer a version-specific Autodesk SDK sample when usage patterns or object navigation are involved. Samples supplement, but do not replace, the API reference.
6. Record the source, exact topic/member, Inventor version, and evidence status in the example or API index.
7. Build the actual code against the intended project configuration. A metadata lookup is not a compile test.
8. Run host-dependent behavior in Inventor 2027 when available. Record it separately from compile and automated-test results.

If authoritative evidence for the exact claim is unavailable, state exactly:

> API này chưa được xác minh trong tài liệu Inventor 2027.

Do not publish an invented signature as a working example. You may describe the intended behavior at a high level while clearly marking the API as unverified.

## Evidence status labels

Assign statuses per API/member or example, not to an entire document. Multiple statuses may apply independently:

- **Verified from Inventor 2027 Reference** — the exact member/signature was located in the installed 2027 API Help or an accessible, clearly versioned Inventor 2027 API reference. Record the page/topic and evidence.
- **Verified from Inventor 2027 SDK Sample** — the named member and usage were observed in a version-specific Autodesk Inventor 2027 SDK sample. Record the sample path/name.
- **Compile Verified** — the relevant code was built against the intended project configuration and Inventor 2027 interop/reference assemblies. Record the command/result. This does not imply host runtime success.
- **Inventor Runtime Tested** — the behavior was executed in Inventor 2027. Record the host version/build and test conditions.
- **Unverified** — one or more required facts lack sufficient evidence. Do not present an exact signature or behavior as confirmed.

Never mark an API **Compile Verified** based only on reflection or XML docs, and never mark it **Inventor Runtime Tested** without actually running it in Inventor.

## Sprint 01 evidence ledger

Environment inspected on 2026-11-02. Local paths are machine-specific.

| API / topic | Inventor 2027 evidence | Result | Status |
|---|---|---|---|
| `Inventor.ApplicationAddInServer` | Installed `Autodesk.Inventor.Interop.xml`, topic `T:Inventor.ApplicationAddInServer`; `Autodesk.Inventor.Interop.dll` version `31.10.26700.0` | Interface exists in the installed 2027 interop assembly. | Verified from Inventor 2027 Reference |
| `ApplicationAddInServer.Activate` | XML topic `M:Inventor.ApplicationAddInServer.Activate(Inventor.ApplicationAddInSite,System.Boolean)` and reflection on installed interop assembly | `void Activate(Inventor.ApplicationAddInSite AddInSiteObject, bool FirstTime)` | Verified from Inventor 2027 Reference |
| `ApplicationAddInServer.Deactivate` | XML topic `M:Inventor.ApplicationAddInServer.Deactivate` and reflection on installed interop assembly | `void Deactivate()` | Verified from Inventor 2027 Reference |
| `ApplicationAddInServer.ExecuteCommand` | XML topic `M:Inventor.ApplicationAddInServer.ExecuteCommand(System.Int32)` and reflection on installed interop assembly | `void ExecuteCommand(int CommandID)` | Verified from Inventor 2027 Reference |
| `ApplicationAddInServer.Automation` | XML topic `P:Inventor.ApplicationAddInServer.Automation` and reflection on installed interop assembly | C# property returns `object`; XML describes it as the add-in's automation interface object. | Verified from Inventor 2027 Reference |
| `Inventor.ApplicationAddInSite.Application` | XML topic `P:Inventor.ApplicationAddInSite.Application` and reflection on installed interop assembly | C# property returns `Inventor.Application`; XML notes that the top-level application depends on whether the context is Inventor or Apprentice. | Verified from Inventor 2027 Reference |

The local API Help file was present at `C:\Users\Public\Documents\Autodesk\Inventor 2027\Local Help\admapi_31_0.chm`. The interop XML is installed beside the DLL in `C:\Program Files\Autodesk\Inventor 2027\Bin`. Reflection confirmed the signatures above. The DeveloperTools MSI was present but its samples were not installed/inspected.

At the Sprint 01 checkpoint, **Compile Verified** and **Inventor Runtime Tested** were unclaimed. No sample project or API test harness existed at that checkpoint. Sprint 02 added the shared project and compile evidence below; it still did not load or run an add-in in Inventor.

The installed 2027 `What's New` topic includes a separate 2027.1 section. Reflection against interop version `31.10.26700.0` confirmed symbol presence for representative update members `ComponentDefinition.HasDesignProblems`, `AssemblyComponentDefinition.IsContentMember`, `BOMView.Renumber2`, `BOMRow.Thumbnail`, `PresentationDocument.InsertModel`, `BreakOperations.AddWithOptions`, and `BreakOperation.AlignedCurve`. This confirms symbol presence only, not complete signatures or runtime behavior.

## Sprint 02 compile evidence

The shared sample project targets `net10.0-windows` and references the inspected Inventor 2027 interop assembly (`31.10.26700.0`) from `C:\Program Files\Autodesk\Inventor 2027\Bin`.

| API / example surface | Compile evidence | Status |
|---|---|---|
| `ApplicationAddInServer` methods and `ApplicationAddInSite.Application` | `MinimalAddinServer.cs` compiled in `examples/Inventor2027.Examples.csproj` | Compile Verified |
| `Application.CommandManager.ControlDefinitions.AddButtonDefinition` and `ButtonDefinitionSink_Event.OnExecute` | `RibbonCommandExample.cs` compiled, including the event delegate subscription | Compile Verified |
| `Ribbon`, `RibbonTabs.Add`, `RibbonPanels.Add`, and `CommandControls.AddButton` | `RibbonCommandExample.cs` compiled against the 2027 interop assembly | Compile Verified |
| `ComponentOccurrences.AllLeafOccurrences[Type.Missing]`, enumerator indexer, and `ComponentOccurrence.Suppressed` | `AssemblyTraversalExample.cs` compiled; this confirmed the C# collection indexer projection | Compile Verified |
| `PartDocument.ComponentDefinition`, `SheetMetalComponentDefinition.HasFlatPattern`, `.FlatPattern`, `.DataIO`, and `DataIO.WriteDataToFile` | Flat-pattern and DXF examples compiled against Inventor 2027 interop | Compile Verified |
| `DrawingDocument.ActiveSheet.PartsLists.Count` | `DrawingBomExample.cs` compiled against Inventor 2027 interop | Compile Verified |

Build command:

```powershell
dotnet build .\examples\Inventor2027.Examples.csproj
```

Result: **Build succeeded; 0 warnings, 0 errors.** This only confirms compile compatibility with the installed interop assembly and .NET 10 reference packs. The examples were not registered, loaded, or executed inside Inventor; all **Inventor Runtime Tested** statuses remain unclaimed. The indexer has a separate Python unit-test suite; the Inventor examples have no automated host tests.

## Sprint 03 validation

The standalone template at `templates/addin-template/` targets `net10.0-windows` and references the same installed Inventor 2027 interop assembly. Its `Inventor2027AddinServer.cs` implements the verified `ApplicationAddInServer` contract. The `.addin` XML was parsed, and its `ClassId`/`ClientId` were checked against the class `Guid` attribute.

| Validation | Command/check | Result |
|---|---|---|
| Examples build | `dotnet build .\examples\Inventor2027.Examples.csproj` | Succeeded; 0 warnings, 0 errors |
| Standalone template build | `dotnet build .\templates\addin-template\Inventor2027Addin.csproj` | Succeeded; 0 warnings, 0 errors |
| Indexer unit tests | `python -m unittest discover -s .\tools\api-documentation-indexer -p 'test_*.py' -v` | 3 tests passed |
| Python syntax | `python -m py_compile .\tools\api-documentation-indexer\index_api_docs.py .\tools\api-documentation-indexer\test_index_api_docs.py` | Succeeded |
| Markdown and Skill checks | Local links and Agent Skill frontmatter across the kit | 33 Markdown files checked; no broken local links; frontmatter valid |
| Add-in manifest | XML parse and manifest/class GUID consistency | Passed |

Builds used Inventor 2027 interop version `31.10.26700.0`. Neither project was loaded or runtime-tested in Inventor. The SDK DeveloperTools samples were not installed/inspected; compilation and manifest parsing do not prove host loading or deployment behavior.

The public Autodesk Help links in the catalog were opened during the final link review. The third-party `inventor.autodeskapi.dev` reference still returned HTTP 402 and was not used as verification evidence. Direct network checks from the local shell were blocked by the environment; this is not evidence that an external link is broken.

## Ribbon cleanup validation

The retired Assembly/Part utility tabs are removed by exact internal name through `RibbonTabs.Count`, its 1-based `Item` indexer, and `RibbonTab.Delete`. These members were verified in the installed Inventor 2027 `Autodesk.Inventor.Interop.xml` topics `P:Inventor.RibbonTabs.Count`, `P:Inventor.RibbonTabs.Item`, and `M:Inventor.RibbonTab.Delete`, and the add-in compiled against interop version `31.10.26700.0`.

| Validation | Command/check | Result |
|---|---|---|
| Main add-in build after UI refresh | `dotnet build E:\DXF Exporter Pro\InventorDxfExporter.csproj --no-restore` with isolated temporary intermediate/output paths and the existing workspace assets file | Succeeded; 0 warnings, 0 errors |
| Ribbon tab cleanup runtime | Not run inside Inventor 2027 | Unverified; restart/reload the add-in in Inventor to confirm the persisted tab is removed |

## Flat-pattern bounding-size display

| API / topic | Inventor 2027 evidence | Result | Status |
|---|---|---|---|
| `FlatPattern.RangeBox`, `Box.MinPoint` / `MaxPoint`, `Point.X` / `Y` / `Z` | Autodesk Inventor 2027 API Help and installed `Autodesk.Inventor.Interop.xml` topics `P:Inventor.FlatPattern.RangeBox`, `P:Inventor.Box.MinPoint`, `P:Inventor.Box.MaxPoint`, and `P:Inventor.Point.X` / `Y` / `Z` | Read the existing flat-pattern bounding box without creating or changing a flat pattern; display the two largest of its three extents. | Verified from Inventor 2027 Reference |
| `Document.UnitsOfMeasure`, `UnitsOfMeasure.ConvertUnits`, `UnitsTypeEnum.kDatabaseLengthUnits`, `UnitsTypeEnum.kMillimeterLengthUnits` | Autodesk Inventor 2027 API Help and installed interop XML topics `P:Inventor.Document.UnitsOfMeasure`, `M:Inventor.UnitsOfMeasure.ConvertUnits(System.Double,System.Object,System.Object)`, and the two enum fields | Convert database-unit X/Y extents to millimeters. The 2027 enum reference identifies database length units as centimeters. | Verified from Inventor 2027 Reference; Compile Verified |

The export list reports “Chưa có Flat Pattern” when a part has no existing flat pattern. It does not call `Unfold` merely to populate the list. COM failures reading the bounding box appear in that row's tooltip.

## BOM document-thumbnail export

| API / topic | Inventor 2027 evidence | Result | Status |
|---|---|---|---|
| `Document.Thumbnail` | Autodesk Inventor 2027 API Help, [`Document.Thumbnail`](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_Thumbnail.htm), and installed `Autodesk.Inventor.Interop.xml` topic `P:Inventor.Document.Thumbnail`; the installed interop projects the property as `stdole.IPictureDisp` | Reads the saved document preview in the in-process add-in; it is not a fresh render of the current view. `stdole.dll` from the Inventor 2027 Bin is referenced for the COM type. | Verified from Inventor 2027 Reference; Compile Verified |
| `Documents.Open` and `Document.Close` | Autodesk Inventor 2027 API Help and installed interop XML topics `M:Inventor.Documents.Open(System.String,System.Boolean)` and `M:Inventor.Document.Close(System.Boolean)` | Opens only parts not already open, with `OpenVisible = false`; closes only parts opened for this export, using `SkipSave = true`. | Verified from Inventor 2027 Reference; Compile Verified |

| Validation | Command/check | Result |
|---|---|---|
| Add-in build | `dotnet build .\InventorDxfExporter.csproj --no-restore` | Succeeded; 0 warnings, 0 errors |
| BOM/DXF validation | `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj` | Passed, including workbook picture embedding and migration of legacy image settings |
| Inventor runtime | Not run inside Inventor 2027 | Unverified; confirm thumbnail availability and appearance in the host, especially for unsaved or thumbnail-less parts |

## External iLogic command integration

| API / topic | Inventor 2027 evidence | Result | Status |
|---|---|---|---|
| `IiLogicAutomation.RunExternalRule` | Installed Autodesk Inventor 2027 `Autodesk.iLogic.Interfaces.xml` topic `M:Autodesk.iLogic.Interfaces.IiLogicAutomation.RunExternalRule(Inventor.Document,System.String)` and reflection on `Autodesk.iLogic.Interfaces.dll` | `int RunExternalRule(Inventor.Document, System.String)`; zero means success; accepts a rule filename with a valid extension and absolute path. Add-in build compiled the new command against the installed 2027 interface assembly. | Verified from Inventor 2027 Reference; Compile Verified |
| `ApplicationAddIns` / `ApplicationAddIn` | Installed `Autodesk.Inventor.Interop.dll`, version `31.10.26700.0`, inspected by reflection | `ApplicationAddIns.Count`, `Item[int]`, and `ApplicationAddIn.DisplayName`, `ShortDisplayName`, `Description`, `Activated`, `Automation`, and `Activate()` are present and used to find/activate iLogic. Add-in build compiled the discovery and activation code. | Verified from Inventor 2027 Reference; Compile Verified |

## Part Number / Browser Name command integration

| API / topic | Inventor 2027 evidence | Result | Status |
|---|---|---|---|
| `ComponentOccurrence.Name` | Autodesk Inventor 2027 API Help, [`ComponentOccurrence.Name`](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ComponentOccurrence_Name.htm), plus installed interop XML topic `P:Inventor.ComponentOccurrence.Name` | Read/write string property used to preview and update the browser label while preserving the occurrence suffix. | Verified from Inventor 2027 Reference; Compile Verified |
| `Document.PropertySets` / `Property.Value` | Autodesk Inventor 2027 API Help, [`Document.PropertySets`](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_PropertySets.htm) and [`Property.Value`](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Property_Value.htm); installed interop reflection/XML | `Document.PropertySets` returns `PropertySets`; the Design Tracking Properties and Part Number items return a `Property`; `Property.Value` is `object` and read/write. | Verified from Inventor 2027 Reference; Compile Verified |
| `Document.FullDocumentName`, `Document.SubType`, `ComponentOccurrence.Definition` / `SubOccurrences`, `ComponentOccurrencesEnumerator.Count` / `Item` | Installed Inventor 2027 `Autodesk.Inventor.Interop.xml` and reflection on interop version `31.10.26700.0` | Used to deduplicate documents, identify sheet-metal subtype, and recursively traverse unsuppressed assembly occurrences in stable browser order. | Verified from Inventor 2027 Reference; Compile Verified |
| `DesignProject.LibraryPaths` / `ProjectPaths` / `ProjectPath.Path` / `DesignProject.ContentCenterPath` | Installed Inventor 2027 `Autodesk.Inventor.Interop.xml` topics `P:Inventor.DesignProject.LibraryPaths`, `P:Inventor.ProjectPaths.Count`, `P:Inventor.ProjectPaths.Item`, `P:Inventor.ProjectPath.Path`, and `P:Inventor.DesignProject.ContentCenterPath` | `ProjectPaths` is read by its 1-based `Count`/`Item` collection; each `ProjectPath.Path` and the Content Center path are normalized and compared to component document paths. | Verified from Inventor 2027 Reference; Compile Verified |
| `PartComponentDefinition.IsiPartMember` / `IsiPartFactory` / `IsContentMember`; `AssemblyComponentDefinition.IsiAssemblyMember` / `IsiAssemblyFactory` / `IsContentMember` | Installed Inventor 2027 `Autodesk.Inventor.Interop.xml` topics for the named properties | Boolean properties used to exclude iPart/iAssembly factories and members, and identify Content Center parts/assemblies. | Verified from Inventor 2027 Reference; Compile Verified |
| Modeless WinForms owner (`Application.MainFrameHWND`) | Installed Inventor 2027 interop metadata; add-in build | The Part Number form is shown modeless with an `IWin32Window` owner wrapping Inventor's main frame handle; the preview form supplies sample data and never accesses Inventor COM. | Verified from Inventor 2027 Reference; Compile Verified; not Inventor Runtime Tested |

Build command:

```powershell
dotnet build .\InventorDxfExporter.csproj --no-restore
```

Result: **Build succeeded; 0 warnings, 0 errors.** The command has not been loaded or runtime-tested in Inventor 2027. The 3D document-open/view workflow was intentionally removed; the grid now shows text and status only.

## Bulk iProperties and selected DXF export, version 1.0.33

Checked against Autodesk Inventor 2027 API Help and the installed `Autodesk.Inventor.Interop.xml` and `Autodesk.Inventor.Interop.dll` version `31.10.26700.0`. C# signatures below come from the installed assembly.

| Area | Inventor 2027 API Help | Reference verification |
|---|---|---|
| Custom columns | [Document.PropertySets](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_PropertySets.htm), [PropertySets.Item](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySets_Item.htm), [PropertySet.Count](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySet_Count.htm), [PropertySet.Item](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySet_Item.htm), [Property.Name](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Property_Name.htm) | The user-defined property set has internal name `{D5CDD505-2E9C-101B-9397-08002B2CF9AE}`. Read `int Count`, enumerate `Property Item[object Index]` from 1 and retain the original `string Name` for each document. |
| Property edits | [Document.IsModifiable](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_IsModifiable.htm), [PropertySet.Add](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySet_Add.htm), [Property.Value](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Property_Value.htm) | Check `bool IsModifiable`. Call `Property Add(object PropValue, object Name, object PropId)` with the optional ID omitted for new properties. Existing properties use `object Value { get; set; }`. Compare against the loaded value before writing. |
| Standard fields | [PropertySet.ItemByPropId](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySet_ItemByPropId.htm) and installed XML enum topics | Read Revision Number using `Property ItemByPropId[int PropId]` with `PropertiesForSummaryInformationEnum.kRevisionSummaryInformation` (9). The XML entry for `PropertiesForDesignTrackingPropertiesEnum.kMaterialDesignTrackingProperties` marks the Material iProperty read-only. The editor also treats the calculated sheet thickness as display-only. |
| Unsaved documents | [Document.FullDocumentName](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_FullDocumentName.htm), [Document.InternalName](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_InternalName.htm) | A new assembly returned a null `FullDocumentName` at runtime. Use the internal GUID and display name as a temporary key in the grid. |
| Filter and export | [ComponentOccurrence](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ComponentOccurrence.htm), [SheetMetalComponentDefinition.HasFlatPattern](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/SheetMetalComponentDefinition_HasFlatPattern.htm), [FlatPattern.RangeBox](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/FlatPattern_RangeBox.htm), [DataIO.WriteDataToFile](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/DataIO_WriteDataToFile.htm) | Keep `PartDocument` references on the calling STA for one command. Count occurrences by file name. Read `bool HasFlatPattern` and the existing flat pattern's `Box RangeBox` only for selected rows during preparation. Reuse the prepared documents when exporting. |

### Verification results on 16 December 2026

- **Compile Verified** — `dotnet build .\InventorDxfExporter.csproj -c Release --no-restore` and `dotnet build .\Preview\ExportSettingsPreview.csproj -c Release --no-restore` both completed with zero warnings and errors.
- **Automated tests** — `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj -c Release --no-restore` passed, including the iProperty, DXF selection and workbook tests. A separate WinForms check with synthetic rows covered filter cancellation, empty results and visible checked rows.
- **Inventor Runtime Tested** — a local STA test harness started a fresh Inventor 2027 automation session. It exercised the bulk editor on a new assembly, including a custom field named Part Number, case-insensitive column reuse, preview, text creation with leading zeros, numerical updates and detection of a concurrent edit. The harness called the write routine directly. It also checked custom property discovery on two generated sheet-metal parts in a three-occurrence assembly. Selecting the repeated 100 × 50 mm part resulted in one detail read and one DXF with quantity 2. A separate BOM export with thumbnails disabled produced `BOM_Cụm thử 5.2_16-12-26.xlsx` with both rows and quantities 2 and 1. The harness closed the documents and the test session.
- **Installer verification** — `.\build-installer.ps1` and the read-only `.\Tests\InstallerValidation.ps1` passed. The packaged DLL and MSI have the same product version. Installation, maintenance actions, command activation via the installed Ribbon and a full interactive save/reopen cycle remain untested for this build.

## Filtered BOM export, version 1.0.35

### Reference verification

Checked against the installed Inventor 2027 `Autodesk.Inventor.Interop.dll` version `31.10.26700.0` and corresponding XML. The links refer to Autodesk Inventor 2027 API Help.

| Area | API and evidence |
|---|---|
| Filter rows | The existing assembly traversal supplies `PartDocument` references, material from [PartDocument.ActiveMaterial](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PartDocument_ActiveMaterial.htm) and the parameter from [SheetMetalComponentDefinition.Thickness](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/SheetMetalComponentDefinition_Thickness.htm). Filtering, searching, sorting and selection operate on plain values in memory. |
| Size cache | Check [HasFlatPattern](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/SheetMetalComponentDefinition_HasFlatPattern.htm) before reading [FlatPattern.RangeBox](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/FlatPattern_RangeBox.htm). Keep the two corner points locally. For lengths, compute the scale once per part via [UnitsOfMeasure.ConvertUnits](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/UnitsOfMeasure_ConvertUnits.htm), C# `double ConvertUnits(double, object, object)`, from `kDatabaseLengthUnits` to `kMillimeterLengthUnits`. |
| Image path | [PartDocument.Thumbnail](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PartDocument_Thumbnail.htm) returns `stdole.IPictureDisp`. The command supplies the selected references on the Inventor STA. The fallback for plain rows uses the existing 1-based documents collection, [Documents.Open](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Documents_Open.htm) and [Document.Close](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_Close.htm) with skip-save only for documents it opened. |

### Checks on 17 December 2026

- **Compile verified.** Release builds of the add-in and Preview completed with zero warnings and errors. The build commands used `dotnet build` with `-c Release --no-restore`.
- **Automated tests.** `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj -c Release --no-restore` passed the hole, iProperty, DXF selection, BOM selection, BOM writer and DXF structure/template checks. An independent WinForms test covered both tabs, filtering, search, clearing, reloading, image synchronization, previewing sizes, export count and direct export without visiting the settings tab first.
- **Inventor 2027 runtime, external automation.** A temporary harness measured the 1.0.34 and 1.0.35 service paths in alternating order on the same open synthetic assembly. It used 16 distinct saved sheet-metal parts, 20 occurrences and one local workbook template. Images were disabled. One warm-up was discarded, followed by ten measured passes per version. Timings include collection through workbook save and exclude starting Inventor, opening the assembly, UI interaction and checking the resulting workbook.

| Median elapsed time | 1.0.34 | 1.0.35 |
|---|---:|---:|
| All 16 rows | 102.56 ms | 89.27 ms |
| Four 1.5 mm rows, total quantity 5 | 123.92 ms | 52.87 ms |

For the four-row comparison the harness filtered the old version after collecting all dimensions. The new version filtered before requesting dimensions. The previous UI did not offer filtering. These results apply to this fixture only.

- **Image limitation.** External automation returned `0x8000FFFF` when retrieving thumbnails on both versions. An in-process iLogic test stopped at a security prompt and was canceled. No real thumbnail timing is claimed. A separate mock test supplied two images, verified embedded dimensions and checked that existing part references avoided additional document lookups. Real thumbnail output from the installed Ribbon remains to be verified.
- **Packaging.** `.\build-installer.ps1` and `.\Tests\InstallerValidation.ps1` passed for the 1.0.35 MSI and its matching DLL. No installation or upgrade was performed.

## Bulk Part Number by document kind, version 1.0.37

- **Verified from Inventor 2027 Reference.** Installed Autodesk.Inventor.Interop.dll 31.10.26700.0 and matching XML. [Document.DocumentType](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_DocumentType.htm) returns [DocumentTypeEnum](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/DocumentTypeEnum.htm) with part 12290 and assembly 12291. [Document.SubType](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Document_SubType.htm) is a string GUID. The sheet metal template returned `{9C464203-9BAE-11D3-8BAD-0060B0CE6BB4}`. The existing library path check supplies the library flag. The A/P/T/L convention is specific to this add-in.
- **Compile verified and automated tests.** `dotnet build .\Preview\ExportSettingsPreview.csproj -c Release --no-restore -p:UseSharedCompilation=false` built the add-in and Preview without warnings or errors. `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj -c Release --no-restore -p:UseSharedCompilation=false` passed, including subtype casing, letter choice, library priority and suffix width.
- **Inventor runtime tested.** A separate Inventor 2027 automation process created ten synthetic documents. The form preview produced A01 for the root, T02 for a repeated sheet, A03 for a subassembly, P04 and T05 at level 2, L06 for a part under Library, P07 through P09 and T10 at level 1. Checked overwrite, skip, filtering and library protection. The harness directly called the write and Browser rename routines, read [Property.Value](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Property_Value.htm) back for five rows and checked [ComponentOccurrence.Name](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ComponentOccurrence_Name.htm) for repeated, selected, unchecked and protected rows. It closed the test assembly without saving edits and quit the isolated process.
- **Packaging.** `.\build-installer.ps1` and `.\Tests\InstallerValidation.ps1` passed for 1.0.37. Installation, Ribbon invocation, the interactive confirmation dialog and persistence after reopening were not tested.

## DXF information placement and independent marking, version 1.0.38

- **Reference verification.** The Inventor call path is unchanged. The installed Inventor 2027 interop 31.10.26700.0 and XML confirm [DataIO.WriteDataToFile](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/DataIO_WriteDataToFile.htm), C# `void WriteDataToFile(string Format, string FileName)`. The postprocessor uses Autodesk's [MTEXT reference](https://help.autodesk.com/cloudhelp/2024/ENU/AutoCAD-DXF/files/GUID-5E5DB93B-F8D3-4433-ADF7-E92E250D2BAB.htm) for middle-center attachment, width and exact line spacing, and [TEXT reference](https://help.autodesk.com/cloudhelp/2024/ENU/AutoCAD-DXF/files/GUID-62E5383D-8A14-47B4-BFC4-35824CAE8363.htm) for the independent middle-center mark.
- **Compile verification and automated tests.** `dotnet build .\Preview\ExportSettingsPreview.csproj -c Release --no-restore -p:UseSharedCompilation=false` built the add-in and Preview without warnings or errors. `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj -c Release --no-restore -p:UseSharedCompilation=false` passed the six combinations, layer exclusions, alignment, merging, legacy settings and remaining checks. A separate WinForms harness checked the three choices, independent checkbox, enabled fields and reopening.
- **Inventor runtime test.** An isolated Inventor 2027 automation session opened a synthetic assembly with two different sheet metal parts and three occurrences. The export service wrote two individual files and one combined file for each combination, plus one combined-only case with both labels at the center. The harness checked all 19 outputs for structure, quantities, Part Numbers, information fields, red label counts and row labels. It closed the fixture without saving and quit the test session.
- **Packaging.** `.\build-installer.ps1` and `.\Tests\InstallerValidation.ps1` passed. The DLL and MSI versions match. Installation, Ribbon activation and visual inspection in AutoCAD remain untested.

## Assembly BOM headers and stage assignments, version 1.0.39

### Verified from Inventor 2027 Reference

The Autodesk Inventor 2027 API Help topics below were checked in the installed `admapi_31_0.chm`. The C# projections were checked against the installed `Autodesk.Inventor.Interop.dll` 31.10.26700.0 and its XML documentation.

| Operation | Members and observed types |
|---|---|
| Read the order and cabinet count from the root assembly | [AssemblyDocument.PropertySets](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AssemblyDocument_PropertySets.htm) returns `PropertySets`. Use [PropertySets.Item](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySets_Item.htm) (`PropertySet Item[object Index]`) with Design Tracking Properties FMTID `{32853F0F-3444-11d1-9E93-0060B03C1CA6}`. [PropertiesForDesignTrackingPropertiesEnum](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertiesForDesignTrackingPropertiesEnum.htm) defines `kProjectDesignTrackingProperties` (7) and `kStockNumberDesignTrackingProperties` (55). [PropertySet.ItemByPropId](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/PropertySet_ItemByPropId.htm) is `Property ItemByPropId[int PropId]`. Both [Property.Value](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Property_Value.htm) objects are strings. Stock Number can default to a filename, so the BOM checks it before using it as a quantity. |
| Load assignments without creating attributes | [AssemblyDocument.AttributeSets](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AssemblyDocument_AttributeSets.htm) returns `AttributeSets`. [AttributeSets.NameIsUsed](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AttributeSets_NameIsUsed.htm) and [AttributeSet.NameIsUsed](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AttributeSet_NameIsUsed.htm) are `bool` indexers taking a string. [AttributeSets.Item](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AttributeSets_Item.htm) and [AttributeSet.Item](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AttributeSet_Item.htm) accept an object index and return `AttributeSet` and `Inventor.Attribute` respectively. |
| Apply an explicit edit | Compare the stored value with the previously loaded text. Check [AssemblyDocument.IsModifiable](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AssemblyDocument_IsModifiable.htm) (`bool`) and the file's Windows read-only flag using [AssemblyDocument.FullFileName](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AssemblyDocument_FullFileName.htm) (`string`). [AttributeSets.Add](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AttributeSets_Add.htm) is `AttributeSet Add(string AttributeSetName, bool CopyWithOwner = false)`. [AttributeSet.Add](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AttributeSet_Add.htm) is `Inventor.Attribute Add(string AttributeName, ValueTypeEnum ValueType, object Value)`. The application stores JSON in `InventorDxfExporter_Bom` / `StageAssignments`. Verify [Attribute.ValueType](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Attribute_ValueType.htm) against [ValueTypeEnum.kStringType](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ValueTypeEnum.htm) (14595). Update and read back [Attribute.Value](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Attribute_Value.htm) (`object`, read/write). The service never saves the assembly. |

### Checks on 22 December 2026

- **Compile Verified.** `dotnet build .\InventorDxfExporter.csproj -c Release --no-restore -p:UseSharedCompilation=false` and `dotnet build .\obj\BomStageSmoke\Smoke.csproj -c Release -p:UseSharedCompilation=false` completed with zero warnings and errors. The latter built a temporary STA harness under ignored `obj` against the Release DLL.
- **Inventor Runtime Tested.** `dotnet .\obj\BomStageSmoke\bin\Release\net10.0-windows\ExportSettingsPreview.dll` ran the harness in a separate hidden Inventor 2027.1 process (31.1 build 311267000). It checked Vietnamese Project text, Stock Number `005`, missing and unchanged assignments, stale writes, explicit save/reopen and closing without saving. A two-stage catalog with 1,000 synthetic part paths round-tripped as 122,105 characters. Windows marked a test assembly read-only while Inventor still reported `IsModifiable = true`. The additional file check blocked the write and left the document clean.
- **Integrated Inventor test.** The same harness created two saved sheet-metal documents from the installed metric template and placed the first twice and the second once. `ReadFilterRows` returned quantities 2 and 1. Assigning both to Cắt and the first to Sơn changed only the assembly's [Dirty](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/AssemblyDocument_Dirty.htm) flag. After explicit save and reopen, `BomGrouping` yielded Cắt 3, Sơn 2 and a combined BOM total of 3. All three documents stayed clean during reads and grouping, with identical file bytes before and after that pass. The harness closed its own documents and quit its isolated process.
- **Automated tests.** `dotnet build .\Preview\ExportSettingsPreview.csproj -c Release --no-restore -p:UseSharedCompilation=false` succeeded with zero warnings and errors. `dotnet run --project .\Tests\DxfProcessorValidation\DxfProcessorValidation.csproj -c Release --no-restore -p:UseSharedCompilation=false` passed, including stage persistence, material and thickness grouping, partial selections, overwrite checks, header migration and template expansion.
- **WinForms and Excel.** A separate temporary STA harness exercised the BOM dialog with eight synthetic parts, both tabs, multi-selection, stage filters, draft changes, the batch preview and a standalone part. It used the installed BOM settings in memory and the existing workbook template to export five workbooks with thumbnails disabled. Two more test exports covered 81 and 85 detail rows. Excel 16.0 opened all seven files read-only in an isolated instance. Row numbering, H quantities and P progress calculated correctly. The two extended workbooks had H totals of 486 and 510 with three cabinets and two pieces per row. Separate workbook checks verified the moved signature rows, merges and print areas.
- **Packaging.** `.\build-installer.ps1` and `.\Tests\InstallerValidation.ps1` passed for MSI 1.0.39 and DLL 1.0.39.0. The installer check reads package tables without installing.
- **Scope.** The temporary harnesses are outside the committed test suite. Inventor service checks and workbook checks ran separately. The installed Ribbon, interactive upgrade, Vault permissions and live thumbnail export remain untested in this release.

## Evidence record template

```text
API:
Inventor version:
Topic/member:
Exact C# signature (only after verification):
Applicable document/object context:
Source title and URL or installed file/topic:
Evidence status:
Compile command/result:
Inventor runtime test/result:
Limitations:
```
