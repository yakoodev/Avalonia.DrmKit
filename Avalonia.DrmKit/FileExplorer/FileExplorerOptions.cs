namespace Avalonia.DrmKit.FileExplorer;

/// <summary>What the user may change. Opening, previewing and copying from a folder are always allowed.</summary>
[Flags]
public enum FileExplorerAccess
{
    /// <summary>Look and copy from here only.</summary>
    ReadOnly = 0,
    /// <summary>Create folders.</summary>
    CreateFolder = 1,
    /// <summary>Paste files here.</summary>
    Paste = 2,
    /// <summary>Rename files and folders.</summary>
    Rename = 4,
    /// <summary>Delete files and folders, and cut them (moving deletes the source).</summary>
    Delete = 8,
    /// <summary>Everything.</summary>
    All = CreateFolder | Paste | Rename | Delete,
}

/// <summary>What the explorer is opened for.</summary>
public enum FileExplorerMode
{
    /// <summary>Work with files; nothing is returned.</summary>
    Browse,
    /// <summary>Pick one file.</summary>
    PickFile,
    /// <summary>Pick one or more files.</summary>
    PickFiles,
    /// <summary>Pick a folder.</summary>
    PickFolder,
}

/// <summary>How the files are shown.</summary>
public enum FileExplorerLayout
{
    /// <summary>A table: name, date, type, size.</summary>
    Table,
    /// <summary>Tiles.</summary>
    Tiles,
    /// <summary>Two panes side by side.</summary>
    TwoPanes,
}

/// <summary>What the files are sorted by.</summary>
public enum FileExplorerSort
{
    /// <summary>Name; numbers inside names are compared as numbers.</summary>
    Name,
    /// <summary>Time of the last change.</summary>
    Modified,
    /// <summary>File type.</summary>
    Type,
    /// <summary>File size.</summary>
    Size,
}

/// <summary>A folder in the quick access list.</summary>
/// <param name="Title">Name on the screen.</param>
/// <param name="Path">Absolute path.</param>
/// <param name="Access">What may be changed inside; <c>null</c> — as in <see cref="FileExplorerOptions.Access"/>.</param>
public sealed record FileExplorerPlace(string Title, string Path, FileExplorerAccess? Access = null);

/// <summary>A disk or a flash drive.</summary>
/// <param name="Title">Name on the screen.</param>
/// <param name="Path">Mount point.</param>
/// <param name="IsRemovable">A flash drive.</param>
/// <param name="TotalBytes">Size; 0 — unknown.</param>
/// <param name="FreeBytes">Free space.</param>
public sealed record FileExplorerDrive(string Title, string Path, bool IsRemovable, long TotalBytes, long FreeBytes);

/// <summary>What the explorer shows and what it lets the user do.</summary>
public sealed class FileExplorerOptions
{
    /// <summary>What the explorer is opened for.</summary>
    public FileExplorerMode Mode { get; set; } = FileExplorerMode.Browse;

    /// <summary>Quick access folders. The user cannot leave them (and the drives) unless <see cref="WholeDisk"/> is set.</summary>
    public IList<FileExplorerPlace> Places { get; } = new List<FileExplorerPlace>();

    /// <summary>Show flash drives.</summary>
    public bool ShowRemovableDrives { get; set; } = true;

    /// <summary>Let the user walk over the whole file system. Off by default: a kiosk shows only what the app lists.</summary>
    public bool WholeDisk { get; set; }

    /// <summary>What may be changed in <see cref="Places"/> without their own access, and on the disk when <see cref="WholeDisk"/> is set.</summary>
    public FileExplorerAccess Access { get; set; } = FileExplorerAccess.ReadOnly;

    /// <summary>What may be changed on flash drives.</summary>
    public FileExplorerAccess RemovableAccess { get; set; } = FileExplorerAccess.CreateFolder | FileExplorerAccess.Paste;

    /// <summary>Where to start; <c>null</c> — the first place.</summary>
    public string? StartPath { get; set; }

    /// <summary>Extensions to show when a file is picked, with the dot: <c>.csv</c>. Empty — all files.</summary>
    public IList<string> Extensions { get; } = new List<string>();

    /// <summary>Show hidden files.</summary>
    public bool ShowHidden { get; set; }

    /// <summary>First look.</summary>
    public FileExplorerLayout Layout { get; set; } = FileExplorerLayout.Table;

    /// <summary>First sort order.</summary>
    public FileExplorerSort Sort { get; set; } = FileExplorerSort.Name;

    /// <summary>Newest, largest or Z first.</summary>
    public bool SortDescending { get; set; }

    /// <summary>Which files and folders are shown (<c>true</c> — shown); <c>null</c> — all of them.</summary>
    public Func<string, bool>? Filter { get; set; }

    /// <summary>A readable name for a path («29 December, 14:38» instead of a folder key); <c>null</c> — the file name.</summary>
    public Func<string, string?>? DisplayName { get; set; }

    /// <summary>Flash drives and disks; <c>null</c> — found by the explorer (removable disks on Windows, mounts under /media, /run/media and /mnt on Linux).</summary>
    public Func<IEnumerable<FileExplorerDrive>>? Drives { get; set; }

    /// <summary>Unmounts a flash drive; returns <c>null</c> when it may be pulled out, or what went wrong (may be empty). Without it there is no eject button.</summary>
    public Func<FileExplorerDrive, Task<string?>>? Eject { get; set; }

    /// <summary>Size of everything on the explorer screen: 1.25 — a quarter larger. Pass the font scale of your app here.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>Texts; <c>null</c> — Russian or English by the UI culture.</summary>
    public FileExplorerStrings? Strings { get; set; }
}
