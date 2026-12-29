using Avalonia.Controls;
using Avalonia.DrmKit.OnScreenKeyboard;
using Avalonia.Threading;

namespace Avalonia.DrmKit.FileExplorer;

/// <summary>
/// A touch file explorer drawn inside the app window. Works on DRM/framebuffer, where there are no system file dialogs
/// and no second window.
/// </summary>
/// <example>
/// <code>
/// var options = new FileExplorerOptions { Mode = FileExplorerMode.PickFile };
/// options.Places.Add(new FileExplorerPlace("Reports", "/var/lib/app/reports"));
/// var files = await FileExplorer.ShowAsync(this, options);
/// </code>
/// </example>
public static class FileExplorer
{
    /// <summary>
    /// Shows the explorer over the whole window of <paramref name="owner"/>. Returns the chosen paths, or <c>null</c> when it
    /// was closed without a choice (always in <see cref="FileExplorerMode.Browse"/>). Cancelling the token closes it.
    /// </summary>
    public static async Task<IReadOnlyList<string>?> ShowAsync(Visual owner, FileExplorerOptions options, CancellationToken cancellation = default)
    {
        Dispatcher.UIThread.VerifyAccess();
        var top = TopLevel.GetTopLevel(owner) ?? throw new InvalidOperationException("The owner is not on the screen.");
        // The same panel the on-screen keyboard lives in: the keyboard must be over the explorer.
        var host = KeyboardOverlay.FindOrCreateOverlayHost(top, null) ?? throw new InvalidOperationException("The window has no panel to show the explorer in.");
        var focused = top.FocusManager?.GetFocusedElement();
        var view = new FileExplorerView(options) { ZIndex = int.MaxValue - 1 };
        var closed = new TaskCompletionSource<IReadOnlyList<string>?>();
        view.Closed += (_, e) => closed.TrySetResult(e.Paths);
        if (host is Grid grid)
        {
            Grid.SetRowSpan(view, Math.Max(1, grid.RowDefinitions.Count));
            Grid.SetColumnSpan(view, Math.Max(1, grid.ColumnDefinitions.Count));
        }

        host.Children.Add(view);
        try
        {
            using (cancellation.Register(() => Dispatcher.UIThread.Post(() => closed.TrySetResult(null))))
                return await closed.Task.ConfigureAwait(true);
        }
        finally
        {
            view.Stop();
            host.Children.Remove(view);
            (focused as Avalonia.Input.InputElement)?.Focus();
        }
    }
}

/// <summary>What the user chose.</summary>
public sealed class FileExplorerClosedEventArgs : EventArgs
{
    internal FileExplorerClosedEventArgs(IReadOnlyList<string>? paths) => Paths = paths;

    /// <summary>Chosen paths; <c>null</c> — closed without a choice.</summary>
    public IReadOnlyList<string>? Paths { get; }
}
