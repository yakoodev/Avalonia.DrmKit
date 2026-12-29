using System.ComponentModel;

namespace Avalonia.DrmKit.FileExplorer;

internal enum FileKind { Other, Folder, Table, Image, Text, Document, Archive }

internal static class FileKinds
{
    public static FileKind Of(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" or ".xlsx" or ".xls" or ".ods" => FileKind.Table,
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" => FileKind.Image,
        ".txt" or ".log" or ".md" or ".ini" or ".conf" => FileKind.Text,
        ".pdf" or ".docx" or ".doc" or ".odt" => FileKind.Document,
        ".zip" or ".gz" or ".tgz" or ".tar" or ".7z" or ".rar" => FileKind.Archive,
        _ => FileKind.Other,
    };

    public static bool IsText(string path) => Path.GetExtension(path).ToLowerInvariant()
        is ".csv" or ".txt" or ".log" or ".md" or ".ini" or ".conf" or ".json" or ".xml" or ".yml" or ".yaml" or ".toml";
}

/// <summary>A file or a folder in the list.</summary>
internal sealed class FileItem : INotifyPropertyChanged
{
    private bool _isSelected, _isCurrent, _isCut;

    public required string Path { get; init; }
    public required string Name { get; init; }
    public required bool IsFolder { get; init; }
    public long Size { get; init; }
    public DateTime Modified { get; init; }
    public string TypeText { get; init; } = string.Empty;
    public string SizeText { get; init; } = string.Empty;
    public string ModifiedText { get; init; } = string.Empty;
    /// <summary>Search results: the folder the file lies in, from the current one.</summary>
    public string? Location { get; init; }
    public bool HasLocation => !string.IsNullOrEmpty(Location);
    public FileKind Kind => IsFolder ? FileKind.Folder : FileKinds.Of(Path);
    public FxGlyph Glyph => Kind switch
    {
        FileKind.Folder => FxGlyph.Folder,
        FileKind.Table => FxGlyph.Table,
        FileKind.Image => FxGlyph.Image,
        FileKind.Text or FileKind.Document => FxGlyph.Document,
        FileKind.Archive => FxGlyph.Archive,
        _ => FxGlyph.File,
    };

    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value, nameof(IsSelected)); }
    /// <summary>The keyboard is on this item.</summary>
    public bool IsCurrent { get => _isCurrent; set => Set(ref _isCurrent, value, nameof(IsCurrent)); }
    public bool IsCut { get => _isCut; set => Set(ref _isCut, value, nameof(IsCut)); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set(ref bool field, bool value, string name)
    {
        if (field == value)
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>«Ride 2» goes before «Ride 10».</summary>
internal sealed class NaturalComparer : IComparer<string>
{
    private readonly StringComparer _text;

    public NaturalComparer(System.Globalization.CultureInfo culture) => _text = StringComparer.Create(culture, ignoreCase: true);

    public int Compare(string? x, string? y)
    {
        x ??= string.Empty;
        y ??= string.Empty;
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            var a = Chunk(x, ref i);
            var b = Chunk(y, ref j);
            int order;
            if (char.IsAsciiDigit(a[0]) && char.IsAsciiDigit(b[0]))
            {
                var (n, m) = (a.TrimStart('0'), b.TrimStart('0'));
                order = n.Length != m.Length ? n.Length.CompareTo(m.Length) : string.CompareOrdinal(n, m);
            }
            else
            {
                order = _text.Compare(a, b);
            }

            if (order != 0)
                return order;
        }

        var rest = (x.Length - i).CompareTo(y.Length - j);
        return rest != 0 ? rest : string.CompareOrdinal(x, y);
    }

    private static string Chunk(string s, ref int at)
    {
        var start = at;
        var digit = char.IsAsciiDigit(s[at]);
        while (at < s.Length && char.IsAsciiDigit(s[at]) == digit)
            at++;
        return s[start..at];
    }
}
