namespace Workspace1C.Services;

/// <summary>
/// Issue #216: чистый построитель командной строки записи автозапуска. Ключ
/// <see cref="StartupLaunchContext.MinimizeFlag"/> добавляется, когда приложение должно
/// сворачиваться в трей при старте (галочка «Сворачивать после запуска»), и отсутствует,
/// когда сворачивание не требуется. Единая точка для Windows (ключ реестра
/// <c>HKCU\...\Run</c>) и Linux (файл <c>~/.config/autostart/*.desktop</c>).
/// </summary>
public static class AutoStartCommandLine
{
    /// <summary>
    /// Значение для ключа реестра <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>:
    /// <c>"<путь>"[ --startup-minimized]</c>.
    /// </summary>
    public static string BuildWindows(string executablePath, bool startMinimized) =>
        startMinimized
            ? $"\"{executablePath}\" {StartupLaunchContext.MinimizeFlag}"
            : $"\"{executablePath}\"";

    /// <summary>
    /// Значение строки <c>Exec=</c> файла автозапуска десктоп-окружения (Linux):
    /// <c>"<путь>"[ --startup-minimized]</c>.
    /// </summary>
    public static string BuildDesktop(string executablePath, bool startMinimized) =>
        startMinimized
            ? $"\"{executablePath}\" {StartupLaunchContext.MinimizeFlag}"
            : $"\"{executablePath}\"";
}
