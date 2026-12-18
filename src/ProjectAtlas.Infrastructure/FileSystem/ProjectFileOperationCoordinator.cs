using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Core.Domain;
using System.Text.Json;

namespace ProjectAtlas.Infrastructure.FileSystem;

public sealed class ProjectFileOperationCoordinator : IProjectFileOperationCoordinator
{
    private readonly IProjectRepository _repository;
    private readonly IProjectFileService _fileService;

    public ProjectFileOperationCoordinator(
        IProjectRepository repository,
        IProjectFileService fileService)
    {
        _repository = repository;
        _fileService = fileService;
    }

    public async Task<FileOperationRecord> RenameProjectAsync(
        ProjectRecord project,
        string newName,
        CancellationToken cancellationToken = default)
    {
        var oldPath = project.Path;
        var newPath = await _fileService.RenameAsync(oldPath, newName, cancellationToken);
        try
        {
            await _repository.RelocateProjectTreeAsync(
                project.Id,
                oldPath,
                newPath,
                cancellationToken);
        }
        catch
        {
            await TryRollbackRenameAsync(newPath, oldPath, cancellationToken);
            throw;
        }

        var operation = CreateOperation(
            FileOperationKind.Rename,
            project.Id,
            oldPath,
            newPath);
        await _repository.AddFileOperationAsync(operation, cancellationToken);
        return operation;
    }

    public async Task<FileOperationRecord> MoveProjectAsync(
        ProjectRecord project,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        var oldPath = project.Path;
        var newPath = await _fileService.MoveAsync(
            oldPath,
            destinationDirectory,
            cancellationToken);
        try
        {
            await _repository.RelocateProjectTreeAsync(
                project.Id,
                oldPath,
                newPath,
                cancellationToken);
        }
        catch
        {
            await TryRollbackMoveAsync(newPath, oldPath, cancellationToken);
            throw;
        }

        var operation = CreateOperation(
            FileOperationKind.Move,
            project.Id,
            oldPath,
            newPath);
        await _repository.AddFileOperationAsync(operation, cancellationToken);
        return operation;
    }

    public async Task<FileOperationRecord> DeleteProjectAsync(
        ProjectRecord project,
        CancellationToken cancellationToken = default)
    {
        var sourcePath = project.Path;
        await _fileService.DeleteToRecycleBinAsync(sourcePath, cancellationToken);
        try
        {
            await _repository.SetProjectTreeDeletedAsync(
                project.Id,
                isDeleted: true,
                cancellationToken);
        }
        catch
        {
            try
            {
                await _fileService.RestoreFromRecycleBinAsync(sourcePath, cancellationToken);
            }
            catch
            {
                // Keep the original database exception; the caller can retry the restore from history.
            }

            throw;
        }

        var operation = CreateOperation(
            FileOperationKind.Delete,
            project.Id,
            sourcePath,
            null);
        await _repository.AddFileOperationAsync(operation, cancellationToken);
        return operation;
    }

