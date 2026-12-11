# PDF Workbench Pro — Architecture & SDK Evaluation

## 1. Solution Architecture (10 Modules)

| Project | Target | Responsibility |
| :--- | :--- | :--- |
| `PDFWorkbench.Domain` | `net10.0` | Domain models, `IPdfEngine`, `ICloudStorageProvider`, repositories, typed exceptions |
| `PDFWorkbench.Security` | `net10.0-windows` | PDF magic-header & structure validation, path traversal guard, atomic safe-save, DPAPI encryption |
| `PDFWorkbench.PdfEngine` | `net10.0` | `OpenSourcePdfEngine` (PDFsharp + PdfPig + Tesseract + BouncyCastle) & `CommercialSdkAdapterBlueprint` |
| `PDFWorkbench.Cloud` | `net10.0-windows` | `OneDriveStorageProvider` (MSAL PKCE + DPAPI token cache + Microsoft Graph chunked transfer + eTag conflict detection) |
| `PDFWorkbench.Data` | `net10.0` | SQLite (`Microsoft.Data.Sqlite`) schema, Recent Documents, Local Library, Tagging, Recovery Snapshots, Version History |
| `PDFWorkbench.Infrastructure` | `net10.0-windows` | JSON Settings persistence, Workspace layout state, Autosave background service, Opt-in Offline AI Assistant |
| `PDFWorkbench.Application` | `net10.0` | `DocumentSessionService`, per-tab `UndoRedoManager`, `BatchProcessingService` |
| `PDFWorkbench.Presentation` | `net10.0-windows` | WPF MVVM UI, Ribbon, Multi-Tab Workspace, Dockable Left/Right Panels, Light & Dark themes, Dialogs |
| `PDFWorkbench.Tests` | `net10.0` | xUnit automated test suite (validation, engine ops, atomic save, SQLite repository, undo/redo, AI consent) |
| `PDFWorkbench.Installer` | Inno Setup 6 | `PDFWorkbenchPro-Setup-x64.iss` producing `PDFWorkbenchPro-Setup-x64.exe` |

## 2. PDF SDK Comparison Matrix

| Feature | Open-Source Baseline (`PDFsharp` + `PdfPig` + `Tesseract` + `PDFium`) | `iText 8/9` (AGPLv3 / Commercial) | `Syncfusion Essential PDF` (Commercial) | `Apryse (PDFTron) SDK` (Commercial) |
| :--- | :--- | :--- | :--- | :--- |
| Viewing / Fast Rendering | PDFium (Apache 2.0) | No native WPF viewer | Built-in WPF PdfViewer | High-perf WPF PDFViewCtrl |
| Page Management | Full (PDFsharp) | Full | Full | Full |
| True Content-Stream Text Edit | Not supported | Limited | Limited | Full reflowing text editor |
| Permanent Content Redaction | Not supported | Commercial add-on (`pdfSweep`) | Supported | Full native redaction |
| Office <-> PDF Conversion | External LibreOffice only | Limited | Office-to-PDF only | Native bidirectional (no Office needed) |
| OCR (Searchable PDF) | Tesseract (custom layer) | Commercial add-on | Tesseract wrapper | Native OCR module |
| PAdES Digital Signatures | Custom via BouncyCastle | Full | Full | Full (LTV / timestamping) |
| PDF/A & Accessibility | Not supported | Commercial | Partial | Full PDF/A & PDF/UA |
| Commercial Redistribution | Permissive (MIT/Apache 2.0) | Requires paid license (AGPL otherwise) | Paid per-developer / OEM license | Paid OEM commercial license |

## 3. Security & Data Protection Design

1. **Input Validation (`PdfInputValidator`)**: Rejects path traversal (`..`, invalid root paths), empty files, oversized inputs, and files missing the `%PDF-` signature before invoking any parser.
2. **Atomic Safe Save (`SafeFileSaveService`)**: Writes to a sibling temporary file, creates a `.bak` backup of the existing file, and performs an atomic `File.Replace` with automatic rollback on I/O errors.
3. **OneDrive Authentication (`OneDriveStorageProvider`)**: Uses Authorization Code + PKCE via the system browser (`MSAL`). Zero client secrets are stored. Tokens are encrypted at rest via Windows DPAPI (`MsalCacheHelper`).
4. **AI Privacy Gate (`OptionalAiAssistantService`)**: Disabled by default. Requires explicit user opt-in and never transmits documents to external endpoints without explicit approval; local extractive analysis runs 100% offline.
