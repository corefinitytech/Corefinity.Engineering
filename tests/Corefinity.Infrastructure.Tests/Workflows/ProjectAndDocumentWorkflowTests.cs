using System.Security.Cryptography;
using System.Text;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Application.Documents;
using Corefinity.Application.Projects;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

using Microsoft.Extensions.DependencyInjection;

namespace Corefinity.Infrastructure.Tests.Workflows;

public sealed class ProjectAndDocumentWorkflowTests : IAsyncLifetime
{
    private TestHost _host = null!;

    public async ValueTask InitializeAsync() => _host = await TestHost.StartAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Task<ProjectSummary> CreateProjectAsync(string code = "QA-1") =>
        _host.RunAsync<IProjectService, ProjectSummary>(s => s.CreateAsync(new CreateProjectRequest(code, "Tower A", null, "Client"), CancellationToken.None));

    private Task<DocumentSummary> RegisterAsync(ProjectId projectId, string path, string? label = null) =>
        _host.RunAsync<IDocumentService, DocumentSummary>(s => s.RegisterAsync(new RegisterDocumentRequest(projectId, path, null, label), CancellationToken.None));

    [Fact]
    public async Task CreatedProject_IsPersistedAndListed_WithHistory()
    {
        var created = await CreateProjectAsync();

        var list = await _host.RunAsync<IProjectService, IReadOnlyList<ProjectSummary>>(s => s.ListAsync(CancellationToken.None));
        var history = await _host.RunAsync<IProjectService, IReadOnlyList<AuditEntry>>(s => s.GetHistoryAsync(created.Id, 10, CancellationToken.None));

        Assert.Equal("QA-1", Assert.Single(list).Code);
        Assert.Equal("project.created", Assert.Single(history).EventType);
        Assert.Equal(Environment.UserName, history[0].Actor.Split('\\')[^1]);
    }

    [Fact]
    public async Task DuplicateProjectCode_IsRejected()
    {
        await CreateProjectAsync("QA-1");

        var error = await Assert.ThrowsAsync<DomainException>(() => CreateProjectAsync("qa-1"));
        Assert.Contains("already exists", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RegisterDocument_StoresReadOnlyCopy_WithMatchingHash()
    {
        var project = await CreateProjectAsync();
        var content = "Tag,Type\nAHU-01,Air Handling Unit\n";
        var path = _host.WriteInput("Equipment Schedule.csv", content);

        var document = await RegisterAsync(project.Id, path, "C01");

        Assert.Equal("Equipment Schedule", document.Title);
        Assert.Equal(DocumentFormat.Csv, document.Format);
        var revision = Assert.Single(document.Revisions);
        Assert.Equal(1, revision.Number);
        Assert.Equal("C01", revision.Label);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content))), revision.ContentHash);

        await using var scope = _host.Provider.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IDocumentFileStore>();
        var loaded = await _host.RunAsync<IDocumentRepository, Document?>(r => r.FindAsync(document.Id, CancellationToken.None));
        var storageReference = loaded!.Revisions[0].StorageReference;
        await using (var stored = store.OpenRead(storageReference))
        using (var reader = new StreamReader(stored))
        {
            Assert.Equal(content, await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        var storedPath = Path.Combine(_host.Root, "Projects", storageReference.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.GetAttributes(storedPath).HasFlag(FileAttributes.ReadOnly));

        // Editing the user's original afterwards does not affect the imported revision.
        File.WriteAllText(path, "changed");
        Assert.Equal(content, File.ReadAllText(storedPath));
    }

    [Fact]
    public async Task NewRevision_IsAdded_AndIdenticalContentIsRejectedWithoutLeavingFiles()
    {
        var project = await CreateProjectAsync();
        var document = await RegisterAsync(project.Id, _host.WriteInput("schedule.csv", "a,b\n1,2\n"));

        var updated = await _host.RunAsync<IDocumentService, DocumentSummary>(s =>
            s.AddRevisionAsync(new AddRevisionRequest(document.Id, _host.WriteInput("schedule-v2.csv", "a,b\n1,3\n"), "C02"), CancellationToken.None));
        Assert.Equal([1, 2], updated.Revisions.Select(r => r.Number));

        var filesBefore = Directory.GetFiles(Path.Combine(_host.Root, "Projects"), "*", SearchOption.AllDirectories).Length;
        var error = await Assert.ThrowsAsync<DomainException>(() => _host.RunAsync<IDocumentService, DocumentSummary>(s =>
            s.AddRevisionAsync(new AddRevisionRequest(document.Id, _host.WriteInput("copy.csv", "a,b\n1,2\n"), null), CancellationToken.None)));

        Assert.Contains("identical to revision 1", error.Message, StringComparison.Ordinal);
        Assert.Equal(filesBefore, Directory.GetFiles(Path.Combine(_host.Root, "Projects"), "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task RenamedFile_WithWrongContent_IsRejected()
    {
        var project = await CreateProjectAsync();
        var path = _host.WriteInput("schedule.xlsx", "this is not a zip package");

        var error = await Assert.ThrowsAsync<InputFileException>(() => RegisterAsync(project.Id, path));
        Assert.Contains("not a valid XLSX", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingOrRelativePath_IsRejected()
    {
        var project = await CreateProjectAsync();

        await Assert.ThrowsAsync<InputFileException>(() => RegisterAsync(project.Id, Path.Combine(_host.InputsPath, "missing.csv")));
        await Assert.ThrowsAsync<InputFileException>(() => RegisterAsync(project.Id, "relative.csv"));
    }

    [Fact]
    public async Task ArchivedProject_RejectsNewDocuments()
    {
        var project = await CreateProjectAsync();
        await _host.RunAsync<IProjectService, ProjectSummary>(s => s.ArchiveAsync(project.Id, CancellationToken.None));

        await Assert.ThrowsAsync<DomainException>(() => RegisterAsync(project.Id, _host.WriteInput("a.csv", "x")));
    }

    [Fact]
    public async Task Import_IsAudited()
    {
        var project = await CreateProjectAsync();
        await RegisterAsync(project.Id, _host.WriteInput("a.csv", "x,y"));

        var history = await _host.RunAsync<IProjectService, IReadOnlyList<AuditEntry>>(s => s.GetHistoryAsync(project.Id, 10, CancellationToken.None));
        Assert.Contains(history, e => e.EventType == "document.registered" && e.Summary.Contains("SHA-256", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("normal.csv", "normal.csv")]
    [InlineData("CON.csv", "file_CON.csv")]
    [InlineData("a:b?.csv", "a_b_.csv")]
    [InlineData("trailing. ", "trailing")]
    public void StoredFileNames_AreSanitised(string input, string expected) =>
        Assert.Equal(expected, FileStorage.LocalDocumentFileStore.SanitizeFileName(input));
}
