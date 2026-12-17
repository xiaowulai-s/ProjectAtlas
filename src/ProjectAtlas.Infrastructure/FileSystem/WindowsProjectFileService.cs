using System.Runtime.InteropServices;
using ProjectAtlas.Core.Abstractions;

namespace ProjectAtlas.Infrastructure.FileSystem;

public sealed class WindowsProjectFileService : IProjectFileService
{
    private const uint FileOperationDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public Task<string> RenameAsync(
        string sourcePath,
        string newName,
        CancellationToken cancellationToken = default)
    {
        ValidateName(newName);
        var source = AppPaths.NormalizePath(sourcePath);
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException($"Directory does not exist: {source}");
        }

        var parent = Path.GetDirectoryName(source);
        if (string.IsNullOrWhiteSpace(parent))
        {
            throw new InvalidOperationException("Cannot rename a drive root.");
        }

        var destination = Path.Combine(parent, newName.Trim());
        if (PathEquals(source, destination))
        {
            return Task.FromResult(source);
        }

        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
        {
            var temporary = destination + ".rename-" + Guid.NewGuid().ToString("N");
            Directory.Move(source, temporary);
            try
            {
                Directory.Move(temporary, destination);
            }
            catch
            {
                Directory.Move(temporary, source);
                throw;
            }

            return Task.FromResult(destination);
        }

