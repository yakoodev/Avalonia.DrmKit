using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.DrmKit.Tests;

[assembly: AvaloniaTestApplication(typeof(HeadlessAppBuilder))]
// Тесты без экрана в соседнем потоке могли первыми обратиться к Dispatcher.UIThread, и запуск приложения для тестов
// с экраном падал: «a different thread owns it» (сборка на GitHub, 30.12.2026).
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

namespace Avalonia.DrmKit.Tests;

public sealed class HeadlessApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }
}

public static class HeadlessAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<HeadlessApp>()
        .WithInterFont().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

internal static class HeadlessUi
{
    /// <summary>Выполнить в UI-потоке и дождаться.</summary>
    public static void OnUi(Func<Task> body)
        => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(HeadlessUi).Assembly)
            .Dispatch(async () => { await body(); return true; }, CancellationToken.None).GetAwaiter().GetResult();
}
