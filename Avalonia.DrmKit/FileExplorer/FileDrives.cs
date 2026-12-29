namespace Avalonia.DrmKit.FileExplorer;

/// <summary>Disks and flash drives.</summary>
internal static class FileDrives
{
    private static readonly string[] RemovableRoots = { "/media/", "/run/media/", "/mnt/" };

    public static IReadOnlyList<FileExplorerDrive> Find(FileExplorerOptions options, FileExplorerStrings strings)
    {
        if (options.Drives is { } own)
            return own().ToList();

        var found = new List<FileExplorerDrive>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                var root = drive.RootDirectory.FullName;
                var removable = OperatingSystem.IsWindows()
                    ? drive.DriveType == DriveType.Removable
                    : RemovableRoots.Any(r => root.StartsWith(r, StringComparison.Ordinal));
                var fixedDisk = OperatingSystem.IsWindows() ? drive.DriveType == DriveType.Fixed : root == "/";
                if (!(removable && options.ShowRemovableDrives) && !(fixedDisk && options.WholeDisk) || !drive.IsReady)
                    continue;

                var label = removable && OperatingSystem.IsWindows() ? drive.VolumeLabel : removable ? Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) : string.Empty;
                var title = removable
                    ? (string.IsNullOrWhiteSpace(label) || !OperatingSystem.IsWindows() ? strings.FlashDrive : label)
                    : OperatingSystem.IsWindows() ? $"{strings.Disk} {root.TrimEnd('\\')}" : strings.Disk;
                found.Add(new FileExplorerDrive(title, root, removable, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The drive went away while it was being read.
            }
        }

        // Two flash drives must not have the same name.
        return found.GroupBy(d => d.Title).SelectMany(g => g.Select((d, i) => i == 0 ? d : d with { Title = $"{d.Title} {i + 1}" }))
            .OrderBy(d => d.IsRemovable).ToList();
    }

    /// <summary>Free space and size of the disk the path lies on; zeros — unknown.</summary>
    public static (long Free, long Total) SpaceOf(string path)
    {
        try
        {
            return RootOf(path) is { } root && new DriveInfo(root) is { IsReady: true } drive ? (drive.AvailableFreeSpace, drive.TotalSize) : default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return default;
        }
    }

    /// <summary>Mount point the path lies on.</summary>
    public static string? RootOf(string path)
    {
        try
        {
            var real = FileAccessRules.RealPath(path);
            return DriveInfo.GetDrives().Select(d => d.RootDirectory.FullName)
                .Where(r => FileAccessRules.IsInside(real, r)).MaxBy(r => r.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
