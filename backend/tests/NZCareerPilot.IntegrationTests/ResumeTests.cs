using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using NZCareerPilot.Application.Resumes;
using NZCareerPilot.Domain.Resumes;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace NZCareerPilot.IntegrationTests;

public partial class JobsApiTests
{
    private const string Resumes = "/api/v1/resumes";
    private const string Versions = "/api/v1/resume-versions";

    private static byte[] WordFile()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            using (var types = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open()))
                types.Write("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"/>""");
            using var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
            writer.Write("""
                <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
                <w:p><w:r><w:t>EDUCATION</w:t></w:r></w:p><w:p><w:r><w:t>BSc</w:t></w:r></w:p>
                <w:p><w:r><w:t>Work experience</w:t></w:r></w:p><w:p><w:r><w:t>Intern</w:t></w:r></w:p>
                <w:p><w:r><w:t>项目经历：课程管理</w:t></w:r></w:p>
                <w:p><w:r><w:t>Technical skills: </w:t></w:r><w:r><w:t>C#, SQL</w:t></w:r></w:p>
                </w:body></w:document>
                """);
        }
        return stream.ToArray();
    }

    private static byte[] PdfFile(bool blank = false)
    {
        using var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(595, 842);
        if (!blank) page.AddText("Skills: React, TypeScript", 12, new PdfPoint(40, 780), font);
        return builder.Build();
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, string path, string name, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", name);
        return await client.PostAsync(path, form);
    }

    [Fact]
    public async Task UploadReviewAndDeleteArePrivateAndPreserveVersionHistory()
    {
        using var app = CreateApp();
        using var alice = Login(app);
        using var bob = Login(app);
        using var guest = app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(Resumes)).StatusCode);
        var result = await Upload(alice, Resumes, "Graduate.docx", WordFile());
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var first = await result.Content.ReadFromJsonAsync<ResumeVersion>();
        Assert.NotNull(first);
        Assert.Equal(("BSc", "Intern", "课程管理", "C#, SQL"), (first.Education, first.Experience, first.Projects, first.Skills));
        var path = $"{Resumes}/{first.ResumeId}";
        var history = path + "/versions";
        var version = $"{Versions}/{first.Id}";
        var review = new ResumeReview("BSc", "Intern", "Project", "C#");
        Assert.Empty((await bob.GetFromJsonAsync<ResumeSummary[]>(Resumes))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync(version)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync(history)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Upload(bob, history, "CV.docx", WordFile())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutAsJsonAsync(version + "/review", review)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync(path)).StatusCode);
        (await alice.PutAsJsonAsync(version + "/review", review)).EnsureSuccessStatusCode();
        var second = await Upload(alice, history, "CV.pdf", PdfFile());
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal("React, TypeScript", (await second.Content.ReadFromJsonAsync<ResumeVersion>())!.Skills);
        var previous = await alice.GetFromJsonAsync<ResumeVersion>(version);
        Assert.Equal("C#", previous!.Skills);
        Assert.Contains("C#, SQL", previous.OriginalText);
        Assert.NotNull(previous.ReviewedAt);
        var versions = await alice.GetFromJsonAsync<VersionSummary[]>(history);
        Assert.Equal(new[] { 2, 1 }, versions!.Select(v => v.Number));
        Assert.Equal(2, Assert.Single((await alice.GetFromJsonAsync<ResumeSummary[]>(Resumes))!).LatestVersion);
        Assert.Equal(HttpStatusCode.NoContent, (await alice.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync(version)).StatusCode);
        Assert.Empty((await alice.GetFromJsonAsync<ResumeSummary[]>(Resumes))!);
    }

    [Fact]
    public async Task UnreadableDocumentsDoNotCreateRecords()
    {
        using var app = CreateApp();
        using var user = Login(app);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Upload(user, Resumes, "mismatch.pdf", WordFile())).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Upload(user, Resumes, "scan.pdf", PdfFile(true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(user, Resumes, "empty.docx", [])).StatusCode);
        Assert.Empty((await user.GetFromJsonAsync<ResumeSummary[]>(Resumes))!);
    }
}
