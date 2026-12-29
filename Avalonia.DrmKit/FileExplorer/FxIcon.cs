using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Avalonia.DrmKit.FileExplorer;

/// <summary>Icons of the explorer.</summary>
public enum FxGlyph
{
#pragma warning disable CS1591
    None, Back, Forward, Up, Home, Folder, FolderAdd, File, Document, Table, Image, Archive, Usb, Disk, Eject, Search, Close,
    Cut, Copy, Paste, Rename, Delete, Info, List, Tiles, TwoPanes, Check, ChevronDown, ChevronRight, SortUp, SortDown, Refresh,
#pragma warning restore CS1591
}

/// <summary>A line icon drawn with the text colour, so it follows the theme and the button state.</summary>
public sealed class FxIcon : Control
{
    /// <summary>What is drawn.</summary>
    public static readonly StyledProperty<FxGlyph> GlyphProperty = AvaloniaProperty.Register<FxIcon, FxGlyph>(nameof(Glyph));

    private static readonly Dictionary<FxGlyph, Geometry> Cache = new();

    static FxIcon() => AffectsRender<FxIcon>(GlyphProperty, TextElement.ForegroundProperty);

    /// <summary>What is drawn.</summary>
    public FxGlyph Glyph
    {
        get => GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
        => new(double.IsNaN(Width) ? 24 : Width, double.IsNaN(Height) ? 24 : Height);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        if (Glyph == FxGlyph.None || Bounds.Width <= 0 || GetValue(TextElement.ForegroundProperty) is not { } brush)
            return;
        if (!Cache.TryGetValue(Glyph, out var geometry))
            Cache[Glyph] = geometry = Geometry.Parse(Data(Glyph));
        var scale = Math.Min(Bounds.Width, Bounds.Height) / 24;
        // Stretched by the layout, the icon stays in the middle.
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation((Bounds.Width - 24 * scale) / 2, (Bounds.Height - 24 * scale) / 2)))
            context.DrawGeometry(null, new Pen(brush, 1.9, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
    }

    internal static string Data(FxGlyph glyph) => glyph switch
    {
        FxGlyph.Back => "M15,5 L8,12 L15,19",
        FxGlyph.Forward or FxGlyph.ChevronRight => "M9,5 L16,12 L9,19",
        FxGlyph.Up => "M12,20 V5 M6,11 L12,5 L18,11",
        FxGlyph.Home => "M4,11 L12,4 L20,11 V20 H4 Z",
        FxGlyph.Folder => "M3,7 A2,2 0 0 1 5,5 H9 L11,7 H19 A2,2 0 0 1 21,9 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z",
        FxGlyph.FolderAdd => "M3,7 A2,2 0 0 1 5,5 H9 L11,7 H19 A2,2 0 0 1 21,9 V17 A2,2 0 0 1 19,19 H5 A2,2 0 0 1 3,17 Z M12,10.5 V15.5 M9.5,13 H14.5",
        FxGlyph.File => "M6,3 H14 L18,7 V21 H6 Z M14,3 V7 H18",
        FxGlyph.Document => "M6,3 H14 L18,7 V21 H6 Z M14,3 V7 H18 M9,12 H15 M9,16 H15",
        FxGlyph.Table => "M4,4 H20 V20 H4 Z M4,10 H20 M4,15 H20 M10,4 V20",
        FxGlyph.Image => "M4,4 H20 V20 H4 Z M4,16 L9,11 L13,15 L16,12 L20,16 M15,8 V8.1",
        FxGlyph.Archive => "M4,4 H20 V8 H4 Z M5,8 V20 H19 V8 M10,12 H14",
        FxGlyph.Usb => "M7,9 H17 V21 H7 Z M9,9 V4 H15 V9",
        FxGlyph.Disk => "M3,13 H21 V20 H3 Z M3,13 L6,5 H18 L21,13 M17,16.5 V16.6",
        FxGlyph.Eject => "M12,5 L19,14 H5 Z M5,19 H19",
        FxGlyph.Search => "M17,11 A6,6 0 1 1 5,11 A6,6 0 1 1 17,11 M15.5,15.5 L20,20",
        FxGlyph.Close => "M6,6 L18,18 M18,6 L6,18",
        FxGlyph.Cut => "M9.5,18 A2.5,2.5 0 1 1 4.5,18 A2.5,2.5 0 1 1 9.5,18 M19.5,18 A2.5,2.5 0 1 1 14.5,18 A2.5,2.5 0 1 1 19.5,18 M8.5,16 L16,4 M15.5,16 L8,4",
        FxGlyph.Copy => "M8,8 H20 V20 H8 Z M16,8 V4 H4 V16 H8",
        FxGlyph.Paste => "M9,5 H5 V21 H19 V5 H15 M9,3 H15 V7 H9 Z M9,12 H15 M9,16 H15",
        FxGlyph.Rename => "M4,20 H8 L19,9 L15,5 L4,16 Z",
        FxGlyph.Delete => "M5,7 H19 M9,7 V4 H15 V7 M7,7 L8,20 H16 L17,7",
        FxGlyph.Info => "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,11 V16 M12,8 V8.1",
        FxGlyph.List => "M8,6 H20 M8,12 H20 M8,18 H20 M4,6 V6.1 M4,12 V12.1 M4,18 V18.1",
        FxGlyph.Tiles => "M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z",
        FxGlyph.TwoPanes => "M3,4 H21 V20 H3 Z M12,4 V20",
        FxGlyph.Check => "M5,12 L10,17 L19,8",
        FxGlyph.ChevronDown => "M6,9 L12,15 L18,9",
        FxGlyph.SortUp => "M12,19 V5 M7,10 L12,5 L17,10",
        FxGlyph.SortDown => "M12,5 V19 M7,14 L12,19 L17,14",
        FxGlyph.Refresh => "M20,12 A8,8 0 1 1 17.5,6.2 M18,2.5 V6.5 H14",
        _ => "M0,0",
    };
}
