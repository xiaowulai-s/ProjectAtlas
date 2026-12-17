using Microsoft.Data.Sqlite;
using ProjectAtlas.Core.Domain;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.FileSystem;
using ProjectAtlas.Infrastructure.Scanning;

namespace ProjectAtlas.Tests;

public sealed class FileOperationsTests
{
    [Fact]
    public async Task Renames_and_moves_a_folder()
    {
        using var directory = new TestDirectory();
        var source = directory.CreateDirectory("source");
        File.WriteAllText(System.IO.Path.Combine(source, "readme.txt"), "data");
        var targetParent = directory.CreateDirectory("target");
        var service = new WindowsProjectFileService();

        var renamed = await service.RenameAsync(source, "renamed");
        Assert.True(Directory.Exists(renamed));
        Assert.False(Directory.Exists(source));

        var moved = await service.MoveAsync(renamed, targetParent);
        Assert.True(Directory.Exists(moved));
        Assert.False(Directory.Exists(renamed));
        Assert.Equal(System.IO.Path.Combine(targetParent, "renamed"), moved);
    }

    [Fact(Skip = "Requires an interactive Windows desktop and Recycle Bin access.")]
    public async Task Deletes_to_recycle_bin_and_restores()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TestDirectory(
            System.IO.Path.Combine(Directory.GetCurrentDirectory(), "file-operation-tests"));
        var source = directory.CreateDirectory("recycle-victim");
        File.WriteAllText(System.IO.Path.Combine(source, "marker.txt"), "recycle test");
        var service = new WindowsProjectFileService();

        await service.DeleteToRecycleBinAsync(source);
        Assert.False(Directory.Exists(source));

