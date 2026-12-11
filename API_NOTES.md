# Inventor API notes for remaining G3 wiring

## Hole inspection and bolt counting · Inventor 2027

The inspection reads round through holes from leaf occurrences in the root assembly context. It uses `ComponentOccurrences.AllLeafOccurrences`, `ComponentOccurrence.OccurrencePath` and `ComponentOccurrence.SurfaceBodies`, then checks interior cylinder normals with `SurfaceEvaluator.GetNormalAtPoint(ref double[], ref double[])`. The reader follows connected coaxial faces and requires a round planar opening at each end. It converts coordinates to millimetres via `UnitsOfMeasure.ConvertUnits(double, object, object)`. Unsupported partial geometry is reported separately. Whole-assembly mode skips Content Center members. Ordinary imported parts have no reliable hardware classification and are still eligible. [Assembly B-Rep context](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ComponentOccurrence_SurfaceBodies.htm) · [Autodesk interior cylinder sample](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/Line_IsColinearTo_Sample.htm)

The matcher defaults to a **0.05 mm** tolerance, a **3 mm** search radius perpendicular to the shared axis and a **30 mm** limit between adjacent hole midpoints along that axis. Version 1.0.31 exposes all three values in the scan form and records the applied values in the report and CSV. It compares near-parallel axes within one degree. A three-plate position contributes one estimated bolt and checks the lateral difference between the two outer holes. Ambiguous and unmatched rows stay outside the bolt count.

`AssemblyDocument.CreateHighlightSet()` creates the add-in's transient viewport colors. `HighlightSet.AddItem(object)` receives occurrence-context rim edges. **Clear inspection colors** calls `HighlightSet.Delete()` on the sets owned by this session. The explicit Model State action uses `ModelState.Copy(string)` and `Activate()`. A Model State attribute marks copies created by the add-in. Reports and edge references are invalidated after switching Model States or changing geometry. The command does not save the Assembly. [HighlightSet](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/HighlightSet.htm) · [ModelState.Copy](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ModelState_Copy.htm) · [ModelState.AttributeSets](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ModelState_AttributeSets.htm)

C# event delegates for `OnActivateDocument`, `OnCloseDocument`, `OnActivateModelState` and `DocumentEvents.OnChange` use `out HandlingCodeEnum` as the last parameter in installed interop `31.20.33400.0`. The three application/model-state callbacks receive `Inventor._Document`. Signatures were verified against Autodesk's installed assembly and compiled with the add-in. [Document activation](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ApplicationEvents_OnActivateDocument.htm) · [Model State activation](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/ModelStateEvents_OnActivateModelState.htm)

Validation for 1.0.30 used Inventor 2027.2 through an isolated COM smoke test with three synthetic 3 mm plates spaced 5 mm center-to-center. Selecting two plates produced one unique aligned pair. Full inspection produced two adjacent pairs, one three-plate bolt, one unmatched hole and a measured lateral offset of 0.20 mm. Inventor accepted the rim-edge highlights, cleared them with the report closed, and created, activated and reused the marked `KiemTraLo` Model State. Clearing colors preserved the report and active state. The smoke test invoked the add-in command classes from a separate STA process. It did not install the MSI or exercise a persisted Ribbon in the user's Inventor profile.

## Assembly selection

Autodesk Support states that assembly selection belongs to the top-level assembly document, even when a subassembly is being edited in-place; the example reads `ThisApplication.ActiveDocument.SelectSet.Count` rather than the edited component's `SelectSet`. This confirms the correct document context for a future selected-occurrence implementation, but this note does **not** verify the C# `SelectSet.Item` projection or the runtime type returned for a selected occurrence. Do not add that loop until those signatures are verified against the installed Inventor 2027 interop/API Help.

