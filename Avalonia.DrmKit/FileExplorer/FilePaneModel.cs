namespace Avalonia.DrmKit.FileExplorer;

/// <summary>One list of files: where it is, what is in it, what is selected. Knows nothing about the screen.</summary>
internal sealed class FilePaneModel
{
    internal const int SearchLimit = 500;

    private readonly FileExplorerOptions _options;
    private readonly FileAccessRules _rules;
    private readonly FileExplorerStrings _strings;
    private readonly Stack<string> _back = new(), _forward = new();
    private List<FileItem> _all = new();
    private CancellationTokenSource? _loading;
    private FileItem? _anchor;
    private Task _latest = Task.CompletedTask;

    public FilePaneModel(FileExplorerOptions options, FileAccessRules rules, FileExplorerStrings strings)
    {
        (_options, _rules, _strings) = (options, rules, strings);
        (Sort, SortDescending) = (options.Sort, options.SortDescending);
    }

    public string? CurrentPath { get; private set; }
    public IReadOnlyList<FileItem> Items { get; private set; } = Array.Empty<FileItem>();
    public string Filter { get; private set; } = string.Empty;
    public FileExplorerSort Sort { get; private set; }
    public bool SortDescending { get; private set; }
    /// <summary>The folder could not be read.</summary>
    public bool Failed { get; private set; }

    public IReadOnlyList<FileItem> Selection => Items.Where(i => i.IsSelected).ToList();
    public FileItem? Current { get; private set; }
    public bool CanBack => _back.Count > 0;
    public bool CanForward => _forward.Count > 0;
    public bool CanUp => CurrentPath is not null && ParentOf(CurrentPath) is not null;
    public FileExplorerAccess Access => CurrentPath is null ? FileExplorerAccess.ReadOnly : _rules.Inside(CurrentPath);

    /// <summary>Another folder or another set of files.</summary>
    public event Action? ItemsChanged;
    /// <summary>Selection or the keyboard position.</summary>
    public event Action? SelectionChanged;