        await service.RestoreFromRecycleBinAsync(source);
        Assert.True(Directory.Exists(source));
        Assert.True(File.Exists(System.IO.Path.Combine(source, "marker.txt")));
    }

    [Fact]
    public async Task Repository_relocates_project_subtree_and_tracks_history()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "ParentProject");
        var subprojectPath = directory.CreateDirectory("root", "ParentProject", "ChildProject");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# Parent");
        File.WriteAllText(
            System.IO.Path.Combine(subprojectPath, "package.json"),
            """{"name":"child"}""");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        await repository.SaveScanAsync(await scanner.ScanRootAsync(root, rules));

        var projects = await repository.GetProjectsAsync();
        var parent = Assert.Single(projects, project => project.Name == "ParentProject");
        var child = Assert.Single(projects, project => project.Name == "ChildProject");
        var oldParentPath = parent.Path;
        var newParentPath = System.IO.Path.Combine(rootPath, "RenamedProject");
        Directory.Move(oldParentPath, newParentPath);

        await repository.RelocateProjectTreeAsync(parent.Id, oldParentPath, newParentPath);
        projects = await repository.GetProjectsAsync();
        parent = Assert.Single(projects, project => project.Id == parent.Id);
        child = Assert.Single(projects, project => project.Id == child.Id);
        Assert.Equal(newParentPath, parent.Path);
        Assert.Equal(System.IO.Path.Combine(newParentPath, "ChildProject"), child.Path);
        Assert.Equal(parent.Id, child.ParentId);

        var operation = new FileOperationRecord
        {
            Id = Guid.NewGuid(),
            Kind = FileOperationKind.Rename,
            ProjectId = parent.Id,
            SourcePath = oldParentPath,
            DestinationPath = newParentPath,
            CreatedAt = DateTimeOffset.Now,
            IsUndoable = true
        };
        await repository.AddFileOperationAsync(operation);
        var history = await repository.GetFileOperationsAsync();
        Assert.Contains(history, item => item.Id == operation.Id && item.CanUndo);
        await repository.MarkFileOperationUndoneAsync(operation.Id);
        history = await repository.GetFileOperationsAsync();
        Assert.False(Assert.Single(history, item => item.Id == operation.Id).CanUndo);

        await repository.SetProjectTreeDeletedAsync(parent.Id, true);
        projects = await repository.GetProjectsAsync();
        Assert.All(
            projects.Where(project => project.Id == parent.Id || project.Id == child.Id),
            project => Assert.True(project.IsExcluded && project.IsMissing));

        await repository.SetProjectTreeDeletedAsync(parent.Id, false);
        projects = await repository.GetProjectsAsync();
        Assert.All(
            projects.Where(project => project.Id == parent.Id || project.Id == child.Id),
            project => Assert.False(project.IsExcluded || project.IsMissing));

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Coordinator_moves_and_undoes_metadata_with_operation_history()
    {
        using var directory = new TestDirectory();
        var rootPath = directory.CreateDirectory("root");
        var projectPath = directory.CreateDirectory("root", "ProjectA");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# A");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var root = await repository.AddRootAsync(rootPath, null);
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        await repository.SaveScanAsync(await scanner.ScanRootAsync(root, rules));

        var project = Assert.Single(await repository.GetProjectsAsync());
        var fakeFileService = new FakeProjectFileService(directory.CreateDirectory("quarantine"));
        var coordinator = new ProjectFileOperationCoordinator(repository, fakeFileService);

        var renameOperation = await coordinator.RenameProjectAsync(project, "ProjectB");
        project = Assert.Single(await repository.GetProjectsAsync());
        Assert.Equal("ProjectB", project.Name);
        Assert.True(renameOperation.CanUndo);

        await coordinator.UndoAsync(renameOperation);
        project = Assert.Single(await repository.GetProjectsAsync());
        Assert.Equal("ProjectA", project.Name);
        var history = await repository.GetFileOperationsAsync();
        Assert.False(Assert.Single(history, item => item.Id == renameOperation.Id).CanUndo);

        var deleteOperation = await coordinator.DeleteProjectAsync(project);
        project = Assert.Single(await repository.GetProjectsAsync());
        Assert.True(project.IsExcluded);
        Assert.True(project.IsMissing);
        Assert.False(Directory.Exists(project.Path));

        await coordinator.UndoAsync(deleteOperation);
        project = Assert.Single(await repository.GetProjectsAsync());
        Assert.False(project.IsExcluded);
        Assert.False(project.IsMissing);
        Assert.True(Directory.Exists(project.Path));

        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task Repository_moves_project_subtree_across_roots()
    {
        using var directory = new TestDirectory();
        var rootAPath = directory.CreateDirectory("root-a");
        var rootBPath = directory.CreateDirectory("root-b");
        var projectPath = directory.CreateDirectory("root-a", "ProjectA");
        var subprojectPath = directory.CreateDirectory("root-a", "ProjectA", "ChildProject");
        File.WriteAllText(System.IO.Path.Combine(projectPath, "README.md"), "# A");
        File.WriteAllText(
            System.IO.Path.Combine(subprojectPath, "package.json"),
            """{"name":"child"}""");

        var databasePath = System.IO.Path.Combine(directory.Path, "projectatlas.db");
        var repository = new SqliteProjectRepository(databasePath);
        await repository.InitializeAsync();
        var rootA = await repository.AddRootAsync(rootAPath, "Root A");
        var rootB = await repository.AddRootAsync(rootBPath, "Root B");
        var rules = (await repository.GetIgnoreRulesAsync()).ToList();
        var scanner = new ProjectScanner(new GitInfoReader());
        await repository.SaveScanAsync(await scanner.ScanRootAsync(rootA, rules));

        var projects = await repository.GetProjectsAsync();
        var parent = Assert.Single(projects, project => project.Name == "ProjectA");
        var child = Assert.Single(projects, project => project.Name == "ChildProject");
        var oldPath = parent.Path;
        var newPath = System.IO.Path.Combine(rootBPath, "MovedProject");
        Directory.Move(oldPath, newPath);

        await repository.RelocateProjectTreeAsync(parent.Id, oldPath, newPath);
        projects = await repository.GetProjectsAsync();
        parent = Assert.Single(projects, project => project.Id == parent.Id);
        child = Assert.Single(projects, project => project.Id == child.Id);
        Assert.Equal(rootB.Id, parent.RootId);
        Assert.Equal(rootB.Id, child.RootId);
        Assert.Equal(newPath, parent.Path);
        Assert.Equal(System.IO.Path.Combine(newPath, "ChildProject"), child.Path);
        Assert.Equal(parent.Id, child.ParentId);

        SqliteConnection.ClearAllPools();
    }

    private sealed class FakeProjectFileService : ProjectAtlas.Core.Abstractions.IProjectFileService
    {
        private readonly string _quarantineDirectory;
        private readonly Dictionary<string, string> _deletedPaths =
            new(StringComparer.OrdinalIgnoreCase);

        public FakeProjectFileService(string quarantineDirectory)
        {
            _quarantineDirectory = quarantineDirectory;
        }

        public Task<string> RenameAsync(
            string sourcePath,
            string newName,
            CancellationToken cancellationToken = default)
        {
            var destination = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(sourcePath)!,
                newName);
            Directory.Move(sourcePath, destination);
            return Task.FromResult(destination);
        }

        public Task<string> MoveAsync(
            string sourcePath,
            string destinationDirectory,
            CancellationToken cancellationToken = default)
        {
            var destination = System.IO.Path.Combine(
                destinationDirectory,
                System.IO.Path.GetFileName(sourcePath));
            Directory.Move(sourcePath, destination);
            return Task.FromResult(destination);
        }

        public Task DeleteToRecycleBinAsync(
            string sourcePath,
            CancellationToken cancellationToken = default)
        {
            var quarantinePath = System.IO.Path.Combine(
                _quarantineDirectory,
                Guid.NewGuid().ToString("N"));
            Directory.Move(sourcePath, quarantinePath);
            _deletedPaths[sourcePath] = quarantinePath;
            return Task.CompletedTask;
        }

        public Task RestoreFromRecycleBinAsync(
            string originalPath,
            CancellationToken cancellationToken = default)
        {
            if (!_deletedPaths.Remove(originalPath, out var quarantinePath))
            {
                throw new FileNotFoundException("Deleted folder was not found.");
            }

            Directory.Move(quarantinePath, originalPath);
            return Task.CompletedTask;
        }
    }
}
