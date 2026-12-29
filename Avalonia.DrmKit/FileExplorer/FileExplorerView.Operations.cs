using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Avalonia.DrmKit.FileExplorer;

// Copying, moving, deleting, renaming, ejecting and what the user sees meanwhile.
public sealed partial class FileExplorerView
{
    private readonly Dictionary<FilePane, FileSystemWatcher> _watchers = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly DispatcherTimer _reloadTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly HashSet<FilePane> _changed = new();
    private IReadOnlyList<string> _clipboard = Array.Empty<string>();
    private bool _clipboardCut;
    private CancellationTokenSource? _operation;

    private bool Can(FileExplorerAccess access) => _active.Model.CurrentPath is not null && _active.Model.Access.HasFlag(access);

    private bool CanPaste => _clipboard.Count > 0 && _operation is null && Can(FileExplorerAccess.Paste);

    private bool CanChange(IReadOnlyList<FileItem> items, FileExplorerAccess access)
        => items.Count > 0 && _operation is null && items.All(i => _rules.Of(i.Path).HasFlag(access));

    private void OnCopy(object? sender, RoutedEventArgs e) => TakeToClipboard(cut: false);

    private void OnCut(object? sender, RoutedEventArgs e)
    {
        if (CanChange(_active.Model.Selection, FileExplorerAccess.Delete))
            TakeToClipboard(cut: true);
    }

    private void TakeToClipboard(bool cut)
    {
        var selected = _active.Model.Selection;
        if (selected.Count == 0)
            return;
        (_clipboard, _clipboardCut) = (selected.Select(i => i.Path).ToList(), cut);
        MarkCut();
        ShowState();
    }

    private void MarkCut()
    {
        foreach (var pane in Panes)
            pane.Model.MarkCut(_clipboardCut ? _clipboard : Array.Empty<string>());
    }

    private async void OnPaste(object? sender, RoutedEventArgs e)
    {
        if (!CanPaste || _active.Model.CurrentPath is not { } folder)
            return;
        var (pane, sources, move) = (_active, _clipboard, _clipboardCut);
        if (move)
        {
            (_clipboard, _clipboardCut) = (Array.Empty<string>(), false);
            MarkCut();
        }

        var title = _strings.F(move ? _strings.Moving : _strings.Copying, TitleOf(folder));
        await RunAsync(title, move ? _strings.Moved : _strings.Copied, pane, async (progress, ct) =>
        {
            var result = await FileOperations.TransferAsync(sources, folder, move, conflict => Dispatcher.UIThread.InvokeAsync(() => AskConflictAsync(conflict)), progress, ct).ConfigureAwait(false);
            // The folder table of the flash drive is written too, not only the files.
            if (OperatingSystem.IsLinux() && result.Done > 0)
                Sync();
            return result;
        }).ConfigureAwait(true);
    }

    private async void OnDelete(object? sender, RoutedEventArgs e)
    {
        var (pane, items) = (_active, _active.Model.Selection);
        if (!CanChange(items, FileExplorerAccess.Delete))
            return;
        var title = items.Count == 1 ? _strings.F(_strings.DeleteOne, items[0].Name) : _strings.F(_strings.DeleteMany, items.Count);
        if (!Equals(await AskAsync(title, _strings.DeleteForever, (_strings.Cancel, "", "no"), (_strings.Delete, "danger", "yes")).ConfigureAwait(true), "yes") || _operation is not null)
            return;
        await RunAsync(_strings.Deleting, _strings.Deleted, pane, (progress, ct) => FileOperations.DeleteAsync(items.Select(i => i.Path).ToList(), progress, ct)).ConfigureAwait(true);
    }