    public async Task UndoAsync(
        FileOperationRecord operation,
        CancellationToken cancellationToken = default)
    {
        if (!operation.IsUndoable || operation.UndoneAt is not null)
        {
            throw new InvalidOperationException("This operation cannot be undone.");
        }

        if (operation.CreatedAt < DateTimeOffset.Now.AddDays(-90))
        {
            throw new InvalidOperationException("The undo window of 90 days has expired.");
        }

        if (operation.ProjectId is not { } projectId)
        {
            throw new InvalidOperationException("The project record is unavailable.");
        }

        var project = await _repository.GetProjectAsync(projectId, cancellationToken)
                      ?? throw new InvalidOperationException("The project record no longer exists.");

        if (operation.Kind == FileOperationKind.ProfileUpdate)
        {
            var profile = project.Profile;
            var snapshot = DeserializeProfileSnapshot(operation.DetailsJson)
                           ?? throw new InvalidOperationException("The saved profile snapshot is invalid.");
            var isLegacySnapshot = string.IsNullOrWhiteSpace(snapshot.AfterJson);
            if (!isLegacySnapshot &&
                !ProjectProfileOperationComparer.Matches(profile, snapshot.AfterJson))
            {
                throw new InvalidOperationException(
                    "The project details have changed since this operation and cannot be safely undone.");
            }

            if (!PathEquals(project.Path, operation.SourcePath))
            {
                throw new InvalidOperationException(
                    "The project path has changed and this metadata operation cannot be safely undone.");
            }

            var previous = JsonSerializer.Deserialize<ProjectProfile>(snapshot.BeforeJson)
                           ?? throw new InvalidOperationException("The saved profile snapshot is invalid.");
            if (isLegacySnapshot && !PathEquals(project.Path, operation.SourcePath))
            {
                throw new InvalidOperationException(
                    "The project path has changed and this metadata operation cannot be safely undone.");
            }

            previous.ProjectId = projectId;
            await _repository.SaveProfileAsync(previous, cancellationToken);
            await _repository.MarkFileOperationUndoneAsync(operation.Id, cancellationToken);
            return;
        }

        switch (operation.Kind)
        {
            case FileOperationKind.Delete:
                if (Directory.Exists(operation.SourcePath))
                {
                    throw new InvalidOperationException("The original path already exists.");
                }

                await _fileService.RestoreFromRecycleBinAsync(
                    operation.SourcePath,
                    cancellationToken);
                await _repository.SetProjectTreeDeletedAsync(
                    projectId,
                    isDeleted: false,
                    cancellationToken);
                break;

            case FileOperationKind.Rename:
            case FileOperationKind.Move:
                if (!PathEquals(project.Path, operation.DestinationPath))
                {
                    throw new InvalidOperationException(
                        "The project has changed since this operation and cannot be safely undone.");
                }

                if (Directory.Exists(operation.SourcePath) ||
                    File.Exists(operation.SourcePath))
                {
                    throw new InvalidOperationException("The original path is already occupied.");
                }

                var oldParent = Path.GetDirectoryName(operation.SourcePath)
                                ?? throw new InvalidOperationException("Invalid original path.");
                var restoredPath = operation.Kind == FileOperationKind.Rename
                    ? await _fileService.RenameAsync(
                        project.Path,
                        Path.GetFileName(operation.SourcePath),
                        cancellationToken)
                    : await _fileService.MoveAsync(
                        project.Path,
                        oldParent,
                        cancellationToken);

                await _repository.RelocateProjectTreeAsync(
                    projectId,
                    project.Path,
                    restoredPath,
                    cancellationToken);
                break;

            default:
                throw new InvalidOperationException("Unsupported operation type.");
        }

        await _repository.MarkFileOperationUndoneAsync(operation.Id, cancellationToken);
    }

    private async Task TryRollbackRenameAsync(
        string newPath,
        string oldPath,
        CancellationToken cancellationToken)
    {
        try
        {
            await _fileService.RenameAsync(
                newPath,
                Path.GetFileName(oldPath),
                cancellationToken);
        }
        catch
        {
            // Preserve the database failure and report it to the user.
        }
    }

    private async Task TryRollbackMoveAsync(
        string newPath,
        string oldPath,
        CancellationToken cancellationToken)
    {
        try
        {
            await _fileService.MoveAsync(
                newPath,
                Path.GetDirectoryName(oldPath)
                ?? throw new InvalidOperationException("Invalid original path."),
                cancellationToken);
        }
        catch
        {
            // Preserve the database failure and report it to the user.
        }
    }

    private static FileOperationRecord CreateOperation(
        FileOperationKind kind,
        Guid projectId,
        string sourcePath,
        string? destinationPath) =>
        new()
        {
            Id = Guid.NewGuid(),
            Kind = kind,
            ProjectId = projectId,
            SourcePath = sourcePath,
            DestinationPath = destinationPath,
            CreatedAt = DateTimeOffset.Now,
            IsUndoable = true,
            DetailsJson = "{}"
        };

    private static bool PathEquals(string left, string? right) =>
        !string.IsNullOrWhiteSpace(right) &&
        string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            StringComparison.OrdinalIgnoreCase);

    private static ProfileOperationSnapshot? DeserializeProfileSnapshot(string detailsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(detailsJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("BeforeJson", out _) &&
                document.RootElement.TryGetProperty("AfterJson", out _))
            {
                return JsonSerializer.Deserialize<ProfileOperationSnapshot>(detailsJson);
            }
        }
        catch
        {
        }

        try
        {
            var legacyProfile = JsonSerializer.Deserialize<ProjectProfile>(detailsJson);
            if (legacyProfile is null)
            {
                return null;
            }

            return new ProfileOperationSnapshot
            {
                BeforeJson = detailsJson,
                AfterJson = string.Empty
            };
        }
        catch
        {
            return null;
        }
    }
}
