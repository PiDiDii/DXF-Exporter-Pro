# BOM export in Inventor 2027

## Command and selection

`ExportBomCommand` opens a modal `BomForm`. On first display and on explicit reload it calls `DxfExportServiceImplementation.ReadFilterRows` once. The command owns the returned batch until the dialog closes. Each saved sheet-metal part is keyed by file path. Repeated occurrences increment the quantity. The form receives plain rows and warnings.

`BomSelection` filters, sorts and checks these rows in memory. Material, numeric thickness and production stage each accept multiple choices. A row must match all active filters and the text search. The search covers Part Number, detail name and filename. Check state is keyed by path and survives filter changes. Export uses only checked, visible rows in the displayed order. The initial state and reload select all and discard previous filters.

`ReadBomSizes` reads existing flat-pattern dimensions on demand. Preview targets the visible list. Export targets the chosen rows only if the size column is enabled. The batch caches both dimensions and failure messages until reload. Preview never removes rows from the batch. No flat pattern is created and no source document is saved.

## Assembly assignments

`BomAssemblyService` reads Project and Stock Number from the root assembly. Each dialog works on a draft `BomStages` catalog with stable IDs. A part may have multiple memberships, shared by every occurrence of that file in the same assembly. Paths are relative to the assembly directory where possible. Renaming an individual file can require reassignment. Absent and suppressed parts retain their memberships. The catalog dialog warns before deleting an assigned stage.

Only **Áp dụng công đoạn** calls the service to update the assembly attribute. It checks for concurrent changes, modifiability and a read-only file, then verifies the stored value. Saving the assembly remains an explicit Inventor action. Exporting from a draft leaves the dialog open. Standalone part export does not read or write assembly metadata.

`BomGrouping` starts from the unique checked rows. A single workbook retains each row once. Split export expands the selected stage memberships, retaining the entire occurrence quantity per stage. It then optionally groups by material and thickness, using the same normalization as the filters. A stage filter limits which memberships produce workbooks. Unassigned parts get a separate group. The preview counts physical totals from the original selection.

## Excel settings and output

Schema 3 in `BomExportSettingsStore` preserves existing column settings. For the recognized order template, migration enables D2, J2, R2 and moves the image mapping from P to Q when available. Other old templates leave the three new addresses disabled. The form lets the operator override the order and quantity for the export alone. The source document stem and optional date remain separate from Project.

`BomExportBatch.Prepare` freezes each output through `BomTemplateWriter.PrepareOutput`. It checks mappings, header addresses, row counts, sanitized filename collisions, file locks and overwrite consent before export reads dimensions or thumbnails. A destination matching the template stops the batch. The writer compares file length and timestamps again before replacing a file.

`BomServiceImplementation.ExportSelected` streams rows to `WritePrepared` synchronously on the Inventor STA. The selected part references are reused for images. The compatibility entry point `IBomService.Export` can also work with plain rows. Its fallback indexes open documents once, opens missing files invisibly if necessary and closes only documents it opened. Image or size issues are reported through `Errors`.

ClosedXML starts from the original template for each group. Dimensions use `length x width x thickness` with a decimal comma. The main template has formulas in A/H/P from row 5 through 84. To avoid rewriting invalid imported names, the writer moves the signature rows, copies the last formula row and adjusts the print area when extra rows are needed. Each workbook is saved to a temporary file and published after a final cancellation check. On cancellation or failure, completed workbooks remain available and the result lists unfinished files.

See [Inventor API verification](./Skill/references/API_VERIFICATION.md) and [release checklist](./RELEASE_CHECKLIST.md).
