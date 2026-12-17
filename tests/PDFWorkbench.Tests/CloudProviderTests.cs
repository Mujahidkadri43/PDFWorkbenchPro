using System.Text.Json;
using PDFWorkbench.Cloud;
using PDFWorkbench.Cloud.OAuth;
using PDFWorkbench.Application.Services;
using Xunit;

namespace PDFWorkbench.Tests;

public sealed class CloudProviderTests
{
    [Fact]
    public void Pkce_ChallengeMatchesRfc7636Vector()
    {
        // RFC 7636 Appendix B test vector.
        const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
            Pkce.CreateCodeChallenge(verifier));
    }

    [Fact]
    public void Pkce_VerifierAndStateAreUrlSafe()
    {
        foreach (var value in new[] { Pkce.CreateCodeVerifier(), Pkce.CreateState() })
        {
            Assert.DoesNotContain('+', value);
            Assert.DoesNotContain('/', value);
            Assert.DoesNotContain('=', value);
            Assert.True(value.Length >= 22);
        }
    }

    [Fact]
    public void GoogleAuthUrl_ContainsPkceOfflineAndDriveScope()
    {
        var url = Pkce.BuildGoogleAuthorizationUrl(
            "client123", "http://127.0.0.1:54321/",
            ["openid", "email", "https://www.googleapis.com/auth/drive"],
            "challengeABC", "stateXYZ");
        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", url);
        Assert.Contains("client_id=client123", url);
        Assert.Contains("redirect_uri=http%3A%2F%2F127.0.0.1%3A54321%2F", url);
        Assert.Contains("code_challenge=challengeABC", url);
        Assert.Contains("code_challenge_method=S256", url);
        Assert.Contains("access_type=offline", url);
        Assert.Contains("auth%2Fdrive", url);
        Assert.Contains("state=stateXYZ", url);
    }

    [Fact]
    public void DropboxAuthUrl_ContainsPkceOfflineScopesAndFixedRedirect()
    {
        var url = Pkce.BuildDropboxAuthorizationUrl(
            "appkey123", "http://localhost:53682/",
            ["account_info.read", "files.content.read", "files.content.write"],
            "challengeABC", "stateXYZ");
        Assert.StartsWith("https://www.dropbox.com/oauth2/authorize?", url);
        Assert.Contains("client_id=appkey123", url);
        Assert.Contains("redirect_uri=http%3A%2F%2Flocalhost%3A53682%2F", url);
        Assert.Contains("token_access_type=offline", url);
        Assert.Contains("files.content.write", url);
        Assert.Contains("code_challenge_method=S256", url);
    }

    [Fact]
    public void GoogleMapping_FolderAndPdf()
    {
        using var folderDoc = JsonDocument.Parse(
            """{"id":"f1","name":"Drawings","mimeType":"application/vnd.google-apps.folder","modifiedTime":"2026-12-01T10:00:00Z"}""");
        var folder = CloudItemMapping.FromGoogleDriveFile(folderDoc.RootElement);
        Assert.True(folder.IsFolder);
        Assert.False(folder.IsPdf);

        using var pdfDoc = JsonDocument.Parse(
            """{"id":"p1","name":"A1-Plan.pdf","mimeType":"application/pdf","size":"2048000","modifiedTime":"2026-12-02T10:00:00Z","md5Checksum":"abc123"}""");
        var pdf = CloudItemMapping.FromGoogleDriveFile(pdfDoc.RootElement);
        Assert.False(pdf.IsFolder);
        Assert.True(pdf.IsPdf);
        Assert.Equal(2048000, pdf.SizeBytes);
        Assert.Equal("abc123", pdf.ETag);
        Assert.Equal("2.0 MB", pdf.SizeDisplay);
    }

    [Fact]
    public void DropboxMapping_FolderAndPdf()
    {
        using var folderDoc = JsonDocument.Parse(
            """{".tag":"folder","id":"id:f1","name":"Projects","path_display":"/Projects"}""");
        var folder = CloudItemMapping.FromDropboxEntry(folderDoc.RootElement);
        Assert.True(folder.IsFolder);
        Assert.Equal("/Projects", folder.Path);

        using var pdfDoc = JsonDocument.Parse(
            """{".tag":"file","id":"id:p1","name":"Detail.pdf","path_display":"/Projects/Detail.pdf","size":512000,"server_modified":"2026-12-03T10:00:00Z","rev":"0123abc"}""");
        var pdf = CloudItemMapping.FromDropboxEntry(pdfDoc.RootElement);
        Assert.True(pdf.IsPdf);
        Assert.Equal(512000, pdf.SizeBytes);
        Assert.Equal("0123abc", pdf.ETag);
        Assert.Equal("/Projects", pdf.ParentPath);
    }

    [Fact]
    public void ParsePageRangesAndList_ClampToDocument()
    {
        var ranges = PageRangeParser.ParseRanges("1-3, 5, 8-99", totalPages: 10);
        Assert.Equal([(1, 3), (5, 5), (8, 10)], ranges);
        Assert.Equal([1, 2, 3, 5], PageRangeParser.ParsePageList("1-3,5,5", totalPages: 10));
        Assert.Empty(PageRangeParser.ParseRanges("abc", totalPages: 10));
    }
}
