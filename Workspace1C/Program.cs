#if LINUX
using System;
using Avalonia;
using Workspace1C.Services;

namespace Workspace1C
{
    /// <summary>
    /// Точка входа Avalonia-приложения (Linux).
    /// </summary>
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Issue #216: ключ сворачивания в трей при старте (автозапуск ОС или ярлык
            // с ключом). Читается до UI; не является командой CLI.
            StartupLaunchContext.Initialize(args);

            // Workspace 1C: однократный перенос данных из каталога прежней версии
            // (ConfigurationManagement) до первого обращения к настройкам.
            if (PortablePaths.TryResolveDataDirectory() is null)
                PlatformPaths.EnsureMigratedFromLegacy();

            // Headless CLI (функция 10): --run/--list и команды последующих этапов выполняются
            // ДО инициализации Avalonia — в окружении cron нет DISPLAY/DBus, поднимать
            // UI-цикл для команд нельзя (аналог перехвата --run-task из цикла 0.3.9.167–171).
            if (CliEntryPoint.TryHandle(args, out var cliExitCode))
                return cliExitCode;

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }

        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                // Экспорт меню окна через DBus отключён: меню окна в приложении нет,
                // а в средах без com.canonical.AppMenu.Registrar каждое окно заводит
                // экспортёр, который при закрытии зовёт UnregisterWindowAsync без await,
                // и отказ службы всплывает необработанной задачей в errors.log.
                // Меню значка в области уведомлений идёт другим путём и не затрагивается.
                .With(new X11PlatformOptions { UseDBusMenu = false })
                .WithInterFont()
                .LogToTrace();
    }
}
#else
using System;
using Workspace1C.Services;

namespace Workspace1C
{
    /// <summary>
    /// Точка входа WPF-приложения (Windows). Написана вручную вместо автоматически
    /// генерируемой из App.xaml, чтобы режим COM-агента можно было перехватить
    /// <b>до</b> создания <see cref="App"/>.
    /// <para>
    /// Это существенно: <c>App.InitializeComponent()</c> подгружает словари ресурсов
    /// (MaterialDesign, тема, иконки). Агенту, которому нужен один COM-вызов, всё это
    /// не нужно — а раньше проверка стояла в <c>OnStartup</c>, то есть уже после загрузки.
    /// Заодно у агента нет обработчиков необработанных исключений приложения, и любой
    /// сбой загрузки XAML уходил бы стеком в stderr.
    /// </para>
    /// </summary>
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Issue #216: ключ сворачивания в трей при старте (автозапуск ОС или ярлык
            // с ключом). Читается до UI; не является командой CLI.
            Services.StartupLaunchContext.Initialize(args);

            // Режим агента: обслуживаем запросы по stdin и выходим, не поднимая WPF.
            if (ComReadHost.TryHandleCommandLine(args))
                return 0;

            // Workspace 1C: однократный перенос данных из каталога прежней версии
            // (ConfigurationManagement) до первого обращения к настройкам.
            if (Services.PortablePaths.TryResolveDataDirectory() is null)
                Services.PlatformPaths.EnsureMigratedFromLegacy();

            // Headless CLI (функция 10): команды выполняются ДО создания App — окна и словари
            // WPF для них не нужны (в т.ч. при запуске планировщиком ОС без сессии GUI).
            // При обработке аргументов процесс завершается кодом возврата, не открывая окно.
            if (Services.CliEntryPoint.TryHandle(args, out var cliExitCode))
                return cliExitCode;

            var app = new App();
            app.InitializeComponent();
            var exitCode = app.Run();
            // Гарантированное завершение процесса (issue #270): обычный возврат из Main после
            // остановки WPF-цикла может не завершить процесс, если остались незакрытые потоки
            // или таймеры. К этому моменту WPF уже отработал OnExit (ComReadHost.Shutdown,
            // освобождение мутекса, запись в лог), поэтому Environment.Exit — безопасный
            // финальный шаг, не позволяющий процессу «висеть» после выхода.
            Environment.Exit(exitCode);
            return 0;
        }
    }
}
#endif
