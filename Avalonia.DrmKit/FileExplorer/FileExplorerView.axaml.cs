using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.DrmKit.OnScreenKeyboard;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Avalonia.DrmKit.FileExplorer;

/// <summary>The explorer itself. Put it on your own screen, or use <see cref="FileExplorer.ShowAsync"/>.</summary>
public sealed partial class FileExplorerView : UserControl
{
    private readonly FileExplorerOptions _options;
    private readonly FileExplorerStrings _strings;
    private readonly FileAccessRules _rules;
    private readonly CancellationTokenSource _life = new();
    private readonly DispatcherTimer _drivesTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _searchTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private IReadOnlyList<FileExplorerDrive> _drives = Array.Empty<FileExplorerDrive>();
    private FilePane _active;
    private FileExplorerLayout _layout;
    private bool _started, _readingDrives, _settingSearch, _byTouch;

    /// <summary>For the designer.</summary>
    public FileExplorerView() : this(new FileExplorerOptions()) { }

    /// <summary>Creates the explorer.</summary>
    public FileExplorerView(FileExplorerOptions options)
    {
        _options = options;
        _strings = options.Strings ?? FileExplorerStrings.For(System.Globalization.CultureInfo.CurrentUICulture);
        _rules = new FileAccessRules(options);
        InitializeComponent();
        _active = First;
        foreach (var pane in Panes)
        {
            pane.Init(new FilePaneModel(options, _rules, _strings), _strings);
            pane.Activated += Activate;
            pane.Opened += (p, item) => _ = OpenAsync(p, item.Path);
            pane.MenuRequested += ShowFileMenu;
            pane.PlacesRequested += (p, at) => { Activate(p); ShowPlacesMenu(at); };
            pane.Model.ItemsChanged += () => OnFolderChanged(pane);
            pane.Model.SelectionChanged += () => { if (pane == _active) ShowState(); };
        }

        if (options.Scale is > 0 and not 1)
            Scaler.LayoutTransform = new ScaleTransform(options.Scale, options.Scale);
        SetTexts();
        SetLayout(options.Mode == FileExplorerMode.Browse || options.Layout != FileExplorerLayout.TwoPanes ? options.Layout : FileExplorerLayout.Table);
        Main.SizeChanged += (_, _) => FitWidth();
        CrumbScroll.SizeChanged += (_, _) => FitCrumbs();
        AddHandler(KeyDownEvent, OnKey);
        _drivesTimer.Tick += (_, _) => _ = ReadDrivesAsync();
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); _ = _active.Model.SearchAsync(SearchBox.Text ?? string.Empty); };
        AddHandler(PointerPressedEvent, (_, e) => _byTouch = e.Pointer.Type == PointerType.Touch, RoutingStrategies.Tunnel, true);
        SearchBox.TextChanged += (_, _) =>
        {
            SearchClear.IsVisible = !string.IsNullOrEmpty(SearchBox.Text);
            SearchIcon.IsVisible = !SearchClear.IsVisible;
            if (_settingSearch)
                return;
            _searchTimer.Stop();
            _searchTimer.Start();
        };
    }

    /// <summary>The user closed the explorer or made a choice.</summary>
    public event EventHandler<FileExplorerClosedEventArgs>? Closed;

    internal InputElement MenuSpace => Space;
    internal FilePane ActivePane => _active;
    internal bool MenuShown => MenuLayer.IsVisible;
    internal bool DialogShown => DialogLayer.IsVisible;
    private IEnumerable<FilePane> Panes => new[] { First, Second };
    private bool IsPicker => _options.Mode != FileExplorerMode.Browse;

    /// <inheritdoc />
    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_started)
            return;
        _started = true;
        Focus();
        await ReadDrivesAsync().ConfigureAwait(true);
        if (_life.IsCancellationRequested)
            return; // closed while a slow drive was answering
        _drivesTimer.Start();
        if (_options.StartPath is not { } start || !await First.Model.OpenAsync(start).ConfigureAwait(true))
            await OpenDefaultAsync(First).ConfigureAwait(true);
        if (_layout == FileExplorerLayout.TwoPanes)
            await FillSecondAsync().ConfigureAwait(true);
        ShowState();
    }

    /// <summary>Stops everything that runs: the control is going away.</summary>
    internal void Stop()
    {
        _life.Cancel();
        _operation?.Cancel();
        _drivesTimer.Stop();
        _searchTimer.Stop();
        foreach (var pane in Panes)
            pane.Model.StopLoading();
        foreach (var watcher in _watchers.Values)
            watcher.Dispose();
        _watchers.Clear();
        _dialog?.TrySetResult(null);
    }

    private void SetTexts()
    {
        foreach (var (control, text) in new (Control, string)[]
                 {
                     (BackButton, _strings.Back), (ForwardButton, _strings.Forward), (UpButton, _strings.Up), (PlacesButton, _strings.QuickAccess),
                     (SearchClear, _strings.Cancel), (CloseButton, _strings.Close), (NewFolderButton, _strings.NewFolderTitle), (CutButton, _strings.Cut),
                     (CopyButton, _strings.Copy), (PasteButton, _strings.Paste), (RenameButton, _strings.Rename), (DeleteButton, _strings.Delete),
                     (InfoButton, _strings.Properties), (TableButton, _strings.Table), (TilesButton, _strings.Tiles), (TwoPanesButton, _strings.TwoPanes),
                     (ToastClose, _strings.Close), (PreviewButton, _strings.Open),
                 })
        {
            AutomationProperties.SetName(control, text);
        }

        (NewFolderText.Text, CopyText.Text, PasteText.Text) = (_strings.NewFolder, _strings.Copy, _strings.Paste);
        SearchBox.PlaceholderText = _strings.Search;
        OnScreenKeyboardField.SetTitle(SearchBox, _strings.Search);
        ChooseButton.Content = _strings.Choose;
        ChooseButton.IsVisible = IsPicker;
        TwoPanesButton.IsVisible = !IsPicker;
    }

    // === Folders ===

    private Task OpenAsync(FilePane pane, string path)
    {
        Activate(pane);
        return OpenCore();

        async Task OpenCore()
        {
            if (!await pane.Model.OpenAsync(path).ConfigureAwait(true))
                ShowToast(_strings.CannotOpen, Path.GetFileName(path));
            Focus();
        }
    }

    private async Task OpenDefaultAsync(FilePane pane)
    {
        foreach (var path in _options.Places.Select(p => p.Path).Concat(_drives.Select(d => d.Path)))
        {
            if (await pane.Model.OpenAsync(path).ConfigureAwait(true))
                return;
        }

        pane.Model.Leave();
    }

    private async Task FillSecondAsync()
    {
        if (Second.Model.CurrentPath is not null)
            return;
        if (_drives.FirstOrDefault(d => d.IsRemovable) is not { } flash || !await Second.Model.OpenAsync(flash.Path).ConfigureAwait(true))
            await OpenDefaultAsync(Second).ConfigureAwait(true);
    }

    private void Activate(FilePane pane)
    {
        if (_active == pane)
            return;
        _active = pane;
        ShowFrames();
        ShowCrumbs();
        ShowSearch();
        ShowState();
    }

    private void OnFolderChanged(FilePane pane)
    {
        Watch(pane);
        pane.Model.MarkCut(_clipboardCut ? _clipboard : Array.Empty<string>());
        ShowPlace(pane);
        if (pane != _active)
            return;
        ShowCrumbs();
        ShowSearch();
        ShowState();
    }

    private void ShowSearch()
    {
        // While the user is typing the box is ahead of the list.
        if (_searchTimer.IsEnabled && _active.Model.Filter.Length > 0)
            return;
        _settingSearch = true;
        _searchTimer.Stop();
        SearchBox.Text = _active.Model.Filter;
        _settingSearch = false;
        SearchClear.IsVisible = _active.Model.Filter.Length > 0;
        SearchIcon.IsVisible = !SearchClear.IsVisible;
    }

    /// <summary>The place or the drive the path lies in.</summary>
    private (string Title, string Path, FxGlyph Glyph)? RootOf(string path)
    {
        var real = FileAccessRules.RealPath(path);
        return _options.Places.Select(p => (p.Title, p.Path, Glyph: FxGlyph.Folder))
            .Concat(_drives.Select(d => (d.Title, d.Path, Glyph: d.IsRemovable ? FxGlyph.Usb : FxGlyph.Disk)))
            .Where(r => FileAccessRules.IsInside(real, FileAccessRules.RealPath(r.Path)))
            .OrderByDescending(r => FileAccessRules.RealPath(r.Path).Length)
            .Select(r => ((string, string, FxGlyph)?)r).FirstOrDefault();
    }

    private string TitleOf(string path)
    {
        if (RootOf(path) is { } root && FileAccessRules.Same(FileAccessRules.RealPath(root.Path), FileAccessRules.RealPath(path)))
            return root.Title;
        return _options.DisplayName?.Invoke(path) ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
    }

    private List<(string Title, string Path)> TrailOf(string path)
    {
        var trail = new List<(string, string)>();
        for (string? at = path; at is not null; at = _active.Model.ParentOf(at))
        {
            trail.Insert(0, (TitleOf(at), at));
            if (RootOf(path) is { } root && FileAccessRules.Same(FileAccessRules.RealPath(root.Path), FileAccessRules.RealPath(at)))
                break;
        }

        return trail;
    }

    private void ShowCrumbs()
    {
        Crumbs.Children.Clear();
        if (_active.Model.CurrentPath is not { } path)
            return;
        var trail = TrailOf(path);
        foreach (var (title, target) in trail)
        {
            if (Crumbs.Children.Count > 0)
            {
                var mark = new FxIcon { Glyph = FxGlyph.ChevronRight, Width = 14, Height = 14 };
                mark.Classes.Add("fx-dim-icon");
                Crumbs.Children.Add(mark);
            }

            var last = target == path;
            var button = new Button
            {
                Content = new TextBlock { Text = title, FontWeight = last ? FontWeight.SemiBold : FontWeight.Normal },
                Padding = new Thickness(9, 0),
                MinHeight = 46,
            };
            button.Classes.Add("fx");
            button.Click += (_, _) => _ = OpenAsync(_active, target);
            Crumbs.Children.Add(button);
        }

        FitCrumbs();
        Dispatcher.UIThread.Post(FitCrumbs, DispatcherPriority.Loaded);
    }

    /// <summary>The first folders of a long path are hidden whole, so that no half of a word is left at the edge.</summary>
    private void FitCrumbs()
    {
        var room = CrumbScroll.Viewport.Width;
        if (room <= 0)
            return;
        foreach (var child in Crumbs.Children)
        {
            child.IsVisible = true;
            child.Measure(Size.Infinity);
        }

        var need = Crumbs.Children.Sum(c => c.DesiredSize.Width);
        for (var i = 0; i < Crumbs.Children.Count - 1 && need > room; i++)
        {
            need -= Crumbs.Children[i].DesiredSize.Width;
            Crumbs.Children[i].IsVisible = false;
        }
    }

    private void ShowPlace(FilePane pane)
    {
        var path = pane.Model.CurrentPath;
        var root = path is null ? null : RootOf(path);
        var folder = path is null ? string.Empty : TitleOf(path);
        pane.SetPlace(root?.Glyph ?? FxGlyph.Folder, root is null || root.Value.Title == folder ? folder : $"{root.Value.Title} › {folder}");
    }

    // === Drives ===

    private async Task ReadDrivesAsync()
    {
        // A flash drive that is being written answers slowly: do not pile the requests up.
        if (_readingDrives)
            return;
        _readingDrives = true;
        IReadOnlyList<FileExplorerDrive> drives;
        try
        {
            drives = await Task.Run(() => FileDrives.Find(_options, _strings)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }
        finally
        {
            _readingDrives = false;
        }

        if (_life.IsCancellationRequested || _started && drives.SequenceEqual(_drives) && SideList.Children.Count > 0)
            return;
        var gone = _drives.Any(d => drives.All(n => n.Path != d.Path));
        var came = drives.Any(d => _drives.All(o => o.Path != d.Path));
        _drives = drives;
        _rules.SetDrives(drives);
        ShowSide();
        ShowSpace();
        if (gone)
        {
            foreach (var pane in Panes.Where(p => p.Model.CurrentPath is { } path && (!_rules.CanOpen(path) || !Directory.Exists(path))))
                await OpenDefaultAsync(pane).ConfigureAwait(true);
        }

        if (came && _drivesTimer.IsEnabled)
        {
            foreach (var pane in Panes.Where(p => p.IsVisible && p.Model.CurrentPath is null))
                await OpenDefaultAsync(pane).ConfigureAwait(true);
        }
    }

    private void ShowSide()
    {
        SideList.Children.Clear();
        if (_options.Places.Count > 0)
            SideList.Children.Add(Caption(_strings.QuickAccess, 2));
        foreach (var place in _options.Places)
            SideList.Children.Add(PlaceButton(place.Title, place.Path, FxGlyph.Folder));
        if (_drives.Count > 0)
            SideList.Children.Add(Caption(_strings.Drives, _options.Places.Count > 0 ? 12 : 2));
        foreach (var drive in _drives)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(PlaceButton(drive.Title, drive.Path, drive.IsRemovable ? FxGlyph.Usb : FxGlyph.Disk));
            if (drive.IsRemovable && _options.Eject is not null)
            {
                var eject = IconButton(FxGlyph.Eject, _strings.Eject, "fx-dim-icon");
                eject.Click += (_, _) => _ = EjectAsync(drive);
                Grid.SetColumn(eject, 1);
                row.Children.Add(eject);
            }

            SideList.Children.Add(row);
            if (drive.TotalBytes > 0)
                SideList.Children.Add(Meter(1 - (double)drive.FreeBytes / drive.TotalBytes));
        }

        MarkSide();

        TextBlock Caption(string text, double top)
        {
            var caption = new TextBlock { Text = text, Margin = new Thickness(10, top, 0, 5) };
            caption.Classes.Add("fx-dim");
            caption.Classes.Add("fx-small");
            return caption;
        }

        Button PlaceButton(string title, string path, FxGlyph glyph)
        {
            var button = MenuButton(glyph, title, false);
            button.Tag = path;
            button.Click += (_, _) => _ = OpenAsync(_active, path);
            return button;
        }

        Border Meter(double used)
        {
            var meter = new Border { Margin = new Thickness(46, 0, 12, 8) };
            meter.Classes.Add("fx-meter");
            var fill = new Border { Width = Math.Clamp(used, 0, 1) * 150 };
            fill.Classes.Add("fx-fill");
            meter.Child = fill;
            return meter;
        }
    }

    private void MarkSide()
    {
        var root = _active.Model.CurrentPath is { } path ? RootOf(path)?.Path : null;
        foreach (var button in SideList.GetLogicalButtons())
            button.Classes.Set("on", root is not null && Equals(button.Tag, root));
    }

    // === Look ===

    private void SetLayout(FileExplorerLayout layout)
    {
        _layout = layout;
        var two = layout == FileExplorerLayout.TwoPanes;
        PaneGrid.ColumnDefinitions = new ColumnDefinitions(two ? "*,*" : "*");
        // With one pane the other one is not drawn, whichever was active.
        First.IsVisible = two || _active == First;
        Second.IsVisible = two || _active == Second;
        Grid.SetColumn(Second, two ? 1 : 0);
        foreach (var pane in Panes)
            pane.Tiles = layout == FileExplorerLayout.Tiles;
        TableButton.Classes.Set("on", layout == FileExplorerLayout.Table);
        TilesButton.Classes.Set("on", layout == FileExplorerLayout.Tiles);
        TwoPanesButton.Classes.Set("on", two);
        ShowFrames();
        FitWidth();
    }

    private void ShowFrames()
    {
        foreach (var pane in Panes)
            pane.SetFrame(_layout == FileExplorerLayout.TwoPanes, pane == _active);
    }

    private void FitWidth()
    {
        var width = Main.Bounds.Width;
        if (width <= 0)
            return;
        var two = _layout == FileExplorerLayout.TwoPanes;
        Side.IsVisible = width >= (two ? 1100 : 900);
        SearchHost.Width = width >= 1100 ? 250 : width >= 900 ? 210 : 195;
        NewFolderText.IsVisible = CopyText.IsVisible = PasteText.IsVisible = width >= 960;
        SortText.IsVisible = width >= 900;
        ShowPreview();
    }

    private bool HasRoomForPreview => _layout != FileExplorerLayout.TwoPanes && Main.Bounds.Width >= 1100;

    /// <summary>Buttons, counters and the preview after any change.</summary>
    private void ShowState()
    {
        if (!_started)
            return;
        var model = _active.Model;
        var selected = model.Selection;
        (BackButton.IsEnabled, ForwardButton.IsEnabled, UpButton.IsEnabled) = (model.CanBack, model.CanForward, model.CanUp);
        NewFolderButton.IsEnabled = Can(FileExplorerAccess.CreateFolder);
        PasteButton.IsEnabled = CanPaste;
        CutButton.IsEnabled = CanChange(selected, FileExplorerAccess.Delete);
        DeleteButton.IsEnabled = CutButton.IsEnabled;
        CopyButton.IsEnabled = selected.Count > 0;
        RenameButton.IsEnabled = selected.Count == 1 && CanChange(selected, FileExplorerAccess.Rename);
        InfoButton.IsEnabled = model.CurrentPath is not null;
        // What is never allowed here is not shown at all.
        var any = AnyAccess;
        NewFolderButton.IsVisible = any.HasFlag(FileExplorerAccess.CreateFolder);
        CutButton.IsVisible = DeleteButton.IsVisible = any.HasFlag(FileExplorerAccess.Delete);
        PasteButton.IsVisible = CopyButton.IsVisible = any.HasFlag(FileExplorerAccess.Paste);
        RenameButton.IsVisible = any.HasFlag(FileExplorerAccess.Rename);
        Sep1.IsVisible = NewFolderButton.IsVisible && (CopyButton.IsVisible || CutButton.IsVisible);
        Sep2.IsVisible = CopyButton.IsVisible || CutButton.IsVisible || NewFolderButton.IsVisible;

        CountText.Text = _strings.F(_strings.Items, model.Items.Count);
        var bytes = selected.Sum(i => i.Size);
        SelectionText.Text = selected.Count == 0 ? PickHint : _strings.F(_strings.Selected, selected.Count) + (bytes > 0 ? ", " + _strings.FormatSize(bytes) : string.Empty);
        SortText.Text = model.Sort switch
        {
            FileExplorerSort.Modified => _strings.ByModified,
            FileExplorerSort.Type => _strings.ByType,
            FileExplorerSort.Size => _strings.BySize,
            _ => _strings.ByName,
        };
        AutomationProperties.SetName(SortButton, SortText.Text);
        ChooseButton.IsEnabled = Choice() is not null;
        MarkSide();
        ShowSpace();
        ShowPreview();
    }

    private string PickHint => _options.Mode switch
    {
        FileExplorerMode.PickFile => _strings.ChooseFile,
        FileExplorerMode.PickFiles => _strings.ChooseFiles,
        FileExplorerMode.PickFolder => _strings.ChooseFolder,
        _ => string.Empty,
    };

    private void ShowSpace()
    {
        var path = _active.Model.CurrentPath;
        var drive = path is null ? null : _drives.Where(d => FileAccessRules.IsInside(FileAccessRules.RealPath(path), d.Path)).MaxBy(d => d.Path.Length);
        SpaceText.Text = drive is null ? string.Empty : Format(drive.FreeBytes, drive.TotalBytes);
        if (drive is null && path is not null)
            _ = ReadAsync();

        string Format(long free, long total) => total > 0 ? _strings.F(_strings.Free, _strings.FormatSize(free), _strings.FormatSize(total)) : string.Empty;

        // A place on a disk that is not in the list.
        async Task ReadAsync()
        {
            var (free, total) = await Task.Run(() => FileDrives.SpaceOf(path)).ConfigureAwait(true);
            if (_active.Model.CurrentPath == path)
                SpaceText.Text = Format(free, total);
        }
    }

    private FileExplorerAccess AnyAccess
        => _options.Places.Select(p => p.Access ?? _options.Access).Append(_options.WholeDisk ? _options.Access : 0)
            .Append(_options.ShowRemovableDrives ? _options.RemovableAccess : 0).Aggregate((a, b) => a | b);

    // === Choice ===

    private IReadOnlyList<string>? Choice()
    {
        var selected = _active.Model.Selection;
        switch (_options.Mode)
        {
            case FileExplorerMode.PickFile or FileExplorerMode.PickFiles:
                return selected.Count > 0 && selected.All(i => !i.IsFolder) ? selected.Select(i => i.Path).ToList() : null;
            case FileExplorerMode.PickFolder:
                return selected.Count == 1 ? new[] { selected[0].Path } : selected.Count == 0 && _active.Model.CurrentPath is { } here ? new[] { here } : null;
            default:
                return null;
        }
    }

    private void OnChoose(object? sender, RoutedEventArgs e)
    {
        if (Choice() is { } paths)
            Closed?.Invoke(this, new FileExplorerClosedEventArgs(paths));
    }

    private async void OnClose(object? sender, RoutedEventArgs e)
    {
        if (_operation is not null)
        {
            var answer = await AskAsync(_strings.CloseBusy, _strings.CloseBusyText, (_strings.KeepWaiting, "", "wait"), (_strings.StopAndClose, "danger", "stop")).ConfigureAwait(true);
            if (!Equals(answer, "stop"))
                return;
            _operation?.Cancel();
        }

        Closed?.Invoke(this, new FileExplorerClosedEventArgs(null));
    }

    // === Buttons ===

    private void OnBack(object? sender, RoutedEventArgs e) => _ = _active.Model.BackAsync();
    private void OnForward(object? sender, RoutedEventArgs e) => _ = _active.Model.ForwardAsync();
    private void OnUp(object? sender, RoutedEventArgs e) => _ = _active.Model.UpAsync();
    private void OnTable(object? sender, RoutedEventArgs e) => SetLayout(FileExplorerLayout.Table);
    private void OnTiles(object? sender, RoutedEventArgs e) => SetLayout(FileExplorerLayout.Tiles);

    private void OnTwoPanes(object? sender, RoutedEventArgs e)
    {
        SetLayout(FileExplorerLayout.TwoPanes);
        _ = FillSecondAsync();
        if (First.Model.CurrentPath is null)
            _ = OpenDefaultAsync(First);
    }

    private void OnSearchClear(object? sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        _searchTimer.Stop();
        _ = _active.Model.SearchAsync(string.Empty);
        Focus();
    }

    private void OnPlaces(object? sender, RoutedEventArgs e) => ShowPlacesMenu(Below(PlacesButton));

    private void OnSort(object? sender, RoutedEventArgs e)
    {
        var model = _active.Model;
        ShowMenu(Below(SortButton), new[]
        {
            (FileExplorerSort.Name, _strings.ByName), (FileExplorerSort.Modified, _strings.ByModified),
            (FileExplorerSort.Type, _strings.ByType), (FileExplorerSort.Size, _strings.BySize),
        }.Select(s => new MenuEntry(s.Item1 != model.Sort ? FxGlyph.None : model.SortDescending ? FxGlyph.SortDown : FxGlyph.SortUp, s.Item2, () => model.SortBy(s.Item1))));
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (DialogLayer.IsVisible)
        {
            if (e.Key == Key.Escape)
            {
                _dialog?.TrySetResult(null);
                e.Handled = true;
            }

            return;
        }

        if (MenuLayer.IsVisible)
        {
            if (e.Key == Key.Escape)
                CloseMenu();
            else if (e.Key is Key.Up or Key.Down)
                MoveInMenu(e.Key == Key.Down ? 1 : -1);
            else
                return;
            e.Handled = true;
            return;
        }

        if (e.Source is TextBox)
        {
            if (e.Key is Key.Escape or Key.Enter or Key.Down)
            {
                if (e.Key == Key.Escape)
                    OnSearchClear(null, e);
                Focus();
                e.Handled = true;
            }

            return;
        }

        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var model = _active.Model;
        var step = _active.StepOf(e.Key);
        // Space and Enter on a focused button belong to the button.
        var onButton = e.Source is Button;
        Action? action = e.Key switch
        {
            Key.Left when alt => () => OnBack(null, e),
            Key.Right when alt => () => OnForward(null, e),
            Key.Up when alt => () => OnUp(null, e),
            _ when step != 0 && !alt && !control => () => _active.ScrollTo(model.MoveCurrent(step, e.KeyModifiers.HasFlag(KeyModifiers.Shift))),
            Key.Enter when !onButton => OpenSelected,
            Key.Back => () => OnUp(null, e),
            Key.Space when !onButton && model.Current is { } current => () => model.Toggle(current),
            Key.Escape when model.Selection.Count > 0 => () => model.SelectAll(false),
            Key.A when control => () => model.SelectAll(true),
            Key.F when control => () => SearchBox.Focus(),
            Key.C when control => () => OnCopy(null, e),
            Key.X when control => () => OnCut(null, e),
            Key.V when control => () => OnPaste(null, e),
            Key.F2 => () => OnRename(null, e),
            Key.Delete => () => OnDelete(null, e),
            Key.F5 => () => _ = model.ReloadAsync(),
            Key.F6 when _layout == FileExplorerLayout.TwoPanes => () => Activate(_active == First ? Second : First),
            _ => null,
        };
        if (action is null)
            return;
        action();
        e.Handled = true;
    }

    private void OpenSelected()
    {
        if (_active.Model.Selection is not { Count: 1 } selected)
            return;
        if (selected[0].IsFolder)
            _ = OpenAsync(_active, selected[0].Path);
        else if (Choice() is not null)
            OnChoose(null, new RoutedEventArgs());
        else
            _ = ShowFileAsync(selected[0]);
    }

    private Point Below(Control control) => control.TranslatePoint(new Point(0, control.Bounds.Height + 4), Space) ?? default;

    private static Button IconButton(FxGlyph glyph, string name, string iconClass = "")
    {
        var icon = new FxIcon { Glyph = glyph };
        if (iconClass.Length > 0)
            icon.Classes.Add(iconClass);
        var button = new Button { Content = icon };
        button.Classes.Add("fx");
        button.Classes.Add("sq");
        AutomationProperties.SetName(button, name);
        return button;
    }

    private static Button MenuButton(FxGlyph glyph, string text, bool plain)
    {
        var icon = new FxIcon { Glyph = glyph };
        icon.Classes.Add(plain ? "fx-dim-icon" : "fx-accent");
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(label, 1);
        var button = new Button
        {
            Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, Children = { icon, label } },
            Padding = new Thickness(10, 0),
        };
        button.Classes.Add("fx");
        button.Classes.Add("menu");
        AutomationProperties.SetName(button, text);
        return button;
    }
}

internal static class LogicalButtons
{
    public static IEnumerable<Button> GetLogicalButtons(this Panel panel)
        => panel.Children.SelectMany(c => c is Button b ? new[] { b } : c is Panel p ? p.GetLogicalButtons() : Array.Empty<Button>());
}
