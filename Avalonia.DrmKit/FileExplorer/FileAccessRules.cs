namespace Avalonia.DrmKit.FileExplorer;

/// <summary>
/// Where the user may go and what may be changed there. Links are resolved first: a link on a flash drive must not
/// open the rest of the disk.
/// </summary>
internal sealed class FileAccessRules
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly FileExplorerOptions _options;
    private readonly List<(string Root, FileExplorerAccess Access)> _places;
    private volatile List<(string Root, FileExplorerAccess Access)> _drives = new();

    public FileAccessRules(FileExplorerOptions options)
    {
        _options = options;
        _places = options.Places.Select(p => (RealPath(p.Path), p.Access ?? options.Access)).ToList();
    }

    public void SetDrives(IEnumerable<FileExplorerDrive> drives)
        => _drives = drives.Select(d => (RealPath(d.Path), d.IsRemovable ? _options.RemovableAccess : _options.Access)).ToList();

    public bool CanOpen(string path) => Find(RealPath(path)) is not null;

    /// <summary>What may be done inside the folder.</summary>
    public FileExplorerAccess Inside(string folder) => Find(RealPath(folder))?.Access ?? FileExplorerAccess.ReadOnly;

    /// <summary>What may be done with the item itself: the roots cannot be renamed or deleted.</summary>
    public FileExplorerAccess Of(string path)
    {
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full);
        if (parent is null || _places.Concat(_drives).Any(r => IsInside(r.Root, RealPath(full))))
            return FileExplorerAccess.ReadOnly;
        // The parent decides: for a link this is the folder it lies in, not the one it points to.
        return Inside(parent);
    }

    private (string Root, FileExplorerAccess Access)? Find(string real)
    {
        // The deepest root wins: a read-only folder inside a writable disk stays read-only.
        var best = _places.Concat(_drives).Where(r => IsInside(real, r.Root)).OrderByDescending(r => r.Root.Length)
            .Select(r => ((string, FileExplorerAccess)?)r).FirstOrDefault();
        return best ?? (_options.WholeDisk ? (Path.GetPathRoot(real) ?? real, _options.Access) : null);
    }

    /// <summary><paramref name="path"/> is <paramref name="root"/> or lies inside it.</summary>
    public static bool IsInside(string path, string root)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (string.Equals(path, root, PathComparison))
            return true;
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, PathComparison);
    }

    public static bool Same(string a, string b)
        => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), PathComparison);

    /// <summary>The path with every link on the way resolved.</summary>
    public static string RealPath(string path) => RealPath(Path.GetFullPath(path), 0);

    private static string RealPath(string full, int depth)
    {
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var current = root;
        foreach (var part in full[root.Length..].Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            string? target;
            try
            {
                target = new FileInfo(current).LinkTarget;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                target = null;
            }

            if (target is null)
                continue;
            // A loop of links: leave the path as it is, it cannot be opened anyway.
            if (depth >= 40)
                return full;
            current = RealPath(Path.GetFullPath(target, Path.GetDirectoryName(current) ?? root), depth + 1);
        }

        return current;
    }
}
