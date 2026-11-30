using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Workspace1C.Services;

/// <summary>
/// Issue #188: дешёвая структурированная диагностика состояния главного окна.
/// При включённом флаге <c>CM_WINDOWSTATE</c> в <c>trace.json</c> записи
/// <c>event=… state=… actual=… restore=… loaded=…</c> пишутся в файл
/// <c>windowstate-debug.log</c> каталога логов (<see cref="PlatformPaths.LogDirectory"/>).
/// <para>
/// Цель — по шагам воспроизвести «развернуть → свернуть в трей → показать → закрыть →
/// перезапустить» и увидеть, на каком событии <c>WindowState</c> становится
/// <c>Normal</c> при maximized-размерах. Журнал выключен по умолчанию и не влияет на
/// поведение окна: при выключенном флаге вызов — no-op, ошибки записи игнорируются.
/// Формат намеренно простой (ключ=значение), чтобы файл читался без парсера.
/// </para>
/// </summary>
public static class WindowStateTrace
{
    /// <summary>Имя файла диагностики состояния окна в каталоге логов.</summary>
    public const string FileName = "windowstate-debug.log";

    private static readonly object Sync = new();

    /// <summary>
    /// Пишет одну структурированную запись о состоянии окна (только при включённом
    /// <c>CM_WINDOWSTATE</c>). Все параметры, кроме имени события, необязательны:
    /// недоступные значения выводятся как <c>none</c>.
    /// </summary>
    /// <param name="eventName">Событие: <c>sourceInitialized</c>, <c>loaded</c>,
    /// <c>stateChanged</c>, <c>closing</c>, <c>trayShow</c> и т.п.</param>
    /// <param name="windowState">Текущее состояние окна (Normal/Maximized/Minimized).</param>
    /// <param name="actualBounds">ActualWidth/ActualHeight + Left/Top.</param>
    /// <param name="restoreBounds">RestoreBounds окна.</param>
    /// <param name="isLoaded">Значение <c>IsLoaded</c> (если доступно).</param>
    /// <param name="note">Дополнительная пометка (решение политики, причина).</param>
    public static void Log(
        string eventName,
        string? windowState = null,
        WindowLayoutBounds? actualBounds = null,
        WindowLayoutBounds? restoreBounds = null,
        bool? isLoaded = null,
        string? note = null)
    {
        if (string.IsNullOrWhiteSpace(eventName))
            return;

        try
        {
            if (!TraceFlags.IsEnabled(TraceFlags.WindowStateFlag))
                return;

            var line = FormatLine(eventName, windowState, actualBounds, restoreBounds, isLoaded, note);
            lock (Sync)
            {
                var directory = PlatformPaths.LogDirectory;
                Directory.CreateDirectory(directory);
                File.AppendAllText(Path.Combine(directory, FileName), line, Encoding.UTF8);
            }
        }
        catch
        {
            // Диагностика не должна влиять на работу приложения.
        }
    }

    /// <summary>
    /// Формирует строку журнала (чистая функция, используется и в тестах):
    /// время, событие, состояние, фактические и restore-границы, IsLoaded и пометка.
    /// </summary>
    public static string FormatLine(
        string eventName,
        string? windowState,
        WindowLayoutBounds? actualBounds,
        WindowLayoutBounds? restoreBounds,
        bool? isLoaded,
        string? note)
    {
        var builder = new StringBuilder(160);
        builder.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
        builder.Append(" event=").Append(eventName);
        builder.Append(" state=").Append(string.IsNullOrWhiteSpace(windowState) ? "none" : windowState);
        builder.Append(" actual=").Append(FormatBounds(actualBounds));
        builder.Append(" restore=").Append(FormatBounds(restoreBounds));
        builder.Append(" loaded=").Append(isLoaded is { } loaded ? (loaded ? "True" : "False") : "none");
        if (!string.IsNullOrWhiteSpace(note))
            builder.Append(" note=").Append(note);
        builder.Append(Environment.NewLine);
        return builder.ToString();
    }

    private static string FormatBounds(WindowLayoutBounds? bounds)
    {
        if (bounds is not { } value)
            return "none";
        if (!WindowStateRestorePolicy.IsValidBounds(value))
            return "invalid";

        return string.Format(
            CultureInfo.InvariantCulture,
            "{0:0.###}x{1:0.###}@{2:0.###},{3:0.###}",
            value.Width,
            value.Height,
            value.Left,
            value.Top);
    }
}
