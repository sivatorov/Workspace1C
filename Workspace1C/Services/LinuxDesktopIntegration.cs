#if LINUX
using System;
using System.IO;
using System.Reflection;

namespace Workspace1C.Services;

/// <summary>
/// Интеграция single-file сборки с рабочим столом Linux (issue #226):
/// устанавливает иконку из встроенного ресурса <c>app_icon_preview.png</c> в
/// <c>~/.local/share/icons/hicolor/256x256/apps/workspace1c.png</c> и создаёт/обновляет
/// <c>~/.local/share/applications/workspace1c.desktop</c> с <c>StartupWMClass=Workspace1C</c>.
/// Благодаря этому приложение отображается с фирменной иконкой (а не белым значком)
/// при закреплении на панели задач (GNOME/KDE/XFCE/Cinnamon) и в меню приложений.
/// </summary>
public static class LinuxDesktopIntegration
{
    public const string DesktopFileName = "workspace1c.desktop";
    public const string IconName = "workspace1c";
    private const string EmbeddedIconResource = "app_icon_preview.png";

    /// <summary>
    /// Гарантирует наличие иконки и <c>.desktop</c>-файла пользователя для текущего
    /// исполняемого файла. Все ошибки ввода-вывода подавляются — интеграция с DE
    /// не должна мешать запуску приложения.
    /// </summary>
    public static void EnsureDesktopEntryInstalled()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return;

            // Не регистрируем dotnet-хост при запуске через `dotnet run` / тесты.
            var fileName = Path.GetFileName(exePath);
            if (string.Equals(fileName, "dotnet", StringComparison.OrdinalIgnoreCase))
                return;

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(home))
                return;

            var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var dataRoot = string.IsNullOrWhiteSpace(xdgDataHome)
                ? Path.Combine(home, ".local", "share")
                : xdgDataHome;

            var iconPath = InstallIcon(dataRoot);
            InstallDesktopFile(dataRoot, exePath, iconPath);
        }
        catch
        {
            // Ошибки файловой системы не должны влиять на запуск приложения.
        }
    }

    private static string InstallIcon(string dataRoot)
    {
        var iconDir = Path.Combine(dataRoot, "icons", "hicolor", "256x256", "apps");
        Directory.CreateDirectory(iconDir);
        var iconPath = Path.Combine(iconDir, IconName + ".png");

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedIconResource);
        if (stream is null)
            return IconName;

        if (!File.Exists(iconPath) || new FileInfo(iconPath).Length != stream.Length)
        {
            using var fs = File.Create(iconPath);
            stream.CopyTo(fs);
        }

        return iconPath;
    }

    private static void InstallDesktopFile(string dataRoot, string exePath, string iconPath)
    {
        var appsDir = Path.Combine(dataRoot, "applications");
        Directory.CreateDirectory(appsDir);
        var desktopPath = Path.Combine(appsDir, DesktopFileName);

        var escapedExec = exePath.Contains(' ') ? $"\"{exePath}\"" : exePath;
        var iconValue = File.Exists(iconPath) ? iconPath : IconName;

        var content =
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Version=1.0\n" +
            "Name=Workspace 1C\n" +
            "Comment=Менеджер информационных баз 1С:Предприятие\n" +
            $"Exec={escapedExec} %u\n" +
            $"Icon={iconValue}\n" +
            "Terminal=false\n" +
            "Categories=Development;Utility;\n" +
            "StartupNotify=true\n" +
            "StartupWMClass=Workspace1C\n";

        if (File.Exists(desktopPath))
        {
            try
            {
                if (string.Equals(File.ReadAllText(desktopPath), content, StringComparison.Ordinal))
                    return;
            }
            catch
            {
                // Перезапишем файл ниже.
            }
        }

        File.WriteAllText(desktopPath, content);
    }
}
#endif
