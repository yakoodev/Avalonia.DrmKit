using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Avalonia.DrmKit.FileExplorer;

internal sealed record FileItemRow(IReadOnlyList<FileItem> Items);

/// <summary>The list of files of one pane: a table or tiles.</summary>
internal sealed partial class FilePane : UserControl
{
    public static readonly StyledProperty<bool> ShowDateProperty = AvaloniaProperty.Register<FilePane, bool>(nameof(ShowDate), true);
    public static readonly StyledProperty<bool> ShowTypeProperty = AvaloniaProperty.Register<FilePane, bool>(nameof(ShowType), true);
    public static readonly StyledProperty<double> TileWidthProperty = AvaloniaProperty.Register<FilePane, double>(nameof(TileWidth), 150);

    private FilePaneModel _model = null!;
    private FileExplorerStrings _strings = null!;
    private string? _shownPath;
    private bool _tiles;
    private int _columns = 1;
    private Press? _press;

    public FilePane()
    {
        InitializeComponent();
        AddHandler(ContextRequestedEvent, OnContextRequested);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        // A finger that scrolls the list takes the pointer away from the row.
        AddHandler(PointerCaptureLostEvent, (_, _) => _press = null, RoutingStrategies.Bubble, handledEventsToo: true);
        SizeChanged += (_, _) => FitColumns();
    }

    public bool ShowDate { get => GetValue(ShowDateProperty); set => SetValue(ShowDateProperty, value); }
    public bool ShowType { get => GetValue(ShowTypeProperty); set => SetValue(ShowTypeProperty, value); }
    public double TileWidth { get => GetValue(TileWidthProperty); set => SetValue(TileWidthProperty, value); }
    public FilePaneModel Model => _model;

    public event Action<FilePane>? Activated;
    public event Action<FilePane, FileItem>? Opened;
    /// <summary>Right button or a long press; the item is <c>null</c> on the empty space.</summary>
    public event Action<FilePane, FileItem?, Point>? MenuRequested;
    public event Action<FilePane, Point>? PlacesRequested;

    public void Init(FilePaneModel model, FileExplorerStrings strings)
    {
        (_model, _strings) = (model, strings);
        (SortName.Tag, SortModified.Tag, SortType.Tag, SortSize.Tag) = (FileExplorerSort.Name, FileExplorerSort.Modified, FileExplorerSort.Type, FileExplorerSort.Size);
        Automation.AutomationProperties.SetName(HeaderCheck, strings.SelectAll);
        model.ItemsChanged += ShowItems;
        model.SelectionChanged += ShowSelection;
        ShowItems();
    }

    public bool Tiles
    {
        get => _tiles;
        set
        {
            _tiles = value;
            Header.IsVisible = !value;
            FitColumns();
            ShowItems();
        }
    }

    public void SetFrame(bool titled, bool active)
    {
        PlaceButton.IsVisible = titled;
        Frame.Classes.Set("active", titled && active);
    }

    public void SetPlace(FxGlyph glyph, string title) => (PlaceIcon.Glyph, PlaceText.Text) = (glyph, title);

    private void FitColumns()
    {
        var width = Bounds.Width;
        if (width <= 0)
            return;
        (ShowDate, ShowType) = (width >= 520, width >= 690);
        (SortModified.IsVisible, SortType.IsVisible) = (ShowDate, ShowType);
        var columns = Math.Max(1, (int)((width - 14) / 150));
        TileWidth = Math.Floor((width - 14) / columns);
        if (columns == _columns)
            return;
        _columns = columns;
        if (_tiles)
            ShowItems();
    }

