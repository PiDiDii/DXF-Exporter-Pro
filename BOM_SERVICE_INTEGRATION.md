# BOM export in Inventor 2027

## Command and selection

`ExportBomCommand` opens a modal `BomForm`. On first display and on explicit reload it calls `DxfExportServiceImplementation.ReadFilterRows` once. The command owns the returned batch until the dialog closes. Each saved sheet-metal part is keyed by file path. Repeated occurrences increment the quantity. The form receives plain rows and warnings.

`BomSelection` filters, sorts and checks these rows in memory. Material and numeric thickness each accept multiple choices. A row must match both filters and the text search. The search covers Part Number, detail name and filename. Check state is keyed by path and survives filter changes. Export uses only checked, visible rows in the displayed order. The initial state and reload select all and discard previous filters.

`ReadBomSizes` reads existing flat-pattern dimensions on demand. Preview targets the visible list. Export targets the chosen rows only if the size column is enabled. The batch caches both dimensions and failure messages until reload. Preview never removes rows from the batch. No flat pattern is created and no source document is saved.

## Excel settings and output

The Excel tab still reads and writes the established `BomExportSettings` JSON. Project name and export date are optional A1-style addresses. The image checkbox and image mapping control the same option. Search terms, filters and check state are local to one invocation.

`BomTemplateWriter.PrepareOutput` checks mappings, header addresses, row count, paths and overwrite consent before export reads dimensions or thumbnails. It freezes the target name `BOM_<document stem>_dd-MM-yy.xlsx` and the enabled column numbers. If the destination matches the template, export stops. If an existing file changes after consent, the writer checks length and timestamps before replacing it.

`BomServiceImplementation.ExportSelected` streams rows to `WritePrepared` synchronously on the Inventor STA. The selected part references are reused for images. The compatibility entry point `IBomService.Export` can also work with plain rows. Its fallback indexes open documents once, opens missing files invisibly if necessary and closes only documents it opened. Image or size issues are reported through `Errors`.

ClosedXML writes one workbook, preserving the other sheets and unmapped cells. The first sheet gets the selected fields, consecutive numbering, the source document stem and the optional date in `dd/MM/yyyy`. Dimensions use `length x width x thickness` with a decimal comma. The progress form throttles repainting and accepts cancellation between rows. A synchronous save writes to a temporary file in the output directory. A final cancellation check runs before publishing the workbook.

See [Inventor API verification](./Skill/references/API_VERIFICATION.md) and [release checklist](./RELEASE_CHECKLIST.md).
