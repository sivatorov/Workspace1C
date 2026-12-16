#if WINDOWS
using System;
using System.Windows.Input;
using Workspace1C.Localization;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// Основная модель представления (Windows/WPF, partial): автозапуск при старте ОС
/// (функция №31 StartManager) и сохранение копии экрана по хоткею (функция №30).
/// </summary>
public partial class MainViewModel
{
    /// <summary>Автозапуск при старте ОС (функция №31): включён ли.</summary>
    public bool AutoStartEnabled
    {
        get => _autoStartEnabled;
        set => SetProperty(ref _autoStartEnabled, value);
    }

    /// <summary>
    /// «Сворачивать после запуска» (issue #198): при старте окно уходит в трей/панель задач.
    /// </summary>
    public bool MinimizeOnStartup
    {
        get => _minimizeOnStartup;
        set => SetProperty(ref _minimizeOnStartup, value);
    }

    /// <summary>Горячая клавиша сохранения копии экрана (функция №30). Пусто — не назначена.</summary>
    public string ScreenshotHotkey
    {
        get => _screenshotHotkey;
        set => SetProperty(ref _screenshotHotkey, value);
    }

    /// <summary>Каталог сохранения копий экрана (функция №30). Пусто — «Изображения».</summary>
    public string ScreenshotSaveDirectory
    {
        get => _screenshotSaveDirectory;
        set => SetProperty(ref _screenshotSaveDirectory, value);
    }

    /// <summary>Команда сохранения копии экрана в PNG (функция №30).</summary>
    public ICommand TakeScreenshotCommand { get; private set; } = null!;

    /// <summary>
    /// Применяет настройку автозапуска при старте ОС (функция №31): при включении пишет
    /// путь к приложению в ключ реестра <c>HKCU\...\Run</c>, при выключении — удаляет.
    /// Затем сохраняет настройку. Ошибки реестра не роняют приложение.
    /// </summary>
    public void ApplyAutoStart(bool enabled)
    {
        try
        {
            var service = AppServices.GetRequiredService<IAutoStartService>();
            // Issue #216: ключ сворачивания в трей пишется в автозапуск вместе с галочкой
            // «Сворачивать после запуска»; ручной запуск без ключа окно не прячет.
            if (enabled) service.Enable(MinimizeOnStartup);
            else service.Disable();
        }
        catch (Exception ex)
        {
            try { _logger.Warn("[autostart] Не удалось изменить автозапуск: " + ex.Message); }
            catch { /* ignore */ }
        }

        AutoStartEnabled = enabled;
        ScheduleSaveSettings();
    }

    /// <summary>
    /// Issue #198: приводит настройку автозапуска в соответствие с фактическим состоянием
    /// системы (запись в реестре). Вызывается при открытии настроек, чтобы галочка
    /// отражала реальность, даже если запись автозапуска менялась вне приложения.
    /// </summary>
    public void SyncAutoStartState()
    {
        try
        {
            var service = AppServices.GetRequiredService<IAutoStartService>();
            if (!service.IsAvailable)
                return;
            var actual = service.IsEnabled();
            if (actual == AutoStartEnabled)
                return;
            AutoStartEnabled = actual;
            ScheduleSaveSettings();
        }
        catch (Exception ex)
        {
            try { _logger.Warn("[autostart] Не удалось прочитать состояние автозапуска: " + ex.Message); }
            catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Issue #198: применяет настройку «Сворачивать после запуска» и сохраняет её.
    /// Свёртывание при старте выполняется главным окном (см. <c>ApplyStartupMinimize</c>).
    /// </summary>
    public void ApplyMinimizeOnStartup(bool enabled)
    {
        MinimizeOnStartup = enabled;
        ScheduleSaveSettings();
        // Issue #216: синхронизируем запись автозапуска — ключ сворачивания добавляется
        // или снимается вместе с галочкой.
        ReconcileAutoStartEntry();
    }

    /// <summary>
    /// Issue #216: приводит запись автозапуска в соответствие с галочкой «Сворачивать после
    /// запуска» (добавляет/снимает ключ). Вызывается при старте (миграция старых записей без
    /// ключа) и при изменении галочки. Ошибки записи не роняют приложение.
    /// </summary>
    public void ReconcileAutoStartEntry()
    {
        if (!AutoStartEnabled)
            return;
        try
        {
            var service = AppServices.GetRequiredService<IAutoStartService>();
            service.Enable(MinimizeOnStartup);
        }
        catch (Exception ex)
        {
            try { _logger.Warn("[autostart] Не удалось обновить запись автозапуска: " + ex.Message); }
            catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Сохраняет копию экрана в PNG (функция №30) в настроенный каталог. При неудаче
    /// показывает сообщение об ошибке, при успехе — путь к сохранённому файлу.
    /// </summary>
    public void TakeScreenshot()
    {
        try
        {
            var service = AppServices.GetRequiredService<IScreenshotService>();
            var path = service.Capture(ScreenshotSaveDirectory);
            _dialogs.ShowInfo(string.Format(
                LocalizationManager.T("Settings.Screenshot.Saved"), path),
                LocalizationManager.T("Settings.Screenshot.Title"));
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(string.Format(
                LocalizationManager.T("Settings.Screenshot.Failed"), ex.Message),
                LocalizationManager.T("Settings.Screenshot.Title"));
        }
    }
}
#endif