    private void ShowItems()
    {
        if (_model is null)
            return;
        var offset = _shownPath == _model.CurrentPath + "|" + _model.Filter ? Scroll.Offset : default;
        _shownPath = _model.CurrentPath + "|" + _model.Filter;
        // The rows of the old kind must not meet the template of the new one.
        List.ItemsSource = null;
        List.ItemTemplate = (IDataTemplate)Resources[_tiles ? "TileRowTemplate" : "RowTemplate"]!;
        List.ItemsSource = _tiles ? _model.Items.Chunk(_columns).Select(r => new FileItemRow(r)).ToList() : _model.Items;
        Dispatcher.UIThread.Post(() => Scroll.Offset = offset, DispatcherPriority.Loaded);

        EmptyText.IsVisible = _model.Items.Count == 0;
        EmptyText.Text = _model.CurrentPath is null ? _strings.NoPlaces : _model.Failed ? _strings.CannotOpen
            : _model.Filter.Length > 0 ? _strings.NothingFound : _strings.EmptyFolder;
        foreach (var (button, text) in new[] { (SortName, _strings.Name), (SortModified, _strings.Modified), (SortType, _strings.Type), (SortSize, _strings.Size) })
        {
            button.Content = !Equals(button.Tag, _model.Sort) ? text : new StackPanel
            {
                Orientation = Layout.Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    new TextBlock { Text = text },
                    new FxIcon { Glyph = _model.SortDescending ? FxGlyph.SortDown : FxGlyph.SortUp, Width = 15, Height = 15 },
                },
            };
            Automation.AutomationProperties.SetName(button, text);
        }
    }

    private void ShowSelection()
        => HeaderBox.Classes.Set("on", _model.Items.Count > 0 && _model.Items.All(i => i.IsSelected));

    public void ScrollTo(int index)
    {
        if (index >= 0)
            List.ScrollIntoView(_tiles ? index / _columns : index);
    }

    /// <summary>How many items the arrow or the page key passes.</summary>
    public int StepOf(Key key) => key switch
    {
        Key.Left => _tiles ? -1 : 0,
        Key.Right => _tiles ? 1 : 0,
        Key.Up => _tiles ? -_columns : -1,
        Key.Down => _tiles ? _columns : 1,
        Key.PageUp => -PageSize,
        Key.PageDown => PageSize,
        Key.Home => int.MinValue,
        Key.End => int.MaxValue,
        _ => 0,
    };

    private int PageSize => Math.Max(1, (int)(Scroll.Viewport.Height / (_tiles ? 136 : 50))) * (_tiles ? _columns : 1);

    private static FileItem? ItemOf(object? source) => (source as StyledElement)?.DataContext as FileItem;

    private sealed record Press(IPointer Pointer, Point At, Visual Source, FileItem? Item);

    // Not the Tapped event: two quick taps in one place are a double click for it, and the second tap — already on another
    // folder that opened under the finger — would be lost.
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        Activated?.Invoke(this);
        _press = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source is Visual source && source.GetSelfAndVisualAncestors().Contains(Scroll)
                 && !source.GetSelfAndVisualAncestors().OfType<Controls.Primitives.ScrollBar>().Any()
            ? new Press(e.Pointer, e.GetPosition(this), source, ItemOf(source))
            : null;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var press = _press;
        _press = null;
        if (press is null || press.Pointer != e.Pointer)
            return;
        var moved = e.GetPosition(this) - press.At;
        if (Math.Abs(moved.X) > 12 || Math.Abs(moved.Y) > 12)
            return;
        Tap(press.Source, press.Item, e.KeyModifiers);
        e.Handled = true;
    }

    private void Tap(Visual source, FileItem? item, KeyModifiers modifiers)
    {
        Focus();
        if (item is null)
        {
            _model.SelectAll(false);
            return;
        }

        _model.SetCurrent(null);
        if (modifiers.HasFlag(KeyModifiers.Shift))
            _model.SelectTo(item);
        else if (modifiers.HasFlag(KeyModifiers.Control) || source.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("fx-check")))
            _model.Toggle(item);
        else if (item.IsFolder)
            Opened?.Invoke(this, item);
        else
            _model.SelectOnly(item);
    }

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        var top = this.FindAncestorOfType<FileExplorerView>();
        if (top is null || e.Source is not Visual source || !source.GetSelfAndVisualAncestors().Contains(Scroll))
            return;
        // The finger is still down after a long press: its release is not a tap.
        _press = null;
        var item = ItemOf(source);
        if (item is { IsSelected: false })
            _model.SelectOnly(item);
        MenuRequested?.Invoke(this, item, e.TryGetPosition(top.MenuSpace, out var point) ? point : source.TranslatePoint(default, top.MenuSpace) ?? default);
        e.Handled = true;
    }

    private void OnSortClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: FileExplorerSort sort })
            _model.SortBy(sort);
    }

    private void OnHeaderCheck(object? sender, RoutedEventArgs e) => _model.SelectAll(!_model.Items.All(i => i.IsSelected));

    private void OnPlaceClick(object? sender, RoutedEventArgs e)
    {
        if (this.FindAncestorOfType<FileExplorerView>() is { } top)
            PlacesRequested?.Invoke(this, PlaceButton.TranslatePoint(new Point(0, PlaceButton.Bounds.Height), top.MenuSpace) ?? default);
    }
}
