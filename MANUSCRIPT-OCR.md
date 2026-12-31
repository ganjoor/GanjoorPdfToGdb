# Manuscript OCR mode (opt-in)

This patch is based on the provided GanjoorPdfToGdb-main.zip snapshot.
Apply the files at the same relative paths from the repository root.
It does not replace MainForm.cs or project build settings.

## Pdf2Gdb Studio

1. Open Advanced settings (تنظیمات پیشرفته).
2. Set `ManuscriptMode = True`, `ManuscriptImageMaxSide = 2500` and `ManuscriptJpegQuality = 95` (0 = lossless PNG).
3. For books mixing prose and verse, enable the existing prose checkbox in the main window.
4. For a test with an unusually slow model, set `RequestTimeoutSeconds = 600`
   and `MaxRetries = 1`. A server/provider timeout can still occur independently.
5. Choose a fresh output folder for a different source PDF. Test pages 4–6 first
   for AYASOFYA3168.pdf. To compare models, select the other model and run the same range.
   Manuscript cache paths are specific to model, endpoint, prose selection and render settings.
6. If needed, use a separately split PDF with one manuscript page per PDF page;
   note that the sidecar then references the split PDF's page numbers, not the original PDF.

The new prompt understands right-to-left spreads, rubrication, manuscript margins,
chapter levels, Arabic quotations, and explicit [ناخوانا] spans. It asks for faithful
transcription rather than repair from memory and reports uncertain blocks in the report.
Cross-page prose keeps its source-page index instead of merging into the previous row.
Color is preserved in manuscript scans; the maximum long edge is controlled by Poppler
(set the max to 0 to use RenderDpi without a cap). This is separate from the provider's
own image resizing. High-quality JPEG (95) reduces request size; choose PNG (0) for lossless images. Manuscript mode treats margin notes individually and ignores the
printed-book strict bottom-footnote boundary. Non-manuscript mode keeps the previous
prompts, grayscale rendering, cache paths and footnote processing.

## Validation

Run these commands from the repository root using the .NET 10 SDK:

    dotnet build GanjoorPdfToGdb.slnx
    dotnet run --project tools/ManuscriptSmokeTests

The smoke tests are offline and need no API key. Real OCR quality still requires
comparing the same source pages under the targeted model and prompt.