        EnsureDestinationIsFree(destination);
        Directory.Move(source, destination);
        return Task.FromResult(destination);
    }

    public Task<string> MoveAsync(
        string sourcePath,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        var source = AppPaths.NormalizePath(sourcePath);
        var destinationParent = AppPaths.NormalizePath(destinationDirectory);
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException($"Directory does not exist: {source}");
        }

        if (!Directory.Exists(destinationParent))
        {
            throw new DirectoryNotFoundException($"Destination does not exist: {destinationParent}");
        }

        if (IsSameOrDescendant(source, destinationParent))
        {
            throw new InvalidOperationException("A project cannot be moved inside itself.");
        }

        var destination = Path.Combine(destinationParent, new DirectoryInfo(source).Name);
        if (PathEquals(source, destination))
        {
            throw new InvalidOperationException("The project is already in that folder.");
        }

        EnsureDestinationIsFree(destination);
        Directory.Move(source, destination);
        return Task.FromResult(destination);
    }

    public Task DeleteToRecycleBinAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Recycle Bin operations require Windows.");
        }

        var source = AppPaths.NormalizePath(sourcePath);
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException($"Directory does not exist: {source}");
        }

        var pathRoot = Path.GetPathRoot(source);
        if (string.IsNullOrWhiteSpace(pathRoot))
        {
            throw new InvalidOperationException("The volume cannot be determined.");
        }

        var drive = new DriveInfo(pathRoot);
        if (!drive.IsReady ||
            !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The Windows Recycle Bin is not available on this volume. " +
                "Use the '仅移除管理记录' option instead.");
        }

        var operation = new ShFileOperation
        {
            Function = FileOperationDelete,
            From = source + '\0',
            Flags = FofSilent | FofNoConfirmation | FofAllowUndo | FofNoErrorUi
        };
        var result = SHFileOperation(ref operation);
        if (result != 0 || operation.AnyOperationsAborted)
        {
            throw new IOException(
                $"Windows could not move the project to the Recycle Bin (0x{result:X}).");
        }

        return Task.CompletedTask;
    }

    public Task RestoreFromRecycleBinAsync(
        string originalPath,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Recycle Bin operations require Windows.");
        }

        var normalizedOriginal = AppPaths.NormalizePath(originalPath);
        var originalParent = Path.GetDirectoryName(normalizedOriginal);
        var originalName = Path.GetFileName(normalizedOriginal);
        if (string.IsNullOrWhiteSpace(originalParent) || string.IsNullOrWhiteSpace(originalName))
        {
            throw new InvalidOperationException("Invalid path for Recycle Bin restore.");
        }

        if (Directory.Exists(normalizedOriginal))
        {
            throw new InvalidOperationException("The original path already exists.");
        }

        Thread.Sleep(300);
        object? shell = null;
        object? recycleBin = null;
        object? items = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application")
                            ?? throw new InvalidOperationException("Windows Shell is unavailable.");
            shell = Activator.CreateInstance(shellType)
                    ?? throw new InvalidOperationException("Could not start Windows Shell.");
            dynamic shellApp = shell;
            recycleBin = shellApp.NameSpace(10);
            if (recycleBin is null)
            {
                throw new InvalidOperationException("Could not open the Recycle Bin.");
            }

            dynamic recycle = recycleBin;
            items = recycle.Items();
            dynamic itemCollection = items;
            var itemCount = (int)itemCollection.Count;
            for (var index = 0; index < itemCount; index++)
            {
                dynamic item = itemCollection.Item(index);
                try
                {
                    var name = Convert.ToString(item.Name);
                    var deletedFrom = Convert.ToString(
                        item.ExtendedProperty("System.Recycle.DeletedFrom"));
                    if (!string.Equals(name, originalName, StringComparison.OrdinalIgnoreCase) ||
                        !PathsEqual(deletedFrom, originalParent))
                    {
                        continue;
                    }

                    object? verbs = null;
                    try
                    {
                        verbs = item.Verbs();
                        dynamic verbCollection = verbs;
                        var verbCount = (int)verbCollection.Count;
                        for (var verbIndex = 0; verbIndex < verbCount; verbIndex++)
                        {
                            dynamic verb = verbCollection.Item(verbIndex);
                            var verbName = Convert.ToString(verb.Name) ?? string.Empty;
                            if (!IsRestoreVerb(verbName))
                            {
                                continue;
                            }

                            verb.DoIt();
                            for (var attempt = 0; attempt < 20; attempt++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (Directory.Exists(normalizedOriginal))
                                {
                                    return Task.CompletedTask;
                                }

                                Thread.Sleep(250);
                            }

                            throw new InvalidOperationException(
                                "The Recycle Bin restore command completed, but the folder was not restored.");
                        }
                    }
                    finally
                    {
                        ReleaseComObject(verbs);
                    }
                }
                finally
                {
                    ReleaseComObject(item);
                }
            }

            throw new FileNotFoundException(
                "The deleted project could not be found in the Recycle Bin. It may have been permanently removed.");
        }
        finally
        {
            ReleaseComObject(items);
            ReleaseComObject(recycleBin);
            ReleaseComObject(shell);
        }
    }

    private static void ValidateName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0 ||
            trimmed is "." or ".." ||
            trimmed.EndsWith('.') ||
            trimmed.EndsWith(' ') ||
            trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            ReservedNames.Contains(trimmed))
        {
            throw new ArgumentException("The folder name is invalid on Windows.", nameof(name));
        }
    }

    private static void EnsureDestinationIsFree(string destination)
    {
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            throw new IOException($"The destination already exists: {destination}");
        }
    }

    private static bool IsRestoreVerb(string verbName)
    {
        var normalized = verbName.Replace("&", string.Empty);
        return normalized.Contains("restore", StringComparison.OrdinalIgnoreCase) ||
               normalized.Contains("还原", StringComparison.Ordinal) ||
               normalized.Contains("恢复", StringComparison.Ordinal) ||
               normalized.Contains("恢復", StringComparison.Ordinal);
    }

    private static bool PathEquals(string left, string right) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(left),
            Path.TrimEndingDirectorySeparator(right),
            StringComparison.OrdinalIgnoreCase);

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        try
        {
            return PathEquals(Path.GetFullPath(left), Path.GetFullPath(right));
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSameOrDescendant(string ancestor, string candidate) =>
        PathEquals(ancestor, candidate) ||
        candidate.StartsWith(
            Path.TrimEndingDirectorySeparator(ancestor) + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);

    private static void ReleaseComObject(object? value)
    {
        if (OperatingSystem.IsWindows() && value is not null && Marshal.IsComObject(value))
        {
            Marshal.FinalReleaseComObject(value);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SHFileOperation(ref ShFileOperation operation);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOperation
    {
        public IntPtr WindowHandle;
        public uint Function;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string From;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? To;

        public ushort Flags;

        [MarshalAs(UnmanagedType.Bool)]
        public bool AnyOperationsAborted;

        public IntPtr NameMappings;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? ProgressTitle;
    }
}
