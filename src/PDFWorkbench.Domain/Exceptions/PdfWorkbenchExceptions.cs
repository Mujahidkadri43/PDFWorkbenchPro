namespace PDFWorkbench.Domain.Exceptions;

public class PdfWorkbenchException : Exception
{
    public PdfWorkbenchException(string message) : base(message) { }
    public PdfWorkbenchException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class EngineCapabilityNotSupportedException : PdfWorkbenchException
{
    public string FeatureName { get; }
    public string LicensingGuidance { get; }

    public EngineCapabilityNotSupportedException(string featureName, string licensingGuidance)
        : base($"The active PDF engine does not support '{featureName}'. {licensingGuidance}")
    {
        FeatureName = featureName;
        LicensingGuidance = licensingGuidance;
    }
}

public sealed class PdfSecurityException : PdfWorkbenchException
{
    public PdfSecurityException(string message) : base(message) { }
    public PdfSecurityException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed class CloudConflictException : PdfWorkbenchException
{
    public string RemoteItemId { get; }
    public string ExpectedETag { get; }
    public string CurrentETag { get; }

    public CloudConflictException(string remoteItemId, string expectedETag, string currentETag)
        : base($"Cloud file '{remoteItemId}' was modified remotely (expected ETag '{expectedETag}', found '{currentETag}').")
    {
        RemoteItemId = remoteItemId;
        ExpectedETag = expectedETag;
        CurrentETag = currentETag;
    }
}

public sealed class CloudAuthenticationException : PdfWorkbenchException
{
    public CloudAuthenticationException(string message, Exception? inner = null)
        : base(message, inner ?? new Exception(message)) { }
}
