using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.FileSystem;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class ProfileUndoTests
{
    [Fact]
    public async Task Profile_update_operation_restores_previous_snapshot()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "Project");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Project");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);
        var project = Assert.Single(await repository.GetProjectsAsync());
        var before = System.Text.Json.JsonSerializer.Serialize(project.Profile);
        project.Profile.ManualDescription = "changed";
        await repository.SaveProfileAsync(project.Profile);
        var operation = new FileOperationRecord
        {
            Id = Guid.NewGuid(),
            Kind = FileOperationKind.ProfileUpdate,
            ProjectId = project.Id,
            SourcePath = project.Path,
            CreatedAt = DateTimeOffset.Now,
            IsUndoable = true,
            DetailsJson = before
        };

        var coordinator = new ProjectFileOperationCoordinator(
            repository,
            new FakeProjectFileService(directory.CreateDirectory("quarantine")));
        await coordinator.UndoAsync(operation);

        var restored = Assert.Single(await repository.GetProjectsAsync());
        Assert.NotEqual("changed", restored.Profile.ManualDescription);
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Profile_update_operation_rejects_conflicting_current_values()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "Project");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Project");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);
        var project = Assert.Single(await repository.GetProjectsAsync());
        var before = System.Text.Json.JsonSerializer.Serialize(project.Profile);
        project.Profile.ManualDescription = "changed";
        await repository.SaveProfileAsync(project.Profile);
        var after = System.Text.Json.JsonSerializer.Serialize(project.Profile);
        var operation = new FileOperationRecord
        {
            Id = Guid.NewGuid(),
            Kind = FileOperationKind.ProfileUpdate,
            ProjectId = project.Id,
            SourcePath = project.Path,
            CreatedAt = DateTimeOffset.Now,
            IsUndoable = true,
            DetailsJson = System.Text.Json.JsonSerializer.Serialize(new ProfileOperationSnapshot
            {
                BeforeJson = before,
                AfterJson = after
            })
        };
        project.Profile.ManualDescription = "changed again";
        await repository.SaveProfileAsync(project.Profile);

        var coordinator = new ProjectFileOperationCoordinator(
            repository,
            new FakeProjectFileService(directory.CreateDirectory("quarantine")));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => coordinator.UndoAsync(operation));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Profile_update_operation_accepts_new_snapshot_format()
    {
        using var directory = new TestDirectory();
        var databasePath = Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "Project");
        File.WriteAllText(Path.Combine(projectPath, "README.md"), "# Project");
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = await repository.GetIgnoreRulesAsync();
        var scan = await new ProjectScanner(new GitInfoReader()).ScanRootAsync(root, rules);
        await repository.SaveScanAsync(scan);
        var project = Assert.Single(await repository.GetProjectsAsync());
        var before = System.Text.Json.JsonSerializer.Serialize(project.Profile);
        project.Profile.ManualDescription = "changed";
        await repository.SaveProfileAsync(project.Profile);
        var after = System.Text.Json.JsonSerializer.Serialize(project.Profile);
        var operation = new FileOperationRecord
        {
            Id = Guid.NewGuid(),
            Kind = FileOperationKind.ProfileUpdate,
            ProjectId = project.Id,
            SourcePath = project.Path,
            CreatedAt = DateTimeOffset.Now,
            IsUndoable = true,
            DetailsJson = System.Text.Json.JsonSerializer.Serialize(new ProfileOperationSnapshot
            {
                BeforeJson = before,
                AfterJson = after
            })
        };

        var coordinator = new ProjectFileOperationCoordinator(
            repository,
            new FakeProjectFileService(directory.CreateDirectory("quarantine")));
        await coordinator.UndoAsync(operation);

        var restored = Assert.Single(await repository.GetProjectsAsync());
        Assert.NotEqual("changed", restored.Profile.ManualDescription);
        SqliteConnection.ClearAllPools();
    }

    private sealed class FakeProjectFileService(string root) : IProjectFileService
    {
        public Task<string> RenameAsync(string path, string newName, CancellationToken cancellationToken = default) =>
            Task.FromResult(Path.Combine(Path.GetDirectoryName(path) ?? root, newName));
        public Task<string> MoveAsync(string path, string destinationDirectory, CancellationToken cancellationToken = default) =>
            Task.FromResult(Path.Combine(destinationDirectory, Path.GetFileName(path)));
        public Task DeleteToRecycleBinAsync(string path, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task RestoreFromRecycleBinAsync(string originalPath, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
