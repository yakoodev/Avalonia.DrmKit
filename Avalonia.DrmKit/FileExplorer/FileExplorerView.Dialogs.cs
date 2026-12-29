using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.DrmKit.OnScreenKeyboard;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Avalonia.DrmKit.FileExplorer;

internal sealed record MenuEntry(FxGlyph Glyph, string Text, Action Action, bool Enabled = true);

// Menus, dialogs and the preview. All of it is drawn inside the control: popups and windows are not needed on DRM.
public sealed partial class FileExplorerView
{
    private const int PreviewBytes = 4096;
    private const int ViewerBytes = 512 * 1024;
    private const long ImageLimit = 40L << 20;

    private readonly SemaphoreSlim _dialogs = new(1, 1);
    private TaskCompletionSource<object?>? _dialog;
    private string? _previewed;

    // === Menus ===

    private void ShowFileMenu(FilePane pane, FileItem? item, Point at)
    {
        Activate(pane);
        var selected = pane.Model.Selection;
        var entries = new List<MenuEntry>();
        if (item is not null)
        {
            if (selected.Count == 1)
                entries.Add(new MenuEntry(item.IsFolder ? FxGlyph.Folder : item.Glyph, _strings.Open, () => { if (item.IsFolder) _ = OpenAsync(pane, item.Path); else _ = ShowFileAsync(item); }));
            if (CopyButton.IsVisible)
                entries.Add(new MenuEntry(FxGlyph.Copy, _strings.Copy, () => OnCopy(null, new RoutedEventArgs())));
            if (CanChange(selected, FileExplorerAccess.Delete))
                entries.Add(new MenuEntry(FxGlyph.Cut, _strings.Cut, () => OnCut(null, new RoutedEventArgs())));
            if (selected.Count == 1 && CanChange(selected, FileExplorerAccess.Rename))
                entries.Add(new MenuEntry(FxGlyph.Rename, _strings.Rename, () => OnRename(null, new RoutedEventArgs())));
            entries.Add(new MenuEntry(FxGlyph.Info, _strings.Properties, () => OnInfo(null, new RoutedEventArgs())));
            if (CanChange(selected, FileExplorerAccess.Delete))
                entries.Add(new MenuEntry(FxGlyph.Delete, _strings.Delete, () => OnDelete(null, new RoutedEventArgs())));
        }
        else if (pane.Model.CurrentPath is not null)
        {
            if (Can(FileExplorerAccess.CreateFolder))
                entries.Add(new MenuEntry(FxGlyph.FolderAdd, _strings.NewFolderTitle, () => OnNewFolder(null, new RoutedEventArgs())));
            if (Can(FileExplorerAccess.Paste))
                entries.Add(new MenuEntry(FxGlyph.Paste, _strings.Paste, () => OnPaste(null, new RoutedEventArgs()), CanPaste));
            if (_options.Mode is FileExplorerMode.Browse or FileExplorerMode.PickFiles)
                entries.Add(new MenuEntry(FxGlyph.Check, _strings.SelectAll, () => pane.Model.SelectAll(true), pane.Model.Items.Count > 0));
            entries.Add(new MenuEntry(FxGlyph.Refresh, _strings.Refresh, () => _ = pane.Model.ReloadAsync()));
            entries.Add(new MenuEntry(FxGlyph.Info, _strings.Properties, () => OnInfo(null, new RoutedEventArgs())));
        }

        ShowMenu(at, entries);
    }

    private void ShowPlacesMenu(Point at)
        => ShowMenu(at, _options.Places.Select(p => new MenuEntry(FxGlyph.Folder, p.Title, () => _ = OpenAsync(_active, p.Path)))
            .Concat(_drives.Select(d => new MenuEntry(d.IsRemovable ? FxGlyph.Usb : FxGlyph.Disk, d.Title, () => _ = OpenAsync(_active, d.Path))))
            // On a narrow screen there is no list of drives with its own eject button.
            .Concat(Side.IsVisible || _options.Eject is null ? Array.Empty<MenuEntry>()
                : _drives.Where(d => d.IsRemovable).Select(d => new MenuEntry(FxGlyph.Eject, $"{_strings.Eject}: {d.Title}", () => _ = EjectAsync(d)))));

    private void ShowMenu(Point at, IEnumerable<MenuEntry> entries)
    {
        MenuList.Children.Clear();
        foreach (var entry in entries)
        {
            var button = MenuButton(entry.Glyph, entry.Text, true);
            button.IsEnabled = entry.Enabled;
            button.Click += (_, _) =>
            {
                CloseMenu();
                entry.Action();
            };
            MenuList.Children.Add(button);
        }

        if (MenuList.Children.Count == 0)
            return;
        MenuLayer.IsVisible = true;
        MenuCard.MaxHeight = Math.Max(120, Space.Bounds.Height - 24);
        MenuCard.Margin = default;
        MenuCard.Measure(new Size(Math.Max(0, Space.Bounds.Width - 24), MenuCard.MaxHeight));
        var size = MenuCard.DesiredSize;
        MenuCard.Margin = new Thickness(
            Math.Clamp(at.X, 12, Math.Max(12, Space.Bounds.Width - size.Width - 12)),
            Math.Clamp(at.Y, 12, Math.Max(12, Space.Bounds.Height - size.Height - 12)), 0, 0);
    }

