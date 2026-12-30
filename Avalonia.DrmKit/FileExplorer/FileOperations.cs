using System.Diagnostics;

namespace Avalonia.DrmKit.FileExplorer;

/// <summary>What to do with a file that is already there.</summary>
internal enum FileConflictChoice { Skip, Replace, KeepBoth, Cancel }

internal sealed record FileConflict(string Source, string Target);

internal sealed record FileConflictAnswer(FileConflictChoice Choice, bool ForAll = false);

internal sealed record FileProgress(int DoneItems, int TotalItems, long DoneBytes, long TotalBytes, string Name);

/// <summary>Why an item was left alone.</summary>
internal enum FileProblem { Other, NoAccess, NoSpace, ReadOnlyDisk, TooLargeForDisk, IntoItself, Missing, Link, FolderAndFile }

internal sealed record FileError(string Path, FileProblem Problem, string Details = "");

internal sealed class FileOperationResult
{
    public int Done { get; set; }
    public int Skipped { get; set; }
    public bool Cancelled { get; set; }
    public List<FileError> Errors { get; } = new();
    /// <summary>New paths of the top-level items, to select them in the list.</summary>
    public List<string> Created { get; } = new();
}

/// <summary>
/// Copying, moving and deleting. A file is written next to its place under a temporary name and gets its own name only
/// when it is complete and flushed to the disk: a flash drive pulled out half-way never holds a broken file that looks whole.
/// </summary>
internal sealed class FileOperations
{
    internal const string PartSuffix = ".part~";
    private const int BufferSize = 1 << 20;

    private readonly Func<FileConflict, Task<FileConflictAnswer>> _onConflict;
    private readonly Action<FileProgress>? _onProgress;
    private readonly CancellationToken _ct;
    private readonly FileOperationResult _result = new();
    private readonly Stopwatch _sinceReport = Stopwatch.StartNew();
    private FileConflictChoice? _forAll;
    private int _totalItems, _doneItems;
    private long _totalBytes, _doneBytes;

    private FileOperations(Func<FileConflict, Task<FileConflictAnswer>> onConflict, Action<FileProgress>? onProgress, CancellationToken ct)
    {
        _onConflict = onConflict;
        _onProgress = onProgress;
        _ct = ct;
    }

    public static Task<FileOperationResult> TransferAsync(IReadOnlyList<string> sources, string folder, bool move,
        Func<FileConflict, Task<FileConflictAnswer>> onConflict, Action<FileProgress>? onProgress, CancellationToken ct)
        => Task.Run(() => new FileOperations(onConflict, onProgress, ct).TransferAll(sources, folder, move));

    public static Task<FileOperationResult> DeleteAsync(IReadOnlyList<string> paths, Action<FileProgress>? onProgress, CancellationToken ct)
        => Task.Run(() => new FileOperations(_ => Task.FromResult(new FileConflictAnswer(FileConflictChoice.Skip)), onProgress, ct).DeleteAll(paths));

