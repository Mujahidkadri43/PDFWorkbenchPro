# Third-Party Licensing & Redistribution Notice

| Package | License | Commercial Redistribution Notes |
| :--- | :--- | :--- |
| `Microsoft.Extensions.*` | MIT | Permissive; retain copyright notice |
| `Microsoft.Data.Sqlite` | MIT | Permissive; bundles SQLite (Public Domain) |
| `CommunityToolkit.Mvvm` | MIT | Permissive |
| `Microsoft.Identity.Client` (MSAL) | MIT | Permissive |
| `Microsoft.Graph` | MIT | Permissive |
| `PDFsharp` | MIT | Permissive |
| `Docnet.Core` (bundles PDFium) | MIT / BSD-3-Clause | Permissive; retain PDFium copyright notice |
| `UglyToad.PdfPig` | Apache-2.0 | Permissive; retain NOTICE file |
| `Tesseract` (.NET wrapper) | Apache-2.0 | Permissive; Tesseract engine is Apache-2.0 |
| `BouncyCastle.Cryptography` | MIT | Permissive |
| `xUnit` / `Moq` (Tests only) | Apache-2.0 / BSD-3 | Test-only dependencies; not shipped in installer |

**Commercial SDK Notice**: No proprietary or AGPL-licensed SDK binaries (such as Apryse, iText, Syncfusion, or Adobe libraries) are bundled in this repository. To activate commercial-only features in `CommercialSdkAdapterBlueprint.cs`, obtain an appropriate redistribution license from the SDK vendor and inject the licensed adapter via DI in `App.xaml.cs`.
