using Avalonia.DrmKit.OnScreenKeyboard;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.DrmKit.FileExplorer;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace Avalonia.DrmKit.Tests;

/// <summary>Проводник на экране: нажатия, меню, окна, копирование, выбор файла. С FX_SHOTS пишет снимки в эту папку.</summary>
public sealed class FileExplorerViewTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fxv-" + Guid.NewGuid().ToString("N"));
    private Window _window = null!;
    private FileExplorerView _view = null!;
    private Task<IReadOnlyList<string>?> _shown = null!;

    public FileExplorerViewTests()
    {
        var ride = Path.Combine(_root, "rides", "20261229_143809");
        Directory.CreateDirectory(Path.Combine(ride, "Снимки"));
        foreach (var (name, size) in new[] { ("encoder_raw.csv", 48_000), ("leg_load.csv", 61_000), ("sensor_ticks.csv", 1_150_000), ("meta.json", 6_000), ("Отчёт.pdf", 212_000) })
            File.WriteAllBytes(Path.Combine(ride, name), Enumerable.Repeat((byte)'1', size).ToArray());
        File.WriteAllText(Path.Combine(ride, "samples.csv"), "Time;SpeedKmh;Rate\n0:00,1;0,019;0\n0:00,2;0,054;0\n0:00,4;0,212;31\n");
        for (var i = 1; i <= 30; i++)
            Directory.CreateDirectory(Path.Combine(_root, "rides", $"202612{i:00}_101010"));
        Directory.CreateDirectory(Path.Combine(_root, "flash", "Отчёты"));
        File.WriteAllText(Path.Combine(_root, "flash", "Гребцы.pdf"), "1");
    }

    public void Dispose() => Directory.Delete(_root, true);

    private string Rides(params string[] p) => Path.Combine(new[] { _root, "rides" }.Concat(p).ToArray());
    private string Flash(params string[] p) => Path.Combine(new[] { _root, "flash" }.Concat(p).ToArray());

    private FileExplorerOptions Options(FileExplorerAccess access = FileExplorerAccess.All) => new()
    {
        Places = { new FileExplorerPlace("Заезды", Rides()) },
        Access = access,
        RemovableAccess = FileExplorerAccess.All,
        Strings = FileExplorerStrings.Russian,
        Drives = () => new[] { new FileExplorerDrive("Флэшка", Flash(), true, 31_000_000_000, 26_000_000_000) },
        Eject = _ => Task.FromResult<string?>(null),
    };

    private void Run(FileExplorerOptions options, Func<Task> body, int width = 1280, int height = 720) => HeadlessUi.OnUi(async () =>
    {
        _window = new Window { Width = width, Height = height, Content = new Panel { Children = { new TextBox() } } };
        _window.Show();
        _shown = FileExplorer.FileExplorer.ShowAsync(_window, options);
        _view = _window.GetVisualDescendants().OfType<FileExplorerView>().Single();
        await Until(() => _view.ActivePane.Model.CurrentPath is not null || options.Places.Count == 0);
        await Settle();
        try
        {
            await body();
        }
        finally
        {
            _view.Stop();
            _window.Close();
        }
    });

    private static async Task Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(15);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static async Task Until(Func<bool> ready)
    {
        for (var i = 0; i < 400 && !ready(); i++)
            await Task.Delay(10);
        Assert.True(ready(), "не дождались");
        await Settle();
    }

    private T Find<T>(string name) where T : Control
        => _view.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && (c.Name == name || AutomationProperties.GetName(c) == name || c is ContentControl { Content: string s } && s == name));

    private bool Has(string name) => _view.GetVisualDescendants().OfType<Button>()
        .Any(c => c.IsEffectivelyVisible && (c.Name == name || AutomationProperties.GetName(c) == name || c.Content as string == name));

    private Point Center(Visual v) => v.TranslatePoint(new Point(v.Bounds.Width / 2, v.Bounds.Height / 2), _window)!.Value;

    private async Task Tap(Point at, RawInputModifiers mods = RawInputModifiers.None, MouseButton button = MouseButton.Left)
    {
        _window.MouseMove(at);
        _window.MouseDown(at, button, mods);
        _window.MouseUp(at, button, mods);
        await Settle();
    }

    private Task Tap(string button) => Tap(Center(Find<Button>(button)));

    private Border Row(string name) => _view.ActivePane.GetVisualDescendants().OfType<Border>()
        .First(b => (b.Classes.Contains("fx-row") || b.Classes.Contains("fx-tile")) && b.DataContext is FileItem i && i.Name == name);

    private async Task TapRow(string name, RawInputModifiers mods = RawInputModifiers.None)
    {
        _view.ActivePane.ScrollTo(_view.ActivePane.Model.Items.Select((i, n) => (i, n)).First(x => x.i.Name == name).n);
        await Settle();
        await Tap(Center(Row(name)), mods);
    }

    private Task Check(string name) => Tap(Center(Row(name).GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("fx-check"))));

    private string[] Selected => _view.ActivePane.Model.Selection.Select(i => i.Name).ToArray();

    private async Task Key(PhysicalKey key, RawInputModifiers mods = RawInputModifiers.None)
    {
        _window.KeyPressQwerty(key, mods);
        _window.KeyReleaseQwerty(key, mods);
        await Settle();
    }

    private void Shot(string name)
    {
        if (Environment.GetEnvironmentVariable("FX_SHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        _window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"));
    }

    private async Task OpenRide()
    {
        await TapRow("20261229_143809");
        await Until(() => _view.ActivePane.Model.CurrentPath == Rides("20261229_143809"));
    }

    [Fact]
    public void Tap_opens_folder_and_selects_file() => Run(Options(), async () =>
    {
        await OpenRide();
        await TapRow("samples.csv");
        Assert.Equal(new[] { "samples.csv" }, Selected);
        await Task.Delay(200);
        await Settle();
        Shot("1-table");
        await Check("leg_load.csv");
        Assert.Equal(new[] { "leg_load.csv", "samples.csv" }, Selected);
        await Tap("UpButton");
        Assert.Equal(Rides(), _view.ActivePane.Model.CurrentPath);
        await Tap("BackButton");
        Assert.Equal(Rides("20261229_143809"), _view.ActivePane.Model.CurrentPath);
    });

    [Fact]
    public void Two_panes_copy_with_a_question() => Run(Options(), async () =>
    {
        await OpenRide();
        File.WriteAllText(Flash("samples.csv"), "old");
        await Tap("TwoPanesButton");
        await Until(() => _view.Second.Model.CurrentPath == Flash());
        await Check("samples.csv");
        await Check("leg_load.csv");
        await Tap("CopyButton");
        await Tap(Center(_view.Second));
        Assert.Same(_view.Second, _view.ActivePane);
        await Tap("PasteButton");
        await Until(() => Has("Заменить"));
        Shot("3-conflict");
        await Tap("Заменить");
        await Until(() => File.Exists(Flash("leg_load.csv")) && _view.Second.Model.Items.Any(i => i.Name == "leg_load.csv"));
        Shot("2-two-panes");
        Assert.StartsWith("Time", File.ReadAllText(Flash("samples.csv")));
        Assert.Equal(new[] { "leg_load.csv", "samples.csv" }, Selected);
        Assert.True(File.Exists(Rides("20261229_143809", "samples.csv")));
    });

    [Fact]
    public void Right_button_opens_the_menu_and_delete_asks() => Run(Options(), async () =>
    {
        await OpenRide();
        await Tap(Center(Row("meta.json")), button: MouseButton.Right);
        Assert.True(Has("Переименовать") && Has("Свойства"));
        Shot("4-menu");
        await Tap(Center(_view.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b) == "Удалить")));
        Assert.True(File.Exists(Rides("20261229_143809", "meta.json")));
        Shot("5-delete");
        await Tap("Отмена");
        Assert.True(File.Exists(Rides("20261229_143809", "meta.json")));
        await Key(PhysicalKey.Delete);
        await Tap(Center(_view.GetVisualDescendants().OfType<Button>().Last(b => b.IsEffectivelyVisible && b.Content as string == "Удалить")));
        await Until(() => !File.Exists(Rides("20261229_143809", "meta.json")) && _view.ActivePane.Model.Items.All(i => i.Name != "meta.json"));
    });

    [Fact]
    public void Long_press_opens_the_menu() => Run(Options(), async () =>
    {
        await OpenRide();
        var at = Center(Row("samples.csv"));
        var finger = _window.TouchBegin(at);
        await Task.Delay(700);
        await Settle();
        _window.TouchEnd(finger, at);
        await Settle();
        Assert.True(Has("Переименовать"));
        Assert.Equal(new[] { "samples.csv" }, Selected);
        // Касание мимо меню только закрывает его.
        _window.TouchEnd(_window.TouchBegin(new Point(700, 700)), new Point(700, 700));
        await Settle();
        Assert.False(Has("Переименовать") && _view.MenuShown);
        Assert.Equal(new[] { "samples.csv" }, Selected);
    });

    [Fact]
    public void Finger_scrolls_without_opening() => Run(Options(), async () =>
    {
        var from = Center(Row("20261203_101010"));
        var finger = _window.TouchBegin(from);
        for (var i = 1; i <= 12; i++)
        {
            _window.TouchMove(finger, from + new Point(0, -15 * i));
            await Task.Delay(10);
        }

        _window.TouchEnd(finger, from + new Point(0, -180));
        await Settle();
        Assert.Equal(Rides(), _view.ActivePane.Model.CurrentPath);
        Assert.Empty(Selected);
        Assert.True(_view.ActivePane.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y > 100);
    });

    [Fact]
    public void Two_quick_taps_open_two_folders()
    {
        Directory.CreateDirectory(Rides("20261201_101010", "in"));
        Run(Options(), async () =>
        {
            var at = Center(Row("20261201_101010"));
            _window.TouchEnd(_window.TouchBegin(at), at);
            await Until(() => _view.ActivePane.Model.CurrentPath == Rides("20261201_101010") && _view.ActivePane.Model.Items.Count == 1);
            _window.TouchEnd(_window.TouchBegin(at), at);
            await Until(() => _view.ActivePane.Model.CurrentPath == Rides("20261201_101010", "in"));
        });
    }

    [Fact]
    public void New_folder_and_rename() => Run(Options(), async () =>
    {
        await OpenRide();
        await Tap("NewFolderButton");
        Shot("6-new-folder");
        await Key(PhysicalKey.Enter);
        await Until(() => Selected.SequenceEqual(new[] { "Новая папка" }));
        await Key(PhysicalKey.F2);
        var box = Find<TextBox>("Переименовать");
        box.Text = "Снимки";
        await Settle();
        await Key(PhysicalKey.Enter);
        Assert.True(Directory.Exists(Rides("20261229_143809", "Новая папка"))); // имя занято — окно не закрылось
        box.Text = "Мои";
        await Key(PhysicalKey.Enter);
        await Until(() => Selected.SequenceEqual(new[] { "Мои" }));
    });

    [Fact]
    public void Read_only_has_no_dangerous_buttons() => Run(Options(FileExplorerAccess.ReadOnly), async () =>
    {
        await OpenRide();
        await TapRow("samples.csv");
        Assert.False(Find<Button>("DeleteButton").IsEnabled);
        Assert.False(Find<Button>("RenameButton").IsEnabled);
        Assert.False(Find<Button>("NewFolderButton").IsEnabled);
        Assert.True(Find<Button>("CopyButton").IsEnabled);
        await Key(PhysicalKey.Delete);
        Assert.False(_view.DialogShown);
        await Key(PhysicalKey.C, RawInputModifiers.Control);
        await Key(PhysicalKey.V, RawInputModifiers.Control);
        Assert.False(File.Exists(Rides("20261229_143809", "samples (2).csv")));
    });

    [Fact]
    public void Picker_returns_the_file()
    {
        var options = Options();
        options.Mode = FileExplorerMode.PickFile;
        options.Extensions.Add(".csv");
        options.StartPath = Rides("20261229_143809");
        Run(options, async () =>
        {
            Assert.All(_view.ActivePane.Model.Items, i => Assert.True(i.IsFolder || i.Name.EndsWith(".csv")));
            Assert.False(Find<Button>("ChooseButton").IsEnabled);
            await TapRow("samples.csv");
            Shot("7-picker");
            await Tap("ChooseButton");
            Assert.Equal(new[] { Rides("20261229_143809", "samples.csv") }, await _shown);
            Assert.Empty(_window.GetVisualDescendants().OfType<FileExplorerView>());
        });
    }

    [Fact]
    public void Tiles_keys_and_search() => Run(Options(), async () =>
    {
        await Tap("TilesButton");
        Shot("8-tiles");
        await Key(PhysicalKey.End);
        Assert.Equal(new[] { "20261230_101010" }, Selected);
        await Key(PhysicalKey.Home);
        await Key(PhysicalKey.ArrowDown);
        Assert.NotEqual(new[] { "20261201_101010" }, Selected);
        Find<TextBox>("SearchBox").Text = "отч";
        await Until(() => _view.ActivePane.Model.Items.Count == 1);
        Assert.Equal("Отчёт.pdf", _view.ActivePane.Model.Items[0].Name);
        await Tap("TableButton");
        Shot("9-search");
        await Tap("SearchClear");
        await Until(() => _view.ActivePane.Model.Items.Count == 31);
    });

    [Fact]
    public void Flash_pulled_out_returns_home()
    {
        var options = Options();
        var drives = options.Drives!;
        var there = true;
        options.Drives = () => there ? drives() : Array.Empty<FileExplorerDrive>();
        Run(options, async () =>
        {
            await Tap("Флэшка");
            Assert.Equal(Flash(), _view.ActivePane.Model.CurrentPath);
            there = false;
            await Until(() => _view.ActivePane.Model.CurrentPath == Rides());
            Assert.False(Has("Флэшка"));
        });
    }

    [Fact]
    public void Eject_leaves_the_flash_first()
    {
        var options = Options();
        string? openWhileEjecting = null;
        options.Eject = _ => { openWhileEjecting = _view.ActivePane.Model.CurrentPath; return Task.FromResult<string?>(null); };
        Run(options, async () =>
        {
            await Tap("Флэшка");
            await Tap("Извлечь");
            Assert.Equal(Rides(), openWhileEjecting);
            Shot("10-ejected");
        });
    }

    [Theory]
    [InlineData(800, 480, 1.0, "light")]
    [InlineData(1024, 600, 1.0, "dark")]
    [InlineData(1280, 720, 1.6, "dark")]
    public void Small_screens_fit(int width, int height, double scale, string theme)
    {
        var options = Options();
        options.Scale = scale;
        Run(options, async () =>
        {
            _window.RequestedThemeVariant = theme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
            await OpenRide();
            await TapRow("samples.csv");
            Assert.Equal(new[] { "samples.csv" }, Selected);
            Shot(FormattableString.Invariant($"s-{width}-{scale}"));
            foreach (var layout in new[] { "TableButton", "TilesButton", "TwoPanesButton" })
            {
                await Tap(layout);
                foreach (var button in _view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name is not null))
                {
                    var at = Center(button);
                    Assert.True(at.X > 0 && at.X < width && at.Y > 0 && at.Y < height, $"{button.Name} за экраном: {at}");
                }
            }

            // Кнопки панели не наезжают друг на друга.
            var tools = _view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name is not null && b.FindAncestorOfType<Grid>() is { Name: "ToolBar" }
                    || b.IsEffectivelyVisible && b.Name is "SortButton" or "TableButton" or "InfoButton" or "DeleteButton" or "PasteButton")
                .Select(b => new Rect(b.TranslatePoint(default, _window)!.Value, b.TranslatePoint(new Point(b.Bounds.Width, b.Bounds.Height), _window)!.Value)).OrderBy(r => r.X).ToList();
            for (var i = 1; i < tools.Count; i++)
                Assert.True(tools[i].X >= tools[i - 1].Right - 0.5, $"наложение: {tools[i - 1]} и {tools[i]}");
            Shot(FormattableString.Invariant($"s-{width}-{scale}-two"));
            await Tap("PlacesButton");
            Assert.True(_view.MenuShown);
            await Key(PhysicalKey.Escape);
            await Tap("InfoButton");
            Shot(FormattableString.Invariant($"s-{width}-{scale}-info"));
            Assert.True(_view.DialogShown);
        }, width, height);
    }

    [Fact]
    public void The_keyboard_opens_with_the_name_dialog_after_a_touch_only() => Run(Options(), async () =>
    {
        await OpenRide();
        await Tap("NewFolderButton");
        Assert.False(KeyboardOverlay.GetOpenOnProgrammaticFocus(NameBox()));
        await Key(PhysicalKey.Escape);

        var at = Center(Find<Button>("NewFolderButton"));
        _window.TouchEnd(_window.TouchBegin(at), at);
        await Settle();
        Assert.True(KeyboardOverlay.GetOpenOnProgrammaticFocus(NameBox()));

        TextBox NameBox() => _view.GetVisualDescendants().OfType<TextBox>().First(b => b.Name != "SearchBox");
    });

}
