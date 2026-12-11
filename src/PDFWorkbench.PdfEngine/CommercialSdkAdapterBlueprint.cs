namespace PDFWorkbench.PdfEngine;

/// <summary>
/// Architectural reference for plugging a commercial PDF SDK (e.g., Apryse / PDFTron or Nutrient / GdPicture.NET)
/// into IPdfEngine once a redistribution license is acquired.
/// Register the commercial implementation in App.xaml.cs in place of OpenSourcePdfEngine.
/// </summary>
public static class CommercialSdkAdapterBlueprint
{
    public const string RecommendedSdk = "Apryse (PDFTron) .NET SDK or Nutrient (GdPicture.NET)";
}
