using System;

namespace Workspace1C.Services;

/// <summary>
/// Issue #216 (216.1): триггер применения обновления — определяет, сворачивать ли окно
/// при перезапуске. Ручное применение окно не прячет, автообновление сохраняет поведение.
/// </summary>
public enum UpdateInstallTrigger
{
    /// <summary>Автоматическое обновление (фоновая установка из планировщика).</summary>
    Automatic,

    /// <summary>Ручное применение (пользователь нажал «обновить»/«Перезапустить сейчас»).</summary>
    Manual,
}

/// <summary>
/// Issue #216 «Запуск и перезапуск»: контекст запуска процесса. Распознаёт ключ командной
/// строки, по которому приложение сворачивается в трей при старте (автозапуск ОС или ярлык
/// с ключом). Ключ аддитивен и <b>не является командой CLI</b>: он не распознаётся
/// <see cref="CliArgs"/>, поэтому обычный GUI-запуск продолжается как прежде.
/// <para>
/// Чистая логика без WPF/Avalonia — проверяется юнит-тестами. Значение устанавливается
/// однократно в <c>Program.Main</c> обеих оболочек до создания <c>App</c>.
/// </para>
/// </summary>
public static class StartupLaunchContext
{
    /// <summary>Канонический ключ сворачивания в трей при старте (записывается в автозапуск/ярлык).</summary>
    public const string MinimizeFlag = "--startup-minimized";

    /// <summary>Алиасы ключа: совместимость и удобство ярлыков.</summary>
    private static readonly string[] MinimizeFlagAliases =
    {
        MinimizeFlag, "--minimized", "--tray",
    };

    /// <summary>Запрошен ли старт со свёртыванием в трей (ключ присутствовал в аргументах запуска).</summary>
    public static bool RequestsStartupMinimize { get; private set; }

    /// <summary>
    /// Инициализирует контекст из аргументов командной строки (без имени исполняемого файла).
    /// Вызывается один раз при старте процесса.
    /// </summary>
    public static void Initialize(string[]? args) =>
        RequestsStartupMinimize = RequestsMinimize(args);

    /// <summary>
    /// Чистая проверка аргументов на наличие ключа сворачивания. Неизвестные аргументы
    /// игнорируются; сравнение без учёта регистра. Поддерживаются формы
    /// <c>--startup-minimized</c>, <c>--minimized</c>, <c>--tray</c>.
    /// </summary>
    public static bool RequestsMinimize(string[]? args)
    {
        if (args is null)
            return false;

        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
                continue;

            var key = arg.Trim();
            var eq = key.IndexOf('=');
            if (eq >= 0)
                key = key[..eq].Trim();

            foreach (var alias in MinimizeFlagAliases)
            {
                if (string.Equals(key, alias, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Аргумент для перезапуска дочернего процесса (после обновления): канонический ключ, если
    /// текущий процесс был запущен со сворачиванием, иначе <c>null</c> — обычный показ окна.
    /// <para>
    /// Эквивалент <see cref="RelaunchArgumentFor(UpdateInstallTrigger)"/> с триггером
    /// <see cref="UpdateInstallTrigger.Automatic"/>; оставлен для совместимости.
    /// </para>
    /// </summary>
    public static string? RelaunchArgument =>
        RelaunchArgumentFor(UpdateInstallTrigger.Automatic);

    /// <summary>
    /// Issue #216 (216.1): аргумент перезапуска с учётом ТРИГГЕРА применения обновления.
    /// Сворачивание в трей наследуется ТОЛЬКО при автоматическом обновлении и запуске
    /// со сворачиванием; ручное применение окно не прячет:
    /// <c>minimizeOnRelaunch = trigger == Automatic && RequestsStartupMinimize</c>.
    /// </summary>
    /// <param name="trigger">Как применено обновление (ручное/автоматическое).</param>
    public static string? RelaunchArgumentFor(UpdateInstallTrigger trigger) =>
        trigger == UpdateInstallTrigger.Automatic && RequestsStartupMinimize ? MinimizeFlag : null;

    /// <summary>Сброс состояния (для юнит-тестов).</summary>
    internal static void Reset() => RequestsStartupMinimize = false;
}