    private void MoveInMenu(int step)
    {
        var buttons = MenuList.Children.OfType<Button>().Where(b => b.IsEnabled).ToList();
        if (buttons.Count == 0)
            return;
        var now = buttons.FindIndex(b => b.IsFocused);
        buttons[now < 0 ? (step > 0 ? 0 : buttons.Count - 1) : (now + step + buttons.Count) % buttons.Count].Focus(NavigationMethod.Directional);
    }

    private void CloseMenu()
    {
        MenuLayer.IsVisible = false;
        Focus();
    }

    private void OnMenuLayerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, MenuLayer))
            CloseMenu();
        e.Handled = true;
    }

    // === Dialogs ===

    /// <summary>Shows a dialog and waits for the answer; a question from the background waits for the one on the screen.</summary>
    private async Task<object?> ShowDialogAsync(Control content, bool top = false, double maxWidth = 640)
    {
        await _dialogs.WaitAsync().ConfigureAwait(true);
        try
        {
            if (_life.IsCancellationRequested)
                return null;
            CloseMenu();
            _dialog = new TaskCompletionSource<object?>();
            DialogContent.Content = content;
            DialogCard.MaxWidth = maxWidth;
            // A dialog with a text field goes to the top: the on-screen keyboard takes the bottom.
            DialogCard.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Center;
            DialogLayer.IsVisible = true;
            // Focus leaves the button under the shade, or Enter would press it again.
            Dispatcher.UIThread.Post(() => (content.Tag as InputElement ?? this).Focus(), DispatcherPriority.Loaded);
            return await _dialog.Task.ConfigureAwait(true);
        }
        finally
        {
            DialogLayer.IsVisible = false;
            DialogContent.Content = null;
            _dialog = null;
            _dialogs.Release();
            Focus();
        }
    }

    private Button DialogButton(string text, string look, object? answer)
    {
        var button = new Button { Content = text };
        button.Classes.Add("fx");
        button.Classes.Add("wide");
        if (look.Length > 0)
            button.Classes.Add(look);
        button.Click += (_, _) => _dialog?.TrySetResult(answer);
        return button;
    }

    private static TextBlock Text(string text, params string[] classes)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.Classes.AddRange(classes);
        return block;
    }

    private static WrapPanel Buttons(params Control[] buttons)
    {
        var panel = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, ItemSpacing = 10, LineSpacing = 10, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.AddRange(buttons);
        return panel;
    }

    private Task<object?> AskAsync(string title, string text, params (string Text, string Look, object Answer)[] buttons)
    {
        var panel = new StackPanel { Spacing = 12, Children = { Text(title, "fx-title") } };
        if (text.Length > 0)
            panel.Children.Add(Text(text, "fx-dim"));
        panel.Children.Add(Buttons(buttons.Select(b => (Control)DialogButton(b.Text, b.Look, b.Answer)).ToArray()));
        return ShowDialogAsync(panel);
    }

    private Task ShowErrorsAsync(string title, IReadOnlyList<FileError> errors)
    {
        var lines = errors.Take(4).Select(e => e.Problem == FileProblem.NoSpace && long.TryParse(e.Details, out var need)
            ? _strings.F(_strings.ErrorNeedSpace, _strings.FormatSize(need))
            : e.Path.Length == 0 ? _strings.Explain(e) : $"{TitleOf(e.Path)}: {_strings.Explain(e)}").ToList();
        if (errors.Count > lines.Count)
            lines.Add(_strings.F(_strings.AndMore, errors.Count - lines.Count));
        return AskAsync(_strings.NotAll, (title == _strings.NotAll ? string.Empty : title + "\n") + string.Join("\n", lines), (_strings.Ok, "go", "ok"));
    }

    private async Task<FileConflictAnswer> AskConflictAsync(FileConflict conflict)
    {
        var all = false;
        var box = new Border { Margin = default, Child = new FxIcon { Glyph = FxGlyph.Check, Width = 18, Height = 18 } };
        box.Classes.Add("fx-box");
        var check = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { box, new TextBlock { Text = _strings.ConflictForAll, VerticalAlignment = VerticalAlignment.Center } } },
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(0, 0, 13, 0),
        };
        check.Classes.Add("fx");
        AutomationProperties.SetName(check, _strings.ConflictForAll);
        check.Click += (_, _) => box.Classes.Set("on", all = !all);
        var panel = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Text(_strings.F(_strings.ConflictTitle, Path.GetFileName(conflict.Target)), "fx-title"),
                Text(Describe(_strings.ConflictNew, conflict.Source), "fx-dim"),
                Text(Describe(_strings.ConflictOld, conflict.Target), "fx-dim"),
                check,
                Buttons(DialogButton(_strings.Skip, "", FileConflictChoice.Skip), DialogButton(_strings.KeepBoth, "", FileConflictChoice.KeepBoth),
                    DialogButton(_strings.Replace, "go", FileConflictChoice.Replace)),
            },
        };
        var answer = await ShowDialogAsync(panel).ConfigureAwait(true);
        return new FileConflictAnswer(answer as FileConflictChoice? ?? FileConflictChoice.Cancel, all);

        string Describe(string format, string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? _strings.F(format, _strings.FormatSize(info.Length), _strings.FormatDate(info.LastWriteTime)) : string.Empty;
        }
    }

    private async Task<string?> AskNameAsync(string title, string name, string button, int selectLength, Func<string, string?> check)
    {
        var box = new TextBox { Text = name, FontSize = 20, MinHeight = 54, MinWidth = 380, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 200 };
        KeyboardOverlay.SetIsEnabled(box, true);
        // Came here by finger: the keyboard is needed at once, without one more touch of the field.
        KeyboardOverlay.SetOpenOnProgrammaticFocus(box, _byTouch);
        OnScreenKeyboardField.SetTitle(box, title);
        AutomationProperties.SetName(box, title);
        var error = Text(string.Empty, "fx-error", "fx-small");
        error.MinHeight = 20;
        var ok = new Button { Content = button };
        ok.Classes.AddRange(new[] { "fx", "wide", "go" });
        ok.Click += (_, _) => Accept();
        box.TextChanged += (_, _) => error.Text = string.IsNullOrEmpty(box.Text) ? string.Empty : check(box.Text);
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            Accept();
            e.Handled = true;
        };
        box.AttachedToVisualTree += (_, _) => (box.SelectionStart, box.SelectionEnd) = (0, selectLength);
        var panel = new StackPanel { Spacing = 10, Tag = box, Children = { Text(title, "fx-title"), box, error, Buttons(DialogButton(_strings.Cancel, "", null), ok) } };
        return await ShowDialogAsync(panel, top: true).ConfigureAwait(true) as string;

        void Accept()
        {
            var text = (box.Text ?? string.Empty).Trim();
            if (check(text) is { } problem)
                error.Text = problem;
            else
                _dialog?.TrySetResult(text);
        }
    }

    // === Properties ===

    private async void OnInfo(object? sender, RoutedEventArgs e)
    {
        if (_active.Model.CurrentPath is not { } here)
            return;
        var selected = _active.Model.Selection;
        var paths = selected.Count > 0 ? selected.Select(i => i.Path).ToList() : new List<string> { here };
        var one = paths.Count == 1 ? paths[0] : null;
        var isFolder = one is not null && Directory.Exists(one);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 18, RowSpacing = 10 };
        var size = Row(_strings.Size, "…");
        var contains = one is null || isFolder ? Row(_strings.Contains, "…") : null;
        if (one is not null)
        {
            Row(_strings.Type, _strings.TypeOf(one, isFolder));
            Row(_strings.Place, string.Join(" › ", TrailOf(FileAccessRules.Same(one, here) ? here : Path.GetDirectoryName(one)!).Select(t => t.Title)));
            Row(_strings.Modified, _strings.FormatDate(File.GetLastWriteTime(one)));
        }

        using var stop = new CancellationTokenSource();
        var counting = CountAsync();
        await ShowDialogAsync(new StackPanel
        {
            Spacing = 16,
            Children = { Text(one is null ? _strings.F(_strings.Selected, paths.Count) : TitleOf(one), "fx-title"), grid, Buttons(DialogButton(_strings.Close, "go", null)) },
        }).ConfigureAwait(true);
        stop.Cancel();
        await counting.ConfigureAwait(true);

        TextBlock Row(string name, string value)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = Text(name, "fx-dim");
            var text = Text(value);
            Grid.SetRow(label, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(label);
            grid.Children.Add(text);
            return text;
        }

        async Task CountAsync()
        {
            try
            {
                var (files, folders, bytes) = await Task.Run(() => Count(paths, stop.Token)).ConfigureAwait(true);
                size.Text = _strings.FormatSize(bytes);
                if (contains is not null)
                    contains.Text = _strings.F(_strings.FilesCount, files, folders);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    internal static (int Files, int Folders, long Bytes) Count(IEnumerable<string> paths, CancellationToken ct)
    {
        int files = 0, folders = 0;
        long bytes = 0;
        var queue = new Stack<string>();
        foreach (var path in paths)
        {
            // The folder itself is not counted, only what is in it.
            if (Directory.Exists(path)) queue.Push(path); else AddFile(new FileInfo(path));
        }

        while (queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                foreach (var child in new DirectoryInfo(queue.Pop()).EnumerateFileSystemInfos())
                {
                    if (child is DirectoryInfo && child.LinkTarget is null)
                    {
                        folders++;
                        queue.Push(child.FullName);
                    }
                    else if (child is FileInfo file)
                    {
                        AddFile(file);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return (files, folders, bytes);

        void AddFile(FileInfo file)
        {
            files++;
            if (file.LinkTarget is null && file.Exists)
                bytes += file.Length;
        }
    }

    // === Preview ===

    private void ShowPreview()
    {
        var item = HasRoomForPreview && _active.Model.Selection is { Count: 1 } one ? one[0] : null;
        Preview.IsVisible = item is not null;
        if (item?.Path == _previewed)
            return;
        _previewed = item?.Path;
        PreviewInfo.Children.Clear();
        PreviewContent.Content = null;
        if (item is null)
            return;
        var name = Text(item.Name);
        name.FontWeight = FontWeight.SemiBold;
        PreviewInfo.Children.Add(name);
        PreviewInfo.Children.Add(Text(item.TypeText + (item.IsFolder ? string.Empty : ", " + item.SizeText), "fx-dim"));
        PreviewInfo.Children.Add(Text($"{_strings.Modified} {item.ModifiedText}", "fx-dim"));
        PreviewButton.IsVisible = !item.IsFolder;
        if (!item.IsFolder)
            _ = LoadPreviewAsync(item);
    }

    private async Task LoadPreviewAsync(FileItem item)
    {
        var (image, text) = await Task.Run(() => ReadFile(item.Path, PreviewBytes, 420)).ConfigureAwait(true);
        if (_previewed != item.Path || _life.IsCancellationRequested)
        {
            image?.Dispose();
            return;
        }

        if (image is not null)
            PreviewContent.Content = new Image { Source = image, Stretch = Stretch.Uniform };
        else if (text is not null)
            PreviewContent.Content = new TextBlock { Text = string.Join('\n', text.Take(12)), FontFamily = FontFamily.Default, FontSize = 13, TextWrapping = TextWrapping.NoWrap };
        else
            PreviewContent.Content = new FxIcon { Glyph = item.Glyph, Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    private void OnPreviewClick(object? sender, RoutedEventArgs e)
    {
        if (_active.Model.Selection is { Count: 1 } selected)
            _ = ShowFileAsync(selected[0]);
    }

    /// <summary>The file over the whole screen.</summary>
    private async Task ShowFileAsync(FileItem item)
    {
        var width = Math.Max(300, Space.Bounds.Width - 90);
        var height = Math.Max(120, Space.Bounds.Height - 220);
        var (image, text) = await Task.Run(() => ReadFile(item.Path, ViewerBytes, (int)width)).ConfigureAwait(true);
        Control content;
        if (image is not null)
        {
            content = new Image { Source = image, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = width, MaxHeight = height };
        }
        else if (text is not null)
        {
            content = new ScrollViewer
            {
                Width = width,
                Height = height,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new ItemsControl
                {
                    ItemsSource = text,
                    ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel()),
                    ItemTemplate = new FuncDataTemplate<string>((line, _) => new TextBlock { Text = line, TextWrapping = TextWrapping.NoWrap, FontSize = 16 }),
                },
            };
        }
        else
        {
            content = Text(_strings.NoPreview, "fx-dim");
        }

        await ShowDialogAsync(new StackPanel { Spacing = 14, Children = { Text(item.Name, "fx-title"), content, Buttons(DialogButton(_strings.Close, "go", null)) } }, maxWidth: width + 60).ConfigureAwait(true);
        image?.Dispose();
    }

    internal static (Bitmap? Image, IReadOnlyList<string>? Text) ReadFile(string path, int textBytes, int imageWidth)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (FileKinds.Of(path) == FileKind.Image)
                return stream.Length > ImageLimit ? (null, null) : (Bitmap.DecodeToWidth(stream, imageWidth), null);
            if (!FileKinds.IsText(path))
                return (null, null);
            var buffer = new byte[Math.Min(textBytes, stream.Length)];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            // A binary file under the name of a text one.
            if (Array.IndexOf(buffer, (byte)0, 0, read) >= 0)
                return (null, null);
            using var reader = new StreamReader(new MemoryStream(buffer, 0, read), System.Text.Encoding.UTF8);
            var lines = new List<string>();
            while (reader.ReadLine() is { } line)
                lines.Add(line.Replace('\t', ' '));
            return (null, lines);
        }
        catch (Exception)
        {
            // A broken picture throws whatever the decoder likes; there is simply no preview.
            return (null, null);
        }
    }
}
