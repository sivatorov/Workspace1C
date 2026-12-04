using System;
using System.IO;
using System.Text;

namespace Workspace1C.Services;

/// <summary>
/// Разбор диагностического вывода 1С при выполнении <c>CREATEINFOBASE</c> (issue #197).
/// Чистые функции без побочных эффектов — покрыты юнит-тестами
/// (<c>Issue197CreateInfobaseErrorParsingTests</c>).
/// <para>
/// Раньше при неудаче показывался только код возврата («код 1»). Платформа при этом
/// пишет в stdout/stderr человекочитаемое сообщение (например, «База данных уже
/// существует»), которое нужно распознать и показать пользователю как понятную причину.
/// </para>
/// </summary>
public static class CreateInfobaseOutputParser
{
    /// <summary>
    /// Фразы, которыми платформа сообщает, что база уже существует (RU/EN).
    /// Проверка без учёта регистра; ищется подстрока во всём выводе (stdout + stderr).
    /// </summary>
    private static readonly string[] AlreadyExistsMarkers =
    {
        "база данных уже существует",
        "информационная база уже существует",
        "база с таким именем уже существует",
        "уже существует",
        "already exists",
        "already exist",
        "database already exists",
    };

    /// <summary>
    /// True, если в выводе 1С встречается сообщение «база уже существует»
    /// (issue #197). null/пустой вывод → false.
    /// </summary>
    public static bool IsAlreadyExists(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return false;

        foreach (var marker in AlreadyExistsMarkers)
        {
            if (output!.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Первая содержательная строка вывода (для показа пользователю) — без пустых
    /// строк. null — если содержательных строк нет.
    /// </summary>
    public static string? FirstMeaningfulLine(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        foreach (var raw in output!.Split('\n', '\r'))
        {
            var line = raw.Trim();
            if (line.Length > 0)
                return line;
        }

        return null;
    }
}

/// <summary>
/// Подробный журнал создания информационной базы (issue #197, настройка
/// «Подробное логирование создания ИБ»). Пишет команду <c>CREATEINFOBASE</c>
/// (пароль СУБД маскируется через <see cref="SensitiveDataMasker"/>), код возврата,
/// stdout/stderr и этап операции в файл <c>create-infobase-debug.log</c> рядом с
/// журналом приложения (<see cref="PlatformPaths.LogDirectory"/>).
/// Включается настройкой <see cref="Workspace1C.Models.AppSettings.CreateInfobaseVerboseLogging"/>
/// (Настройки → Логирование). WARN/ERROR дублируются в <see cref="IAppLogger"/>.
/// </summary>
public static class CreateInfobaseTrace
{
    /// <summary>Имя файла диагностики в каталоге журналов.</summary>
    public const string FileName = "create-infobase-debug.log";

    private static readonly object Sync = new();

    /// <summary>Переопределение включения (тесты); null — по настройке приложения.</summary>
    public static bool? EnabledOverride { get; set; }

    /// <summary>Переопределение каталога журнала (тесты); null — <see cref="PlatformPaths.LogDirectory"/>.</summary>
    public static string? DirectoryOverride { get; set; }

    /// <summary>True — подробное логирование включено.</summary>
    public static bool IsEnabled => EnabledOverride ?? false;

    /// <summary>Каталог, в который пишется <see cref="FileName"/>.</summary>
    public static string TraceDirectory =>
        string.IsNullOrWhiteSpace(DirectoryOverride) ? PlatformPaths.LogDirectory : DirectoryOverride!;

    /// <summary>
    /// Применяет настройку «Подробное логирование создания ИБ» из
    /// <see cref="Workspace1C.Models.AppSettings.CreateInfobaseVerboseLogging"/>.
    /// Выключение сбрасывает переопределение в null (по умолчанию логирование выключено).
    /// </summary>
    public static void ApplySettings(bool enabled) => EnabledOverride = enabled ? true : null;

    /// <summary>
    /// Маскирует секреты (пароль СУБД в строке подключения) перед записью в журнал.
    /// Ошибки маскирования не должны ронять операцию — возвращается исходный текст.
    /// </summary>
    public static string MaskForLog(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? string.Empty;

        try
        {
            return SensitiveDataMasker.MaskDbPassword(text!);
        }
        catch
        {
            return text!;
        }
    }

    /// <summary>Пишет этап операции (INFO).</summary>
    public static void Log(string stage, string? details = null) => Write("INFO", stage, details);

    /// <summary>Пишет предупреждение: файл диагностики + <see cref="IAppLogger.Warn"/>.</summary>
    public static void Warn(string stage, string? details = null) => Write("WARN", stage, details);

    /// <summary>Пишет ошибку: файл диагностики + <see cref="IAppLogger.Error"/>.</summary>
    public static void Error(string stage, string? details = null) => Write("ERROR", stage, details);

    private static void Write(string level, string stage, string? details)
    {
        if (!IsEnabled)
            return;

        var line = FormatLine(level, stage, details);
        Append(line);

        if (level != "INFO")
            TryWriteAppLogger(level, line);
    }

    private static string FormatLine(string level, string stage, string? details)
    {
        var masked = MaskForLog(details);
        return string.IsNullOrEmpty(masked)
            ? $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z | create | {level} | {stage}"
            : $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z | create | {level} | {stage} | {masked}";
    }

    /// <summary>
    /// Дописывает строку. Открываем с <see cref="FileShare.ReadWrite"/>, чтобы параллельное
    /// чтение журнала (диагностика/тесты) не приводило к потере строк. Ошибки записи молча
    /// пропускаются — диагностика не должна ломать создание ИБ.
    /// </summary>
    private static void Append(string line)
    {
        try
        {
            lock (Sync)
            {
                var directory = TraceDirectory;
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, FileName);
                var bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);
                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write,
                    FileShare.ReadWrite);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
        }
        catch
        {
            // Недоступный каталог журнала — диагностика пропускается.
        }
    }

    private static void TryWriteAppLogger(string level, string line)
    {
        try
        {
            var logger = AppServices.TryGetService<IAppLogger>();
            if (logger is null)
                return;
            if (level == "ERROR")
                logger.Error(line);
            else
                logger.Warn(line);
        }
        catch
        {
            // Журнал приложения может быть ещё не настроен.
        }
    }
}