    public string? ParentOf(string path)
        => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))) is { } parent && _rules.CanOpen(parent) ? parent : null;

    public async Task<bool> OpenAsync(string path)
    {
        if (!_rules.CanOpen(path) || !Directory.Exists(path))
            return false;
        path = Path.GetFullPath(path);
        if (CurrentPath is not null && !FileAccessRules.Same(CurrentPath, path))
        {
            _back.Push(CurrentPath);
            _forward.Clear();
        }

        await GoAsync(path).ConfigureAwait(true);
        return true;
    }

    public Task BackAsync() => StepAsync(_back, _forward);
    public Task ForwardAsync() => StepAsync(_forward, _back);

    public async Task UpAsync()
    {
        if (CurrentPath is not { } from || ParentOf(from) is not { } parent)
            return;
        if (await OpenAsync(parent).ConfigureAwait(true))
            Select(new[] { from });
    }

    private async Task StepAsync(Stack<string> from, Stack<string> to)
    {
        while (from.Count > 0)
        {
            var path = from.Pop();
            // The folder may be gone together with the flash drive.
            if (!_rules.CanOpen(path) || !Directory.Exists(path))
                continue;
            if (CurrentPath is not null)
                to.Push(CurrentPath);
            await GoAsync(path).ConfigureAwait(true);
            return;
        }

        SelectionChanged?.Invoke();
    }

    private Task GoAsync(string path)
    {
        CurrentPath = path;
        Filter = string.Empty;
        Current = _anchor = null;
        _all = new();
        return LoadAsync();
    }

    /// <summary>Forgets the folder: the flash drive was pulled out.</summary>
    public void Leave()
    {
        _loading?.Cancel();
        CurrentPath = null;
        Filter = string.Empty;
        Current = _anchor = null;
        _all = new();
        Items = _all;
        ItemsChanged?.Invoke();
    }

    /// <summary>The explorer is closed: a search on a slow drive must not go on.</summary>
    public void StopLoading() => _loading?.Cancel();

    /// <summary>Reads the folder again and keeps the selection.</summary>
    public Task ReloadAsync() => LoadAsync();

    public Task SearchAsync(string text)
    {
        text = text.Trim();
        if (text == Filter)
            return Task.CompletedTask;
        Filter = text;
        return LoadAsync();
    }

    /// <summary>Returns when the list on the screen is up to date, even if another reading has replaced this one.</summary>
    private async Task LoadAsync()
    {
        _latest = LoadCoreAsync();
        Task waited;
        do
        {
            waited = _latest;
            await waited.ConfigureAwait(true);
        }
        while (waited != _latest);
    }

    private async Task LoadCoreAsync()
    {
        _loading?.Cancel();
        if (CurrentPath is not { } path)
            return;
        var mine = _loading = new CancellationTokenSource();
        var filter = Filter;
        List<FileItem>? read = null;
        try
        {
            read = await Task.Run(() => filter.Length == 0 ? Read(path) : Find(path, filter, mine.Token)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
        }

        // Another folder was opened meanwhile.
        if (mine.IsCancellationRequested || _loading != mine)
            return;
        Failed = read is null;
        var old = _all.DistinctBy(i => i.Path).ToDictionary(i => i.Path); // a damaged FAT may repeat a name
        _all = read ?? new();
        foreach (var item in _all)
        {
            if (old.TryGetValue(item.Path, out var was))
                (item.IsSelected, item.IsCut) = (was.IsSelected, was.IsCut);
        }

        Current = Current is null ? null : _all.FirstOrDefault(i => i.Path == Current.Path);
        if (Current is not null)
            Current.IsCurrent = true;
        _anchor = _anchor is null ? null : _all.FirstOrDefault(i => i.Path == _anchor.Path);
        Arrange();
    }

    public void SortBy(FileExplorerSort sort, bool? descending = null)
    {
        SortDescending = descending ?? (sort == Sort && !SortDescending);
        Sort = sort;
        Arrange();
    }

    private void Arrange()
    {
        var names = new NaturalComparer(_strings.Culture);
        // Folders always go first, whatever the order is.
        var ordered = _all.OrderByDescending(i => i.IsFolder);
        var by = (Sort, SortDescending) switch
        {
            (FileExplorerSort.Modified, false) => ordered.ThenBy(i => i.Modified),
            (FileExplorerSort.Modified, true) => ordered.ThenByDescending(i => i.Modified),
            (FileExplorerSort.Type, false) => ordered.ThenBy(i => i.TypeText, names),
            (FileExplorerSort.Type, true) => ordered.ThenByDescending(i => i.TypeText, names),
            (FileExplorerSort.Size, false) => ordered.ThenBy(i => i.Size),
            (FileExplorerSort.Size, true) => ordered.ThenByDescending(i => i.Size),
            _ => ordered,
        };
        Items = (Sort == FileExplorerSort.Name && SortDescending ? by.ThenByDescending(i => i.Name, names) : by.ThenBy(i => i.Name, names)).ToList();
        ItemsChanged?.Invoke();
        SelectionChanged?.Invoke();
    }

    private List<FileItem> Read(string path)
        => new DirectoryInfo(path).EnumerateFileSystemInfos().Where(IsShown).Select(i => Create(i, null)).ToList();

    private List<FileItem> Find(string root, string text, CancellationToken ct)
    {
        var found = new List<FileItem>();
        var queue = new Queue<DirectoryInfo>();
        queue.Enqueue(new DirectoryInfo(root));
        while (queue.Count > 0 && found.Count < SearchLimit)
        {
            ct.ThrowIfCancellationRequested();
            var folder = queue.Dequeue();
            FileSystemInfo[] children;
            try
            {
                children = folder.GetFileSystemInfos();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && folder.FullName != root)
            {
                continue;
            }

            foreach (var child in children)
            {
                // A link may lead in a circle or out of the allowed folders.
                if (child is DirectoryInfo sub && child.LinkTarget is null && (_options.ShowHidden || !IsHidden(child)) && _options.Filter?.Invoke(child.FullName) != false)
                    queue.Enqueue(sub);
                if (!IsShown(child) || found.Count >= SearchLimit)
                    continue;
                var location = Path.GetRelativePath(root, folder.FullName);
                var item = Create(child, location == "." ? null : location);
                if (Matches(item.Name, text) || Matches(child.Name, text))
                    found.Add(item);
            }
        }

        return found;
    }

    private bool Matches(string name, string text) => _strings.Culture.CompareInfo.IndexOf(name, text, System.Globalization.CompareOptions.IgnoreCase) >= 0;

    private bool IsShown(FileSystemInfo info)
    {
        if (!_options.ShowHidden && IsHidden(info) || info.Name.EndsWith(FileOperations.PartSuffix, StringComparison.Ordinal))
            return false;
        if (_options.Filter?.Invoke(info.FullName) == false)
            return false;
        // A link out of the allowed folders cannot be opened, so it is not shown.
        if (info.LinkTarget is not null && !_rules.CanOpen(info.FullName))
            return false;
        if (IsFolder(info))
            return true;
        return _options.Mode switch
        {
            FileExplorerMode.PickFolder => false,
            FileExplorerMode.Browse => true,
            _ => _options.Extensions.Count == 0 || _options.Extensions.Contains(info.Extension, StringComparer.OrdinalIgnoreCase),
        };
    }

    private static bool IsHidden(FileSystemInfo info)
        => info.Name.StartsWith('.') || (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0
           || info.Name is "lost+found" or "System Volume Information";

    private static bool IsFolder(FileSystemInfo info) => (info.Attributes & FileAttributes.Directory) != 0 || info.LinkTarget is not null && Directory.Exists(info.FullName);

    private FileItem Create(FileSystemInfo info, string? location)
    {
        var folder = IsFolder(info);
        var size = !folder && info is FileInfo { Exists: true } file ? file.Length : 0;
        return new FileItem
        {
            Path = info.FullName,
            Name = _options.DisplayName?.Invoke(info.FullName) ?? info.Name,
            IsFolder = folder,
            Size = size,
            Modified = info.LastWriteTime,
            Location = location,
            TypeText = _strings.TypeOf(info.Name, folder),
            SizeText = folder ? string.Empty : _strings.FormatSize(size),
            ModifiedText = _strings.FormatDate(info.LastWriteTime),
        };
    }

    // === Selection ===

    public void SelectOnly(FileItem item)
    {
        foreach (var other in _all)
            other.IsSelected = ReferenceEquals(other, item);
        _anchor = item;
        SelectionChanged?.Invoke();
    }

    public void Toggle(FileItem item)
    {
        if (_options.Mode == FileExplorerMode.PickFile && !item.IsSelected)
        {
            SelectOnly(item);
            return;
        }

        item.IsSelected = !item.IsSelected;
        _anchor = item;
        SelectionChanged?.Invoke();
    }

    /// <summary>Shift + click: from the last selected item to this one.</summary>
    public void SelectTo(FileItem item)
    {
        var from = _anchor is null ? -1 : IndexOf(_anchor);
        var to = IndexOf(item);
        if (from < 0 || to < 0 || _options.Mode == FileExplorerMode.PickFile)
        {
            SelectOnly(item);
            return;
        }

        for (var i = 0; i < Items.Count; i++)
            Items[i].IsSelected = i >= Math.Min(from, to) && i <= Math.Max(from, to);
        SelectionChanged?.Invoke();
    }

    public void SelectAll(bool selected)
    {
        if (selected && _options.Mode == FileExplorerMode.PickFile)
            return;
        foreach (var item in Items)
            item.IsSelected = selected;
        SelectionChanged?.Invoke();
    }

    public void Select(IEnumerable<string> paths)
    {
        var wanted = paths.ToList();
        // The user went to another folder while the files were being copied.
        if (!Items.Any(i => wanted.Any(p => FileAccessRules.Same(p, i.Path))))
            return;
        foreach (var item in Items)
            item.IsSelected = wanted.Any(p => FileAccessRules.Same(p, item.Path));
        _anchor = Items.FirstOrDefault(i => i.IsSelected);
        SelectionChanged?.Invoke();
    }

    public int IndexOf(FileItem item)
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (ReferenceEquals(Items[i], item))
                return i;
        }

        return -1;
    }

    /// <summary>Moves the keyboard position; returns its index.</summary>
    public int MoveCurrent(int delta, bool extend = false)
    {
        if (Items.Count == 0)
            return -1;
        var from = Current is null ? -1 : IndexOf(Current);
        if (from < 0 && Items.FirstOrDefault(i => i.IsSelected) is { } selected)
            from = IndexOf(selected);
        var to = delta switch
        {
            int.MinValue => 0,
            int.MaxValue => Items.Count - 1,
            _ when from < 0 => delta < 0 ? Items.Count - 1 : 0,
            _ => (int)Math.Clamp((long)from + delta, 0, Items.Count - 1),
        };
        SetCurrent(Items[to]);
        if (extend)
            SelectTo(Items[to]);
        else
            SelectOnly(Items[to]);
        return to;
    }

    public void SetCurrent(FileItem? item)
    {
        if (Current is not null)
            Current.IsCurrent = false;
        Current = item;
        if (item is not null)
            item.IsCurrent = true;
    }

    public void MarkCut(IReadOnlyCollection<string> paths)
    {
        foreach (var item in _all)
            item.IsCut = paths.Contains(item.Path);
    }

    // === Names ===

    /// <summary>What is wrong with a new name; <c>null</c> — nothing. Rules of flash drives (FAT) are used everywhere.</summary>
    public static string? CheckName(string name, string folder, string? current, FileExplorerStrings strings)
    {
        name = name.Trim();
        if (name.Length == 0)
            return strings.NameEmpty;
        if (name.Any(c => c < ' ' || "\\/:*?\"<>|".Contains(c)))
            return strings.NameBadChars;
        if (System.Text.Encoding.UTF8.GetByteCount(name) > 255 - FileOperations.PartSuffix.Length)
            return strings.NameTooLong;
        var stem = name.Split('.')[0].ToUpperInvariant();
        if (name.EndsWith('.') || name is "." or ".." || stem is "CON" or "PRN" or "AUX" or "NUL"
            || stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsAsciiDigit(stem[3]))
            return strings.NameReserved;
        var target = Path.Combine(folder, name);
        if (current is not null && string.Equals(Path.GetFileName(current), name, StringComparison.OrdinalIgnoreCase))
            return null;
        return File.Exists(target) || Directory.Exists(target) ? strings.NameTaken : null;
    }
}
