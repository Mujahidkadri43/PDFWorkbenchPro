# PDF Workbench Pro

A modular, commercial-grade **Windows x64** PDF desktop application built on **C# / .NET 10 LTS / WPF / MVVM**, featuring an engine-agnostic `IPdfEngine` abstraction, native **Microsoft OneDrive (MSAL PKCE + Microsoft Graph)** cloud integration, **SQLite** local document library and crash recovery, strict security controls, and an **Inno Setup 6** Windows x64 installer (`PDFWorkbenchPro-Setup-x64.exe`).

## Prerequisites (Windows Build Machine)

1. **Windows 10 / Windows 11 (x64)**
2. **.NET 10 SDK** (`dotnet --version` >= `10.0.100`)
3. **Inno Setup 6** (for compiling `PDFWorkbenchPro-Setup-x64.exe`)
4. *(Optional)* **Tesseract `tessdata`** language packs (e.g., `eng.traineddata`) placed in `%LocalAppData%\PDFWorkbenchPro\tessdata\` for offline OCR.
5. *(Optional)* **Microsoft Entra ID (Azure AD) App Registration** (Public Client / Native Desktop, Redirect URI `http://localhost`, delegated permissions `User.Read` and `Files.ReadWrite`) for OneDrive sign-in. Configure your Client ID inside **Settings -> OneDrive** (zero secrets hardcoded).

## Quick Build & Packaging

Open PowerShell on your Windows x64 machine in the repository root and run:

```powershell
.\build-windows.ps1
```

This script automatically:
1. Restores all NuGet packages via Central Package Management (`Directory.Packages.props`).
2. Compiles all 9 C# projects in `Release` mode.
3. Executes the xUnit test suite (`tests/PDFWorkbench.Tests`).
4. Publishes a self-contained `win-x64` deployment.
5. Compiles `dist/PDFWorkbenchPro-Setup-x64.exe` using Inno Setup 6.

To sign the executable and installer with an Authenticode certificate:

```powershell
.\build-windows.ps1 -CertThumbprint "YOUR_CERT_SHA1_THUMBPRINT"
```

> **SmartScreen Disclosure**: Unsigned executables and installers are **not** guaranteed to bypass Windows Defender SmartScreen. Code-sign with an EV or trusted OV Authenticode certificate before public distribution.

## Engine Capabilities & Licensing Transparency

The default `OpenSourcePdfEngine` uses permissive open-source libraries (**PDFium** via **Docnet.Core** MIT/BSD-3-Clause for page rendering, **PDFsharp** MIT, **PdfPig** Apache 2.0, **Tesseract** Apache 2.0, **BouncyCastle** MIT) and provides real working support for:
- Viewing pages exactly as they appear (layout, fonts, and images), with page navigation and zoom; extracted text is available as an optional toggle
- Creating, opening, validating, and saving PDFs
- Page management (merge, split, extract, delete, reorder, rotate, duplicate, insert blank pages)
- Text extraction, in-document search, blank page detection, PDF-to-text, Images-to-PDF
- Watermarks, headers, footers, page numbering
- Password protection (AES/RC4), password removal, metadata editing & stripping
- Offline OCR via Tesseract (when `tessdata` language files are present)

Features that require a **commercial PDF SDK license** (true content-stream existing-text reflow editing, permanent content-stream redaction, native Office-to-PDF and PDF-to-Office conversion without Microsoft Office, PDF/A validation, and PAdES LTV signature validation) are explicitly isolated behind `IPdfEngine` and return structured `EngineCapabilityNotSupportedException` diagnostics rather than faking functionality with white-box overlays. See `ARCHITECTURE.md` and `LICENSING.md` for plugging in **Apryse SDK** or **Nutrient / GdPicture.NET**.
