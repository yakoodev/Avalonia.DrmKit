using Avalonia.DrmKit.FileExplorer;
using Xunit;

namespace Avalonia.DrmKit.Tests;

/// <summary>Проводник без экрана: копирование, перенос, удаление, права, список файлов.</summary>
public sealed class FileExplorerCoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fx-" + Guid.NewGuid().ToString("N"));

    public FileExplorerCoreTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    private string P(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private string Put(string text, params string[] parts)
    {
        var path = P(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private static Task<FileOperationResult> Transfer(string source, string folder, bool move = false, FileConflictChoice choice = FileConflictChoice.Cancel,
        Action<FileProgress>? progress = null, CancellationToken ct = default, bool forAll = false)
        => FileOperations.TransferAsync(new[] { source }, folder, move, _ => Task.FromResult(new FileConflictAnswer(choice, forAll)), progress, ct);

    private bool HasParts() => Directory.EnumerateFiles(_root, "*" + FileOperations.PartSuffix, SearchOption.AllDirectories).Any();

    private bool TryLink(string link, string target, bool folder)
    {
        try
        {
            if (folder) Directory.CreateSymbolicLink(link, target); else File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // Windows без прав на ссылки
        }
    }

    [Fact]
    public async Task Copy_folder_keeps_tree_and_time()
    {
        var file = Put("abc", "a", "in", "x.csv");
        Directory.CreateDirectory(P("a", "empty"));
        var time = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, time);
        Directory.CreateDirectory(P("to"));

        var result = await Transfer(P("a"), P("to"));

        Assert.Empty(result.Errors);
        Assert.Equal("abc", File.ReadAllText(P("to", "a", "in", "x.csv")));
        Assert.Equal(time, File.GetLastWriteTimeUtc(P("to", "a", "in", "x.csv")));
        Assert.True(Directory.Exists(P("to", "a", "empty")));
        Assert.True(File.Exists(file));
        Assert.Equal(new[] { P("to", "a") }, result.Created);
        Assert.False(HasParts());
    }

    [Fact]
    public async Task Move_removes_source()
    {
        Put("abc", "a", "x.csv");
        Directory.CreateDirectory(P("to"));
        var result = await Transfer(P("a"), P("to"), move: true);
        Assert.Empty(result.Errors);
        Assert.False(Directory.Exists(P("a")));
        Assert.Equal("abc", File.ReadAllText(P("to", "a", "x.csv")));
    }

    [Theory]
    [InlineData(FileConflictChoice.Skip, "old", false)]
    [InlineData(FileConflictChoice.Replace, "new", false)]
    [InlineData(FileConflictChoice.KeepBoth, "old", true)]
    [InlineData(FileConflictChoice.Cancel, "old", false)]
    internal async Task Conflict(FileConflictChoice choice, string expected, bool second)
    {
        var source = Put("new", "x.csv");
        Put("old", "to", "x.csv");
        var result = await Transfer(source, P("to"), choice: choice);
        Assert.Equal(expected, File.ReadAllText(P("to", "x.csv")));
        Assert.Equal(second, File.Exists(P("to", "x (2).csv")));
        Assert.Equal(choice == FileConflictChoice.Cancel, result.Cancelled);
        Assert.True(File.Exists(source));
    }

    [Fact]
    public async Task Move_with_skip_keeps_the_skipped_source()
    {
        Put("new", "a", "x.csv");
        Put("2", "a", "y.csv");
        Put("old", "to", "a", "x.csv");
        var result = await Transfer(P("a"), P("to"), move: true, choice: FileConflictChoice.Skip);
        Assert.Equal("new", File.ReadAllText(P("a", "x.csv")));
        Assert.False(File.Exists(P("a", "y.csv")));
        Assert.Equal("old", File.ReadAllText(P("to", "a", "x.csv")));
        Assert.Equal((1, 1), (result.Done, result.Skipped));
    }

    [Fact]
    public async Task Answer_for_all_is_asked_once()
    {
        Put("1", "a", "x"); Put("2", "a", "y"); Put("0", "to", "a", "x"); Put("0", "to", "a", "y");
        var asked = 0;
        await FileOperations.TransferAsync(new[] { P("a") }, P("to"), false,
            _ => { asked++; return Task.FromResult(new FileConflictAnswer(FileConflictChoice.Replace, true)); }, null, default);
        Assert.Equal(1, asked);
        Assert.Equal("12", File.ReadAllText(P("to", "a", "x")) + File.ReadAllText(P("to", "a", "y")));
    }

    [Fact]
    public async Task Copy_to_the_same_folder_makes_a_second_one()
    {
        var source = Put("1", "x.csv");
        var result = await Transfer(source, _root);
        Assert.Equal(P("x (2).csv"), Assert.Single(result.Created));
        await Transfer(source, _root);
        Assert.True(File.Exists(P("x (3).csv")));
    }

    [Fact]
    public async Task Folder_does_not_go_into_itself()
    {
        Put("1", "a", "b", "x");
        foreach (var move in new[] { false, true })
        {
            var result = await Transfer(P("a"), P("a", "b"), move);
            Assert.Equal(FileProblem.IntoItself, Assert.Single(result.Errors).Problem);
        }

        Assert.True(File.Exists(P("a", "b", "x")));
        Assert.Equal(new[] { P("a", "b", "x") }, Directory.GetFileSystemEntries(P("a", "b")));
    }

    [Fact]
    public async Task Cancel_in_the_middle_leaves_no_broken_file()
    {
        File.WriteAllBytes(P("big"), new byte[40 << 20]);
        Directory.CreateDirectory(P("to"));
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(1);
        var result = await Transfer(P("big"), P("to"), ct: cts.Token);
        if (result.Cancelled)
            Assert.Empty(Directory.GetFileSystemEntries(P("to")));
        else
            Assert.Equal(40 << 20, new FileInfo(P("to", "big")).Length); // успел раньше отмены
        Assert.True(File.Exists(P("big")));
    }

    [Fact]
    public async Task Cancel_from_progress_leaves_no_broken_file()
    {
        for (var i = 0; i < 5; i++)
            Put(new string('x', 1000), "a", i + ".txt");
        Directory.CreateDirectory(P("to"));
        using var cts = new CancellationTokenSource();
        var result = await FileOperations.TransferAsync(new[] { P("a"), P("a") }, P("to"), false,
            _ => { cts.Cancel(); return Task.FromResult(new FileConflictAnswer(FileConflictChoice.Replace)); }, null, cts.Token);
        Assert.True(result.Cancelled);
        Assert.False(HasParts());
        Assert.Equal(1000, new FileInfo(P("to", "a", "0.txt")).Length);
    }

    [Fact]
    public async Task Progress_ends_at_the_total()
    {
        Put(new string('x', 3000), "a", "1"); Put(new string('x', 5000), "a", "2");
        Directory.CreateDirectory(P("to"));
        FileProgress? last = null;
        await Transfer(P("a"), P("to"), progress: p => last = p);
        Assert.Equal((2, 2, 8000L, 8000L), (last!.DoneItems, last.TotalItems, last.DoneBytes, last.TotalBytes));
    }

    [Fact]
    public async Task Delete_removes_tree_and_reports_missing()
    {
        Put("1", "a", "b", "x");
        var result = await FileOperations.DeleteAsync(new[] { P("a"), P("nope") }, null, default);
        Assert.False(Directory.Exists(P("a")));
        Assert.Equal(FileProblem.Missing, Assert.Single(result.Errors).Problem);
    }

    [Fact]
    public async Task Links_are_not_followed()
    {
        Put("secret", "outside", "s.txt");
        Directory.CreateDirectory(P("a"));
        if (!TryLink(P("a", "dir"), P("outside"), true) || !TryLink(P("a", "file"), P("outside", "s.txt"), false))
            return;
        Directory.CreateDirectory(P("to"));

        var copied = await Transfer(P("a"), P("to"));
        Assert.Equal(2, copied.Errors.Count(e => e.Problem == FileProblem.Link));
        Assert.Empty(Directory.GetFileSystemEntries(P("to", "a")));

        var deleted = await FileOperations.DeleteAsync(new[] { P("a") }, null, default);
        Assert.Empty(deleted.Errors);
        Assert.False(Directory.Exists(P("a")));
        Assert.Equal("secret", File.ReadAllText(P("outside", "s.txt")));
    }

    /// <summary>Тот же файл виден и через ссылку: «Заменить» при переносе не должно стереть единственную копию.</summary>
    [Fact]
    public async Task Moving_a_file_onto_itself_through_a_link_keeps_it()
    {
        Put("only", "real", "f.txt"); Put("only", "real", "sub", "g.txt");
        if (!TryLink(P("link"), P("real"), true))
            return;

        var file = await Transfer(P("link", "f.txt"), P("real"), move: true, FileConflictChoice.Replace);
        var folder = await Transfer(P("link", "sub"), P("real"), move: true, FileConflictChoice.Replace);

        Assert.Equal((1, 1), (file.Skipped, folder.Skipped));
        Assert.Equal("only", File.ReadAllText(P("real", "f.txt")));
        Assert.Equal("only", File.ReadAllText(P("real", "sub", "g.txt")));
    }

    /// <summary>На флешке папка с тем же именем — ссылка: через неё писали бы туда, куда нельзя.</summary>
    [Fact]
    public async Task Nothing_is_written_through_a_link()
    {
        Put("new", "from", "dir", "f.txt");
        Directory.CreateDirectory(P("to")); Directory.CreateDirectory(P("outside"));
        if (!TryLink(P("to", "dir"), P("outside"), true))
            return;

        var result = await Transfer(P("from", "dir"), P("to"));

        Assert.Equal(FileProblem.Link, Assert.Single(result.Errors).Problem);
        Assert.Empty(Directory.GetFileSystemEntries(P("outside")));
    }

    private FileExplorerOptions Options(FileExplorerAccess access = FileExplorerAccess.ReadOnly)
        => new() { Places = { new FileExplorerPlace("A", P("a")) }, Access = access, Drives = () => Array.Empty<FileExplorerDrive>() };

    [Fact]
    public void User_stays_inside_the_places()
    {
        Put("1", "a", "in", "x"); Put("1", "ab", "x");
        var rules = new FileAccessRules(Options());
        Assert.True(rules.CanOpen(P("a", "in")));
        Assert.False(rules.CanOpen(_root));
        Assert.False(rules.CanOpen(P("ab")));
        Assert.False(rules.CanOpen(P("a", "..", "ab")));
        if (TryLink(P("a", "out"), P("ab"), true))
            Assert.False(rules.CanOpen(P("a", "out")));
        Assert.True(new FileAccessRules(new FileExplorerOptions { WholeDisk = true }).CanOpen(_root));
    }

    [Fact]
    public void Deepest_place_decides_and_roots_are_kept()
    {
        Directory.CreateDirectory(P("a", "ro"));
        var options = Options(FileExplorerAccess.All);
        options.Places.Add(new FileExplorerPlace("RO", P("a", "ro"), FileExplorerAccess.ReadOnly));
        var rules = new FileAccessRules(options);
        Assert.Equal(FileExplorerAccess.All, rules.Inside(P("a")));
        Assert.Equal(FileExplorerAccess.ReadOnly, rules.Inside(P("a", "ro")));
        Assert.Equal(FileExplorerAccess.All, rules.Of(P("a", "x")));
        Assert.Equal(FileExplorerAccess.ReadOnly, rules.Of(P("a")));
        Assert.Equal(FileExplorerAccess.ReadOnly, rules.Of(P("a", "ro")));
    }

    private FilePaneModel Pane(FileExplorerOptions options) => new(options, new FileAccessRules(options), FileExplorerStrings.Russian);

    [Fact]
    public async Task List_sorts_names_like_a_person()
    {
        foreach (var n in new[] { "Заезд 10", "заезд 2", "б.txt" }) Put("1", "a", n);
        Directory.CreateDirectory(P("a", "Яма"));
        Put("1", "a", ".hidden");
        var pane = Pane(Options());
        Assert.True(await pane.OpenAsync(P("a")));
        Assert.Equal(new[] { "Яма", "б.txt", "заезд 2", "Заезд 10" }, pane.Items.Select(i => i.Name));
        pane.SortBy(FileExplorerSort.Name);
        Assert.Equal(new[] { "Яма", "Заезд 10", "заезд 2", "б.txt" }, pane.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task History_up_and_no_way_out()
    {
        Directory.CreateDirectory(P("a", "b", "c"));
        var pane = Pane(Options());
        await pane.OpenAsync(P("a"));
        Assert.False(pane.CanUp);
        Assert.False(await pane.OpenAsync(_root));
        await pane.OpenAsync(P("a", "b"));
        await pane.OpenAsync(P("a", "b", "c"));
        await pane.BackAsync();
        Assert.Equal(P("a", "b"), pane.CurrentPath);
        await pane.ForwardAsync();
        Assert.Equal(P("a", "b", "c"), pane.CurrentPath);
        await pane.UpAsync();
        Assert.Equal(P("a", "b"), pane.CurrentPath);
        Assert.Equal("c", Assert.Single(pane.Selection).Name);
        Directory.Delete(P("a", "b"), true);
        await pane.OpenAsync(P("a"));
        await pane.BackAsync(); // папок больше нет
        Assert.Equal(P("a"), pane.CurrentPath);
    }

    [Fact]
    public async Task Search_goes_into_subfolders()
    {
        Put("1", "a", "b", "Отчёт.pdf"); Put("1", "a", "x.csv");
        var pane = Pane(Options());
        await pane.OpenAsync(P("a"));
        await pane.SearchAsync("отч");
        Assert.Equal(("Отчёт.pdf", "b"), (Assert.Single(pane.Items).Name, pane.Items[0].Location));
        await pane.SearchAsync("");
        Assert.Equal(2, pane.Items.Count);
    }

    [Fact]
    public async Task Filter_and_names_of_the_app()
    {
        Put("1", "a", "ride1", "x.csv"); Put("1", "a", "Icons", "x.csv");
        var options = Options();
        options.Filter = p => !p.Contains("Icons");
        options.DisplayName = p => p.EndsWith("ride1") ? "29 декабря" : null;
        var pane = Pane(options);
        await pane.OpenAsync(P("a"));
        Assert.Equal("29 декабря", Assert.Single(pane.Items).Name);
        await pane.SearchAsync("x.c");
        Assert.Equal("ride1", Assert.Single(pane.Items).Location);
        await pane.SearchAsync("декаб");
        Assert.Single(pane.Items);
    }

    [Fact]
    public async Task Selection_range_and_reload()
    {
        for (var i = 1; i <= 5; i++) Put("1", "a", i + ".txt");
        var pane = Pane(Options());
        await pane.OpenAsync(P("a"));
        pane.SelectOnly(pane.Items[1]);
        pane.SelectTo(pane.Items[3]);
        Assert.Equal(new[] { "2.txt", "3.txt", "4.txt" }, pane.Selection.Select(i => i.Name));
        File.Delete(P("a", "3.txt"));
        await pane.ReloadAsync();
        Assert.Equal(new[] { "2.txt", "4.txt" }, pane.Selection.Select(i => i.Name));
        Assert.Equal(0, pane.MoveCurrent(-10));
        Assert.Equal(3, pane.MoveCurrent(int.MaxValue));
    }

    [Theory]
    [InlineData("  ", false)]
    [InlineData("a/b", false)]
    [InlineData("a:b", false)]
    [InlineData("..", false)]
    [InlineData("con.txt", false)]
    [InlineData("X.TXT", true)]   // сам файл, меняется только регистр
    [InlineData("y.txt", false)]  // занято
    [InlineData("Отчёт 5", true)]
    public void Names(string name, bool ok)
    {
        var current = Put("1", "a", "x.txt"); Put("1", "a", "y.txt");
        Assert.Equal(ok, FilePaneModel.CheckName(name, P("a"), current, FileExplorerStrings.Russian) is null);
    }

    [Theory]
    [InlineData(0, "0 Б")]
    [InlineData(1023, "1023 Б")]
    [InlineData(1024, "1 КБ")]
    [InlineData(1150000, "1,1 МБ")]
    [InlineData(1048300, "1 МБ")]
    [InlineData(25769803776, "24 ГБ")]
    public void Sizes(long bytes, string text) => Assert.Equal(text, FileExplorerStrings.Russian.FormatSize(bytes));

    [Fact]
    public void Every_icon_is_drawn()
    {
        foreach (var glyph in Enum.GetValues<FxGlyph>().Where(g => g != FxGlyph.None))
            Assert.NotEqual("M0,0", FxIcon.Data(glyph));
    }

    [Fact]
    public void Russian_texts_are_complete()
    {
        foreach (var p in typeof(FileExplorerStrings).GetProperties().Where(p => p.PropertyType == typeof(string)))
            Assert.NotEqual(p.GetValue(FileExplorerStrings.English), p.GetValue(FileExplorerStrings.Russian));
    }
}