    private async Task RunAsync(string title, string done, FilePane pane, Func<Action<FileProgress>, CancellationToken, Task<FileOperationResult>> work)
    {
        var operation = _operation = new CancellationTokenSource();
        ShowState();
        ShowProgress(title, null, null);
        var clock = Stopwatch.StartNew();
        FileOperationResult result;
        try
        {
            result = await work(p => Dispatcher.UIThread.Post(() =>
            {
                if (_operation == operation)
                    ShowProgress(title, p, clock.Elapsed);
            }), operation.Token).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            result = new FileOperationResult();
            result.Errors.Add(new FileError(string.Empty, FileOperations.Classify(ex), ex.Message));
        }

        _operation = null;
        if (_life.IsCancellationRequested)
            return;
        Toast.IsVisible = false;
        foreach (var other in Panes.Where(p => p.Model.CurrentPath is not null))
            await other.Model.ReloadAsync().ConfigureAwait(true);
        if (result.Created.Count > 0)
            pane.Model.Select(result.Created);
        await ReadDrivesAsync().ConfigureAwait(true);
        ShowState();
        var text = _strings.F(result.Cancelled ? _strings.Stopped : done, result.Done)
                   + (result.Skipped > 0 ? ", " + _strings.F(_strings.SkippedMore, result.Skipped) : string.Empty);
        if (result.Errors.Count == 0)
            ShowToast(text, string.Empty);
        else
            await ShowErrorsAsync(text, result.Errors).ConfigureAwait(true);
    }

    private void ShowProgress(string title, FileProgress? progress, TimeSpan? elapsed)
    {
        _toastTimer.Stop();
        ToastTitle.Text = title;
        ToastText.IsVisible = ToastMeter.IsVisible = true;
        ToastText.Text = progress is null ? _strings.Preparing : _strings.F(_strings.ProgressOf, progress.Name, Math.Min(progress.DoneItems + 1, progress.TotalItems), progress.TotalItems) + Left();
        var part = progress is null ? 0 : progress.TotalBytes > 0 ? (double)progress.DoneBytes / progress.TotalBytes : (double)progress.DoneItems / Math.Max(1, progress.TotalItems);
        ToastFill.Width = part * 376;
        Automation.AutomationProperties.SetName(ToastClose, _strings.Cancel);
        Toast.IsVisible = true;

        string Left()
        {
            // The first second says nothing about the speed.
            if (progress is null || progress.DoneBytes <= 0 || elapsed is not { TotalSeconds: >= 1 } time)
                return string.Empty;
            var seconds = time.TotalSeconds * (progress.TotalBytes - progress.DoneBytes) / progress.DoneBytes;
            return ", " + (seconds < 90 ? _strings.F(_strings.SecondsLeft, Math.Max(1, (int)Math.Ceiling(seconds))) : _strings.F(_strings.MinutesLeft, (int)Math.Ceiling(seconds / 60)));
        }
    }

    private void ShowToast(string title, string text)
    {
        // The progress is more important than a short message.
        if (_operation is not null)
            return;
        ToastTitle.Text = title;
        ToastText.Text = text;
        ToastText.IsVisible = text.Length > 0;
        ToastMeter.IsVisible = false;
        Automation.AutomationProperties.SetName(ToastClose, _strings.Close);
        Toast.IsVisible = true;
        _toastTimer.Stop();
        _toastTimer.Tick -= HideToast;
        _toastTimer.Tick += HideToast;
        _toastTimer.Start();
    }

    private void HideToast(object? sender, EventArgs e)
    {
        _toastTimer.Stop();
        if (_operation is null)
            Toast.IsVisible = false;
    }

    private void OnToastClose(object? sender, RoutedEventArgs e)
    {
        if (_operation is not null)
            _operation.Cancel();
        else
            HideToast(null, EventArgs.Empty);
    }

    // === New folder, new name ===

    private async void OnNewFolder(object? sender, RoutedEventArgs e)
    {
        var pane = _active;
        if (pane.Model.CurrentPath is not { } folder || !Can(FileExplorerAccess.CreateFolder))
            return;
        var free = Path.Combine(folder, _strings.NewFolderTitle);
        if (Directory.Exists(free) || File.Exists(free))
            free = FileOperations.FreeName(free);
        var name = await AskNameAsync(_strings.NewFolderTitle, Path.GetFileName(free), _strings.Create, Path.GetFileName(free).Length, n => FilePaneModel.CheckName(n, folder, null, _strings)).ConfigureAwait(true);
        if (name is null)
            return;
        var path = Path.Combine(folder, name);
        await ChangeAsync(pane, path, () => Directory.CreateDirectory(path)).ConfigureAwait(true);
    }