    private async Task<FileOperationResult> TransferAll(IReadOnlyList<string> sources, string folder, bool move)
    {
        try
        {
            folder = Path.GetFullPath(folder);
            foreach (var source in sources)
                Measure(source);

            // Moving inside one disk writes nothing.
            if (!(move && sources.All(s => SameDisk(s, folder))) && FreeSpace(folder) is { } free && free < _totalBytes
                && sources.Sum(s => Needed(s, Path.Combine(folder, Path.GetFileName(Path.TrimEndingDirectorySeparator(s))))) is var needed && free < needed)
            {
                _result.Errors.Add(new FileError(folder, FileProblem.NoSpace, (needed - free).ToString(System.Globalization.CultureInfo.InvariantCulture)));
                return _result;
            }

            foreach (var source in sources.Select(s => Path.TrimEndingDirectorySeparator(Path.GetFullPath(s))))
            {
                _ct.ThrowIfCancellationRequested();
                await TransferTop(source, folder, move).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            _result.Cancelled = true;
        }

        return _result;
    }

    private async Task TransferTop(string source, string folder, bool move)
    {
        var target = Path.Combine(folder, Path.GetFileName(source));
        if (Directory.Exists(source) && !IsLink(source) && FileAccessRules.IsInside(FileAccessRules.RealPath(folder), FileAccessRules.RealPath(source)))
        {
            Fail(source, FileProblem.IntoItself);
            return;
        }

        // The same file may be reached through a link: replacing it with itself and removing the source would lose it.
        if (FileAccessRules.Same(source, target) || Exists(target) && FileAccessRules.Same(FileAccessRules.RealPath(source), FileAccessRules.RealPath(target)))
        {
            if (move)
            {
                _result.Skipped++;
                return;
            }

            target = FreeName(target);
        }

        if (move && !Exists(target) && !IsLink(source) && SameDisk(source, folder) && Try(source, () =>
            {
                if (Directory.Exists(source)) Directory.Move(source, target); else File.Move(source, target);
            }))
        {
            _result.Done++;
            _result.Created.Add(target);
            Step(target, 1);
            return;
        }

        var placed = Directory.Exists(source) && !IsLink(source)
            ? await TransferFolder(source, target, move).ConfigureAwait(false)
            : await TransferFile(source, target, move).ConfigureAwait(false);
        if (placed is not null)
            _result.Created.Add(placed);
    }

    /// <summary>Copies a folder into place, merging with the one already there. Returns the new path, or <c>null</c>.</summary>
    private async Task<string?> TransferFolder(string source, string target, bool move)
    {
        // Writing through a link would leave the folders the user may write to.
        if (IsLink(target))
        {
            Fail(target, FileProblem.Link);
            return null;
        }

        if (File.Exists(target))
        {
            Fail(source, FileProblem.FolderAndFile);
            return null;
        }

        if (!Try(source, () => Directory.CreateDirectory(target)))
            return null;

        List<string> files = new(), folders = new();
        if (!Try(source, () =>
            {
                files.AddRange(Directory.GetFiles(source));
                folders.AddRange(Directory.GetDirectories(source));
            }))
            return null;

        foreach (var file in files.Concat(folders.Where(IsLink)))
        {
            _ct.ThrowIfCancellationRequested();
            await TransferFile(file, Path.Combine(target, Path.GetFileName(file)), move).ConfigureAwait(false);
        }

        foreach (var folder in folders.Where(f => !IsLink(f)))
        {
            _ct.ThrowIfCancellationRequested();
            await TransferFolder(folder, Path.Combine(target, Path.GetFileName(folder)), move).ConfigureAwait(false);
        }

        Try(target, () => Directory.SetLastWriteTimeUtc(target, Directory.GetLastWriteTimeUtc(source)), quiet: true);
        // Something was skipped or failed — the source folder is not empty and stays.
        if (move)
            Try(source, () => { if (!Directory.EnumerateFileSystemEntries(source).Any()) Directory.Delete(source); }, quiet: true);
        return target;
    }

    private async Task<string?> TransferFile(string source, string target, bool move)
    {
        // A link may lead out of the folders the user is allowed to see.
        if (IsLink(source))
        {
            Fail(source, FileProblem.Link);
            return null;
        }

        if (Directory.Exists(target))
        {
            Fail(source, FileProblem.FolderAndFile);
            return null;
        }

        long size = 0;
        if (!Try(source, () => size = new FileInfo(source).Length))
            return null;

        if (File.Exists(target))
        {
            var choice = _forAll;
            if (choice is null)
            {
                var answer = await _onConflict(new FileConflict(source, target)).ConfigureAwait(false);
                choice = answer.Choice;
                if (answer.ForAll)
                    _forAll = choice;
            }

            switch (choice)
            {
                case FileConflictChoice.Cancel:
                    throw new OperationCanceledException();
                case FileConflictChoice.Skip:
                    _result.Skipped++;
                    Step(source, 1, size);
                    return null;
                case FileConflictChoice.KeepBoth:
                    target = FreeName(target);
                    break;
            }
        }

        var before = _doneBytes;
        var part = target + PartSuffix;
        var ok = Try(source, () =>
        {
            try
            {
                Copy(source, part);
                Try(part, () => File.SetLastWriteTimeUtc(part, File.GetLastWriteTimeUtc(source)), quiet: true);
                File.Move(part, target, overwrite: true);
            }
            catch
            {
                Try(part, () => File.Delete(part), quiet: true);
                throw;
            }
        });
        if (!ok)
        {
            _doneBytes = before + size;
            return null;
        }

        if (move && !Try(source, () => File.Delete(source)))
            return target;
        _result.Done++;
        Step(source, 1);
        return target;
    }

    private void Copy(string source, string target)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
        using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1);
        var buffer = new byte[BufferSize];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            _ct.ThrowIfCancellationRequested();
            output.Write(buffer, 0, read);
            Step(source, 0, read);
        }

        // Without this the system writes the flash drive later, after «done» is on the screen.
        output.Flush(flushToDisk: true);
    }

    private FileOperationResult DeleteAll(IReadOnlyList<string> paths)
    {
        try
        {
            foreach (var path in paths)
                Measure(path);
            foreach (var path in paths)
                Delete(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
        }
        catch (OperationCanceledException)
        {
            _result.Cancelled = true;
        }

        return _result;
    }

    private bool Delete(string path)
    {
        _ct.ThrowIfCancellationRequested();
        if (!Directory.Exists(path) || IsLink(path))
        {
            // For a link only the link goes, never what it points to.
            var gone = Try(path, () =>
            {
                if (!Exists(path)) throw new FileNotFoundException(null, path);
                if (OperatingSystem.IsWindows() && Directory.Exists(path)) Directory.Delete(path); else File.Delete(path);
            });
            if (gone)
                _result.Done++;
            Step(path, 1);
            return gone;
        }

        var all = true;
        var children = Array.Empty<string>();
        if (!Try(path, () => children = Directory.GetFileSystemEntries(path)))
            return false;
        foreach (var child in children)
            all &= Delete(child);
        // The folder is reported only when it was itself the problem, not when a file inside stayed.
        return all && Try(path, () => Directory.Delete(path));
    }

    private void Measure(string path)
    {
        _ct.ThrowIfCancellationRequested();
        if (IsLink(path) || !Directory.Exists(path))
        {
            _totalItems++;
            Try(path, () => { if (!IsLink(path)) _totalBytes += new FileInfo(path).Length; }, quiet: true);
            return;
        }

        var children = Array.Empty<string>();
        Try(path, () => children = Directory.GetFileSystemEntries(path), quiet: true);
        foreach (var child in children)
            Measure(child);
    }

    /// <summary>How much the disk really has to give: a file that is already there takes its place again.</summary>
    private long Needed(string source, string target)
    {
        _ct.ThrowIfCancellationRequested();
        long needed = 0;
        Try(source, () =>
        {
            if (IsLink(source))
                return;
            if (Directory.Exists(source))
                needed = Directory.GetFileSystemEntries(source).Sum(child => Needed(child, Path.Combine(target, Path.GetFileName(child))));
            else
                needed = Math.Max(0, new FileInfo(source).Length - (File.Exists(target) ? new FileInfo(target).Length : 0));
        }, quiet: true);
        return needed;
    }

    private void Step(string path, int items, long bytes = 0)
    {
        _doneItems += items;
        _doneBytes += bytes;
        if (_onProgress is null || (_sinceReport.ElapsedMilliseconds < 100 && _doneItems < _totalItems))
            return;
        _sinceReport.Restart();
        _onProgress(new FileProgress(Math.Min(_doneItems, _totalItems), _totalItems, Math.Min(_doneBytes, _totalBytes), _totalBytes, Path.GetFileName(path)));
    }

    private void Fail(string path, FileProblem problem) => _result.Errors.Add(new FileError(path, problem));

    private bool Try(string path, Action action, bool quiet = false)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            if (!quiet)
                _result.Errors.Add(new FileError(path, Classify(ex), ex.Message));
            return false;
        }
    }

    internal static FileProblem Classify(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => FileProblem.Missing,
        // errno on Linux, Win32 code in the low word on Windows.
        IOException io when !OperatingSystem.IsWindows() && io.HResult == 28 => FileProblem.NoSpace,
        IOException io when !OperatingSystem.IsWindows() && io.HResult == 27 => FileProblem.TooLargeForDisk,
        IOException io when !OperatingSystem.IsWindows() && io.HResult == 30 => FileProblem.ReadOnlyDisk,
        IOException io when OperatingSystem.IsWindows() && (io.HResult & 0xFFFF) is 0x70 or 0x27 => FileProblem.NoSpace,
        IOException io when OperatingSystem.IsWindows() && (io.HResult & 0xFFFF) is 0xDF => FileProblem.TooLargeForDisk,
        IOException io when OperatingSystem.IsWindows() && (io.HResult & 0xFFFF) is 0x13 => FileProblem.ReadOnlyDisk,
        UnauthorizedAccessException { InnerException: IOException { HResult: 30 } } when !OperatingSystem.IsWindows() => FileProblem.ReadOnlyDisk,
        UnauthorizedAccessException => FileProblem.NoAccess,
        _ => FileProblem.Other,
    };

    /// <summary>«name (2).ext», «name (3).ext»… — the first one that is free.</summary>
    internal static string FreeName(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? string.Empty;
        var isFolder = Directory.Exists(path);
        var name = isFolder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        var extension = isFolder ? string.Empty : Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var candidate = Path.Combine(folder, $"{name} ({n}){extension}");
            if (!Exists(candidate))
                return candidate;
        }
    }

    internal static bool IsLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // File.Exists is false for a broken link, and creating a file there would write through it.
    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || IsLink(path);

    private static bool SameDisk(string a, string b)
        => FileDrives.RootOf(a) is { } x && FileDrives.RootOf(b) is { } y && FileAccessRules.Same(x, y);

    private static long? FreeSpace(string folder)
    {
        try
        {
            return FileDrives.RootOf(folder) is { } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