Source: [Autodesk Support — SelectSet is empty on edited components in an Inventor assembly when using the API](https://www.autodesk.com/support/technical/article/caas/sfdcarticles/sfdcarticles/SelectSet-is-empty-on-edited-components-in-an-Inventor-assembly-when-using-the-API.html), accessed 2026-11-03.

## Part save event

The Inventor 2027 API index records `DocumentEvents.OnSave(EventTimingEnum BeforeOrAfter, NameValueMap Context, ref HandlingCodeEnum HandlingCode)` and links to Autodesk Help. The add-in still does not subscribe to `OnSave`; automatic metadata updates during user saves remain a separate feature and require host-runtime validation.

Sources: [Skill/api/API_INDEX.md](./Skill/api/API_INDEX.md), row `Inventor.DocumentEvents`; [Skill/references/events.md](./Skill/references/events.md).

## Ribbon reset event

The add-in subscribes to `UserInterfaceEventsSink_Event.OnResetRibbonInterface` and recreates only missing add-in tabs. Its C# event handler is `void Handler(NameValueMap Context)`. The signature was confirmed from the installed Inventor 2027 interop assembly (`31.10.26700.0`) and `Autodesk.Inventor.Interop.xml`, member `M:Inventor.UserInterfaceEvents.OnResetRibbonInterface(Inventor.NameValueMap)`. The callback is detached during add-in deactivation.

Source: [Autodesk Inventor 2027 — UserInterfaceEvents.OnResetRibbonInterface](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/UserInterfaceEvents_OnResetRibbonInterface.htm). Reference and compile verification do not imply that Ribbon reset behavior has been runtime-tested in Inventor.

## Flat-pattern DXF layer styling

The Inventor 2027 `DataIO.WriteDataToFile` flat-pattern DXF options accept per-layer keys in the form `{LayerArgument}Color=R;G;B`, `{LayerArgument}LineType=<LineTypeEnum value>`, and `{LayerArgument}LineWeight=<double in centimeters>`. The exporter targets `AcadVersion=2010` so MTEXT-capable files use a single DXF version. Layer colors are applied during post-processing; line-type options are omitted because production exports previously failed when they were enabled.

The `InvisibleLayers` option is a semicolon-separated list of layer names. The 2010 option string includes the same layer mappings and hidden-layer list for each DataIO provider. Because Inventor can still write a named layer record into the DXF table, post-processing also removes entities on unchecked layers from `ENTITIES` and `BLOCKS` (while retaining block delimiters) and removes their `LAYER` table records. This cleanup is covered by DXF fixture tests; final output still requires an Inventor 2027 export and CAD-open check.

The DXF merger copies entities from multiple independently exported files. Each source reuses its own handle space, so copied entity handles are reassigned, handle-valued entity references are remapped within that source, missing handles are added to generated labels, and `$HANDSEED` is advanced past all identifiers. Existing base-file LAYER/STYLE handles are preserved because other DXF objects may reference them; missing symbol-record handles are allocated, and added layer records from later sources receive fresh handles. Layer-record identity handles are excluded when comparing layer definitions; only actual definition differences are reported, as one concise summary.

`IV_MARK_SURFACE` is a user-requested visibility option: when disabled, its name is added to `InvisibleLayers`; when enabled, it is omitted from that list. The Autodesk sample verifies the option syntax, not that every Inventor document produces this exact layer. Confirm the layer name and visibility in Inventor 2027 before release.

The production option string omits line types: the recorded assembly test showed all 60 parts failing the first `LineType` attempt before succeeding with options without `LineType`. Omitting the known-failing option avoids repeating that failure. The user has confirmed a successful Inventor 2027 run; host regression should be repeated when changing DXF export behavior.

Sources: [Autodesk Inventor 2027 — WriteFlatPatternAsDXF sample](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/WriteFlatPatternAsDXF_Sample.htm), [Autodesk Inventor 2027 — LineTypeEnum](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/LineTypeEnum.htm), [Autodesk Inventor 2027 — DataIO.WriteDataToFile](https://help.autodesk.com/cloudhelp/2027/ENU/Inventor-API/files/DataIO_WriteDataToFile.htm).