    private async void OnRename(object? sender, RoutedEventArgs e)
    {
        var pane = _active;
        if (pane.Model.Selection is not { Count: 1 } selected || !CanChange(selected, FileExplorerAccess.Rename))
            return;
        var item = selected[0];
        var old = Path.GetFileName(item.Path);
        var folder = Path.GetDirectoryName(item.Path)!;
        // The extension stays out of the selection: usually only the name is changed.
        var stem = item.IsFolder ? old.Length : Path.GetFileNameWithoutExtension(old).Length;
        var name = await AskNameAsync(_strings.Rename, old, _strings.Rename, stem, n => FilePaneModel.CheckName(n, folder, item.Path, _strings)).ConfigureAwait(true);
        if (name is null || name == old)
            return;
        var path = Path.Combine(folder, name);
        await ChangeAsync(pane, path, () =>
        {
            if (item.IsFolder) Directory.Move(item.Path, path); else File.Move(item.Path, path);
        }).ConfigureAwait(true);
    }

    private async Task ChangeAsync(FilePane pane, string path, Action change)
    {
        try
        {
            await Task.Run(change).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await ShowErrorsAsync(_strings.NotAll, new[] { new FileError(path, FileOperations.Classify(ex), ex.Message) }).ConfigureAwait(true);
            return;
        }

        await pane.Model.ReloadAsync().ConfigureAwait(true);
        pane.Model.Select(new[] { path });
        if (pane.Model.Items.FirstOrDefault(i => i.IsSelected) is { } item)
            pane.ScrollTo(pane.Model.IndexOf(item));
    }

    // === Eject ===

    private async Task EjectAsync(FileExplorerDrive drive)
    {
        if (_operation is not null)
        {
            await AskAsync(_strings.EjectBusy, string.Empty, (_strings.Ok, "go", "ok")).ConfigureAwait(true);
            return;
        }

        // An open folder keeps the drive busy.
        foreach (var pane in Panes.Where(p => p.Model.CurrentPath is { } path && FileAccessRules.IsInside(FileAccessRules.RealPath(path), FileAccessRules.RealPath(drive.Path))))
        {
            if (_watchers.Remove(pane, out var watcher))
                watcher.Dispose();
            var home = _options.Places.Select(p => p.Path).FirstOrDefault(p => !FileAccessRules.IsInside(p, drive.Path));
            if (home is null || !await pane.Model.OpenAsync(home).ConfigureAwait(true))
                pane.Model.Leave();
        }

        string? error;
        try
        {
            error = await _options.Eject!(drive).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        await ReadDrivesAsync().ConfigureAwait(true);
        if (error is null)
            ShowToast(_strings.Ejected, drive.Title);
        else
            await AskAsync(_strings.EjectFailed, error, (_strings.Ok, "go", "ok")).ConfigureAwait(true);
    }

    // === Changes made by other programs ===

    private void Watch(FilePane pane)
    {
        var path = pane.Model.CurrentPath;
        if (_watchers.TryGetValue(pane, out var old) && old.Path == path)
            return;
        _watchers.Remove(pane);
        old?.Dispose();
        if (path is null || _life.IsCancellationRequested)
            return;
        try
        {
            var watcher = new FileSystemWatcher(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += Changed;
            watcher.EnableRaisingEvents = true;
            _watchers[pane] = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // Without it the list is refreshed by hand.
        }

        void Changed(object sender, FileSystemEventArgs e) => Dispatcher.UIThread.Post(() =>
        {
            // The list is read again when our own copying ends.
            if (_operation is not null || _life.IsCancellationRequested)
                return;
            _changed.Add(pane);
            _reloadTimer.Tick -= ReloadChanged;
            _reloadTimer.Tick += ReloadChanged;
            _reloadTimer.Start();
        });
    }

    private void ReloadChanged(object? sender, EventArgs e)
    {
        _reloadTimer.Stop();
        foreach (var pane in _changed)
            _ = pane.Model.ReloadAsync();
        _changed.Clear();
    }

    [DllImport("libc", EntryPoint = "sync")]
    private static extern void Sync();
}
