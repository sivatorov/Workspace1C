#if WINDOWS
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;
using Microsoft.Win32;

namespace Workspace1C
{
    /// <summary>
    /// Диалог настроек приложения с горизонтальными вкладками:
    /// «Платформы», «Отображение», «Клавиши», «Настройки», «ibases.v8i», «Базы» и «О программе».
    /// Управление группами — в основном окне (добавление/редактирование через список баз).
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly SettingsViewModel _settings;
        private readonly IDialogService _dialogs =
            AppServices.GetRequiredService<IDialogService>();
        private List<string> _installedPlatformVersions;
        private readonly ObservableCollection<string> _additionalPlatformPaths = new();
        private bool _showFavoritesButton = true;
        private bool _showPinnedButton = true;
        private bool _showTags = true;
        private readonly ObservableCollection<FavoriteHotkeyItem> _favoriteHotkeyItems = new();
        private readonly ObservableCollection<ColumnOrderItem> _columnOrderItems = new();

        // ---- Шрифт интерфейса ----
        // Рабочие копии настроек шрифтов областей хранятся в SettingsViewModel.ElementFonts.
        private string _currentElement = Themes.ThemeManager.FontDefault;

        // ---- Резервное копирование профиля ----
        private System.Windows.Controls.TextBox _profileDirBox = null!;
        private System.Windows.Controls.CheckBox _profileRestoreCheck = null!;

        // ---- Цветовое оформление ----
        private readonly ObservableCollection<ColorItem> _colorItems = new();
        private bool _suppressSchemeEvent;

        // ---- Язык интерфейса ----
        // Выбранный в окне язык. Применяется в обработчике «Сохранить», чтобы
        // «Отмена» не меняла текущий язык и не перезаписывала settings.json (issue #206).
        private string? _pendingLanguageCode;

        // ---- Компактный режим ----
        // Признак «идёт начальная установка значения переключателя»: пока он стоит,
        // событие Checked/Unchecked не должно вызывать ApplyCompactMode, иначе простое
        // открытие окна настроек повторно масштабирует главное окно («прыжок отступов»,
        // issue #199) и компактный режим не возвращается к прежнему виду.
        private bool _suppressCompactEvent;

        // ---- Интеграция с проводником (функция №12) ----
        // Признак «идёт начальная установка значения переключателя»: пока он стоит,
        // событие Checked/Unchecked не должно вызывать повторную регистрацию в реестре.
        private bool _suppressExplorerEvent;

        // ---- Автозапуск при старте ОС (функция №31, Этап 8) ----
        // Признак «идёт начальная установка значения переключателя»: пока он стоит,
        // событие Checked/Unchecked не должно вызывать повторную запись в реестр.
        private bool _suppressAutoStartEvent;

        // ---- «Сворачивать после запуска» (issue #198) ----
        // Признак начальной установки значения: событие Checked/Unchecked при открытии
        // окна не должно повторно сохранять настройку.
        private bool _suppressMinimizeOnStartupEvent;

        // ---- Доли цвета строки-папки (issue #145) ----
        // Признак «идёт начальная установка значений слайдеров»: пока он стоит,
        // ValueChanged не должен применять настройки и сохранять их.
        private bool _suppressGroupTintEvent;
        // Исходные доли на момент открытия окна: «Отмена» возвращает их,
        // «ОК» сохраняет текущие значения.
        private int _originalGroupColorTintPercent = Models.ColorScheme.DefaultGroupRowTintPercent;
        private int _originalGroupColorHoverTintPercent = Models.ColorScheme.DefaultGroupRowHoverTintPercent;

        /// <summary>
        /// Создаёт диалог настроек приложения.
        /// </summary>
        /// <param name="viewModel">Главная модель представления приложения.</param>
        public SettingsWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            // Пункт 2 плана ПРО: блок «Лицензия» на вкладке «О программе» всегда виден.
            // Метод заполняет элементы, подписывается на EditionService.Changed и
            // отписывается при закрытии окна (SettingsWindow.Platforms.cs).
            InitializeAboutLicense();
            // issue #71 (комментарий 7OH «Я всё ещё могу сжать настройки почти до нуля»):
            // гарантированный зажим размеров к MinWidth/MinHeight при ЛЮБОМ способе
            // изменения размера (в т.ч. быстрый ресайз мышью, растяжение оконного
            // менеджера Linux) — не только при открытии/восстановлении.
            SizeChanged += (_, e) =>
            {
                if (MinWidth > 0 && e.NewSize.Width < MinWidth)
                {
                    Width = MinWidth;
                    return;
                }
                if (MinHeight > 0 && e.NewSize.Height < MinHeight)
                    Height = MinHeight;
            };
            _viewModel = viewModel;
            // Issue #145: начальные значения слайдеров долей цвета строки-папки.
            InitializeGroupColorTintUi();
            // issue #71 (последний комментарий RizvanShikhammatov «нельзя ли запоминать
            // размеры этого окна?»): восстановление сохранённых размеров окна (до показа,
            // чтобы не «мигало») и сохранение фактические размеров при закрытии. Размер
            // зажимается к MinWidth/MinHeight; 0 в настройках — стартовый размер из XAML.
            RestoreSavedWindowSize();
            Closed += (_, _) => SaveWindowSize();
            // Шаблон имени COM-коннектора 1С (issue #175): показываем текущее значение.
            if (ComConnectorNameTemplateBox != null)
                ComConnectorNameTemplateBox.Text = viewModel.ComConnectorNameTemplate;
            // Режим функциональности (Этап 10 StartManager) и подсказки о 1CLaunch.cfg/портативном режиме.
            InitializeFunctionalModeUi();
            // Интерактивный предпросмотр имени COM-коннектора (issue #175): реагирует
            // на изменение и шаблона, и версии. Поле версии в настройки не сохраняется.
            if (ComConnectorNameTemplateBox != null && ComConnectorPreviewVersionBox != null)
            {
                ComConnectorNameTemplateBox.TextChanged += (_, _) => UpdateComConnectorPreview();
                ComConnectorPreviewVersionBox.TextChanged += (_, _) => UpdateComConnectorPreview();
                UpdateComConnectorPreview();
            }
            // Таймаут определения свойств конфигурации через COM (issue #174).
            if (ComDetectTimeoutMsBox != null)
                ComDetectTimeoutMsBox.Text = viewModel.ComDetectTimeoutMs.ToString();
            // Быстрая TCP-проверка порта кластера перед COM (функция 12, 0.3.9.233).
            if (AvailabilityTcpPrecheckCheckBox != null)
                AvailabilityTcpPrecheckCheckBox.IsChecked = viewModel.AvailabilityTcpPrecheckEnabled;
            // Глубина истории запусков одной базы (issue #246).
            if (MaxLaunchHistoryDepthBox != null)
                MaxLaunchHistoryDepthBox.Text = viewModel.MaxLaunchHistoryPerBase.ToString();
            // Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96).
            if (MaintenanceFreeSpaceWarningGbBox != null)
                MaintenanceFreeSpaceWarningGbBox.Text = viewModel.MaintenanceFreeSpaceWarningGb.ToString();
            // Общий тип СУБД по умолчанию (issue #106, v1.0.1.73).
            if (DefaultDbmsCombo != null)
                DefaultDbmsCombo.SelectedIndex = Services.DbmsDefaults.ParseSetting(viewModel.DefaultDbmsKind) switch
                {
                    Services.DbmsKind.PostgreSql => 1,
                    Services.DbmsKind.MsSql => 2,
                    _ => 0
                };
            // Каталоги шаблонов конфигураций: показываем сохранённые значения при открытии,
            // иначе список выглядел бы пустым и «ОК» затирал их пустым списком (как в Avalonia).
            if (TemplatePathsList != null)
            {
                TemplatePathsList.Items.Clear();
                foreach (var p in viewModel.TemplateCatalogPaths ?? new System.Collections.Generic.List<string>())
                {
                    if (!string.IsNullOrWhiteSpace(p))
                        TemplatePathsList.Items.Add(p);
                }
            }
            // Учётные данные ИТС (issue #333): выбранная запись справочника или «Основная».
            ReloadItsAccountsCombo();
            // Глобальное действие по двойному щелчку на базе (функция №28 StartManager).
            InitGlobalDoubleClickCombo();
            // Подтверждение выполнения пользовательских действий (функция 7, 0.3.9.197).
            if (ConfirmCustomActionsCheck != null)
                ConfirmCustomActionsCheck.IsChecked = viewModel.ConfirmCustomActions;
            // Правка структуры меню «Утилиты» (issue #374).
            if (UtilitiesMenuEditingCheck != null)
                UtilitiesMenuEditingCheck.IsChecked = viewModel.UtilitiesMenuEditingEnabled;
            if (ShowBaseIconsCheck != null)
                ShowBaseIconsCheck.IsChecked = viewModel.ShowBaseIcons;
            InitializeConfigIconRulesUi();
            InitializeUpdateVariantUi();
            // Правка структуры меню трея (issue #62).
            if (TrayMenuEditingCheck != null)
                TrayMenuEditingCheck.IsChecked = viewModel.TrayMenuEditingEnabled;
            // Правка структуры контекстного меню базы (issue #56).
            if (ContextMenuEditingCheck != null)
                ContextMenuEditingCheck.IsChecked = viewModel.ContextMenuEditingEnabled;
            // Общая авторизация для всех ИБ (issue #57): значения из настроек.
            InitCommonAuthSettings();
            // Блокировка сеансов ИБ (функция №20, Ctrl+Alt+L) и временная блокировка
            // приложения паролем (функция №19): показываем текущие значения сочетаний.
            if (HotkeySessionLockBox != null)
                HotkeySessionLockBox.Value = viewModel.HotkeySessionLock;
            if (HotkeyLockAppBox != null)
                HotkeyLockAppBox.Value = viewModel.HotkeyLockApp;
            // Администрирование ИБ (Этап 6, функция №29 + консоль серверов).
            if (HotkeyCheckIntegrityBox != null)
                HotkeyCheckIntegrityBox.Value = viewModel.HotkeyCheckIntegrity;
            if (HotkeyServerConsoleBox != null)
                HotkeyServerConsoleBox.Value = viewModel.HotkeyServerConsole;
            // Инспектор процессов 1С (issue #134, доработка ArtyoZ): Ctrl+Alt+I.
            if (HotkeyProcessInspectorBox != null)
                HotkeyProcessInspectorBox.Value = viewModel.HotkeyProcessInspector;
            // Управление службами (issue #11): Ctrl+Shift+S по умолчанию.
            if (HotkeyServicesBox != null)
                HotkeyServicesBox.Value = viewModel.HotkeyServices;
            // Меню служб (issue #11, пункт 6): Ctrl+Shift+Alt+S по умолчанию.
            if (HotkeyServicesMenuBox != null)
                HotkeyServicesMenuBox.Value = viewModel.HotkeyServicesMenu;
            // «Собрать диагностику» (issue #99, v1.0.1.23): по умолчанию пусто.
            if (HotkeyCollectDiagnosticsBox != null)
                HotkeyCollectDiagnosticsBox.Value = viewModel.HotkeyCollectDiagnostics;
            // Масштаб строк списка (issue #303): Ctrl++ / Ctrl+- / Ctrl+0.
            if (HotkeyZoomInBox != null)
                HotkeyZoomInBox.Value = viewModel.HotkeyZoomIn;
            if (HotkeyZoomOutBox != null)
                HotkeyZoomOutBox.Value = viewModel.HotkeyZoomOut;
            if (HotkeyZoomResetBox != null)
                HotkeyZoomResetBox.Value = viewModel.HotkeyZoomReset;
            _settings = new SettingsViewModel(viewModel);
            // Дополнительные каталоги кеша 1С (issue #109): один путь в строке.
            if (AdditionalCacheRootsBox != null)
                AdditionalCacheRootsBox.Text = string.Join(Environment.NewLine, viewModel.AdditionalCacheRoots);
            _installedPlatformVersions = new List<string>(viewModel.InstalledPlatformVersions);
            foreach (var path in viewModel.AdditionalPlatformSearchPaths)
                _additionalPlatformPaths.Add(path);
            if (AdditionalPathsList != null)
                AdditionalPathsList.ItemsSource = _additionalPlatformPaths;
            UpdatePlatformsDisplay();
            InitializeDefaultArchitecture();
            InitializeSyncSettings();
            InitializeDisplaySettings();
            InitializeFontSettings();
            InitializeFavoriteHotkeys();
            InitializeExportTimestampSettings();
            InitializeColorSchemes();
            InitializeLanguage();
            InitializeProfileBackupTab();
            InitializeAccountsTab();
            // Вкладка «Логирование» (issue #80): направления логирования и общий
            // выключатель «CM_ON». Значения читаются из trace.json (по умолчанию
            // все направления выключены; ERROR/WARN пишутся всегда).
            InitializeLoggingTab();

            // Интеграция с проводником (функция №12): показываем текущее значение и
            // блокируем событие на время начальной установки (повторная регистрация не нужна).
            if (ExplorerIntegrationCheck != null)
            {
                _suppressExplorerEvent = true;
                ExplorerIntegrationCheck.IsChecked = viewModel.ExplorerIntegrationEnabled;
                _suppressExplorerEvent = false;
            }
            // Автозапуск при старте ОС (функция №31) и копия экрана (функция №30, Этап 8):
            // показываем текущие значения.
            // Issue #198: перед показом сверяем настройку с фактическим состоянием
            // системы (запись в реестре могла быть изменена вне приложения).
            viewModel.SyncAutoStartState();
            if (AutoStartCheck != null)
            {
                _suppressAutoStartEvent = true;
                AutoStartCheck.IsChecked = viewModel.AutoStartEnabled;
                _suppressAutoStartEvent = false;
            }
            if (MinimizeOnStartupCheck != null)
            {
                _suppressMinimizeOnStartupEvent = true;
                MinimizeOnStartupCheck.IsChecked = viewModel.MinimizeOnStartup;
                _suppressMinimizeOnStartupEvent = false;
            }
            if (ScreenshotDirectoryBox != null)
                ScreenshotDirectoryBox.Text = viewModel.ScreenshotSaveDirectory;
            if (HotkeyScreenshotBox != null)
                HotkeyScreenshotBox.Value = viewModel.ScreenshotHotkey;

            // ESC сначала закрывает открытые всплывающие подсказки, а только потом окно (issue #270).
            // Раньше первый ESC в настройках закрывал всё окно целиком, хотя подсказок там могло
            // быть открыто больше двух. Preview перехватывает клавишу до того, как её обработает
            // кнопка «Отмена» (IsCancel); если подсказки были закрыты — окно на этом ESC не закроется.
            PreviewKeyDown += OnSettingsPreviewKeyDown;

            // Отслеживание открытых ToolTip и перехват ESC перенесены в общий механизм
            // ToolTipCloser (issues #270/#275): он отслеживает сами инстансы ToolTip (в т.ч.
            // внутренние для строковых подсказок ToolTip="..."), закрывает их по первому ESC
            // глобально (класс-обработчик UIElement.PreviewKeyDownEvent) и при потере фокуса
            // приложением (Application.Deactivated). Регистрация идемпотентна.
            ToolTipCloser.Register();

            // Подсказки скрываются при потере фокуса окна (issue #275), как контекстное меню:
            // при клике в другое окно/приложение открытый тултип исчезает, а не «висит» поверх.
            // Application.Deactivated покрывает все окна приложения целиком.
            Deactivated += (_, _) => ToolTipCloser.CloseAll();
        }

        // ---- Запоминание размеров окна «Настройки» (issue #71) ----

        /// <summary>
        /// Восстанавливает сохранённые размеры окна (issue #71): 0 в настройках —
        /// «не задано», остаётся стартовый размер из XAML; иначе размер зажимается
        /// к MinWidth/MinHeight. Читается из настроек через репозиторий: WPF-версия
        /// MainViewModel не ведёт кэш AppSettings-полей размеров окон.
        /// </summary>
        private void RestoreSavedWindowSize()
        {
            var settings = AppServices.GetRequiredService<IInfobaseRepository>().LoadSettings();
            var width = WindowSizeStore.ApplyMin(settings.SettingsWindowWidth, MinWidth);
            var height = WindowSizeStore.ApplyMin(settings.SettingsWindowHeight, MinHeight);
            if (width > 0) Width = width;
            if (height > 0) Height = height;
        }

        /// <summary>
        /// Сохраняет фактические размеры окна при закрытии (issue #71): только в обычном
        /// состоянии (не свёрнуто/развёрнуто) и не ниже минимумов. Пишется через репозиторий
        /// (мутация LoadSettings → SaveSettings): сохранение <see cref="MainViewModel.SaveSettings"/>
        /// не перезаписывает эти поля (свежезагруженный экземпляр их не трогает).
        /// </summary>
        private void SaveWindowSize()
        {
            if (WindowState != WindowState.Normal)
                return;
            if (!(ActualWidth >= MinWidth && ActualHeight >= MinHeight))
                return;
            var repository = AppServices.GetRequiredService<IInfobaseRepository>();
            var settings = repository.LoadSettings();
            WindowSizeStore.SaveSize(settings, WindowSizeStore.StoredWindowKind.Settings,
                ActualWidth, ActualHeight);
            repository.SaveSettings(settings);
        }

        // ---- Общая авторизация для всех ИБ (issue #57) ----

        /// <summary>
        /// Заполняет блок «Общая авторизация» из настроек: для «1С:Предприятия» —
        /// <see cref="MainViewModel.CommonEnterpriseAuth"/>, для «Конфигуратора» —
        /// <see cref="MainViewModel.CommonConfiguratorAuth"/>. Режим — соответствующей
        /// радиокнопкой, логин и пароль — текстовыми полями.
        /// </summary>
        private void InitCommonAuthSettings()
        {
            InitCommonAuthMode(CommonEnterprisePromptRadio, CommonEnterpriseCredentialsRadio,
                CommonEnterpriseOsRadio, CommonEnterpriseUserBox, CommonEnterprisePasswordBox,
                _viewModel.CommonEnterpriseAuth);
            InitCommonAuthMode(CommonConfiguratorPromptRadio, CommonConfiguratorCredentialsRadio,
                CommonConfiguratorOsRadio, CommonConfiguratorUserBox, CommonConfiguratorPasswordBox,
                _viewModel.CommonConfiguratorAuth);
            UpdateCommonAuthFieldsVisibility();
        }

        /// <summary>Заполняет один набор радиокнопок и полей логина/пароля из настроек.</summary>
        private static void InitCommonAuthMode(RadioButton? promptRadio, RadioButton? credentialsRadio,
            RadioButton? osRadio, TextBox? userBox, PasswordBox? passwordBox, InfobaseAuthSettings? auth)
        {
            var mode = auth?.AuthenticationMode ?? AuthenticationMode.Prompt;
            if (promptRadio != null)
                promptRadio.IsChecked = mode == AuthenticationMode.Prompt;
            if (credentialsRadio != null)
                credentialsRadio.IsChecked = mode == AuthenticationMode.Credentials;
            if (osRadio != null)
                osRadio.IsChecked = mode == AuthenticationMode.Windows;
            if (userBox != null)
                userBox.Text = auth?.User ?? string.Empty;
            if (passwordBox != null)
                passwordBox.Password = auth?.Password ?? string.Empty;
        }

        /// <summary>Переключает видимость полей логина/пароля: только при «Автоматическом входе».</summary>
        private void OnCommonAuthMode_Checked(object sender, RoutedEventArgs e)
            => UpdateCommonAuthFieldsVisibility();

        /// <summary>
        /// Поля логина/пароля подблоков «Общая авторизация» показываются только в режиме
        /// «Автоматический вход» (credentials), как в свойствах информационной базы.
        /// </summary>
        private void UpdateCommonAuthFieldsVisibility()
        {
            if (CommonEnterpriseCredentialsGrid != null)
            {
                CommonEnterpriseCredentialsGrid.Visibility = CommonEnterpriseCredentialsRadio?.IsChecked == true
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            if (CommonConfiguratorCredentialsGrid != null)
            {
                CommonConfiguratorCredentialsGrid.Visibility = CommonConfiguratorCredentialsRadio?.IsChecked == true
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Обновляет интерактивный предпросмотр имени COM-коннектора (issue #175):
        /// разворачивает шаблон по введённой версии. Имя без плейсхолдеров показывается
        /// как есть, даже если поле версии пусто (issue #175). При null (пустой шаблон
        /// либо шаблон с плейсхолдерами, который по этой версии развернуть нельзя)
        /// выводится placeholder.
        /// </summary>
        private void UpdateComConnectorPreview()
        {
            if (ComConnectorPreviewResultBox == null || ComConnectorNameTemplateBox == null || ComConnectorPreviewVersionBox == null)
                return;

            var result = ComConnectorTemplate.Expand(ComConnectorNameTemplateBox.Text, ComConnectorPreviewVersionBox.Text);
            ComConnectorPreviewResultBox.Text = result ?? LocalizationManager.T("Settings.General.ComConnectorPreviewEmpty");
        }

        /// <summary>Переключатель компактного режима: применяет изменение сразу и сохраняет.</summary>
        private void OnCompactMode_Toggled(object sender, RoutedEventArgs e)
        {
            // Начальная установка значения переключателя событием не считается:
            // повторное масштабирование при открытии окна настроек — «прыжок
            // отступов» (issue #199), компактный режим не возвращается к прежнему.
            if (_suppressCompactEvent)
                return;
            if (CompactModeCheck is null)
                return;
            _viewModel.ApplyCompactMode(CompactModeCheck.IsChecked == true);
        }

        /// <summary>Переключатель интеграции с проводником: применяет изменение сразу и сохраняет.</summary>
        private void OnExplorerIntegration_Toggled(object sender, RoutedEventArgs e)
        {
            // Начальная установка значения переключателя событием не считается,
            // чтобы не выполнять лишнюю регистрацию/удаление из реестра при открытии окна.
            if (_suppressExplorerEvent)
                return;
            if (ExplorerIntegrationCheck is null)
                return;
            _viewModel.ApplyExplorerIntegration(ExplorerIntegrationCheck.IsChecked == true);
        }

        /// <summary>Переключатель автозапуска при старте ОС (функция №31): применяет изменение сразу и сохраняет.</summary>
        private void OnAutoStart_Toggled(object sender, RoutedEventArgs e)
        {
            // Начальная установка значения переключателя событием не считается,
            // чтобы не выполнять лишнюю запись/удаление из реестра при открытии окна.
            if (_suppressAutoStartEvent)
                return;
            if (AutoStartCheck is null)
                return;
            _viewModel.ApplyAutoStart(AutoStartCheck.IsChecked == true);
        }

        /// <summary>
        /// Переключатель «Сворачивать после запуска» (issue #198): сохраняет настройку сразу.
        /// Само свёртывание применяется при следующем старте приложения.
        /// </summary>
        private void OnMinimizeOnStartup_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressMinimizeOnStartupEvent)
                return;
            if (MinimizeOnStartupCheck is null)
                return;
            _viewModel.ApplyMinimizeOnStartup(MinimizeOnStartupCheck.IsChecked == true);
        }

        /// <summary>Выбор каталога сохранения копий экрана (функция №30).</summary>
        private void OnScreenshotBrowse_Click(object sender, RoutedEventArgs e)
        {
            var selected = _dialogs.OpenFolderDialog(
                LocalizationManager.T("Settings.Screenshot.ChooseDir"), ScreenshotDirectoryBox?.Text);
            if (!string.IsNullOrWhiteSpace(selected) && ScreenshotDirectoryBox != null)
                ScreenshotDirectoryBox.Text = selected;
        }

        /// <summary>
        /// Список установленных версий платформы 1С.
        /// </summary>
        public List<string> Result => _installedPlatformVersions;

        /// <summary>
        /// Живая строка версии для вкладки «О программе»: номер из InformationalVersion
        /// без суффикса «+<sha>», как в Avalonia-версии (SettingsWindow.Avalonia.cs).
        /// </summary>
        public string AboutVersion =>
            string.Format(LocalizationManager.T("Settings.About.Version"), VersionInfo.Display());

        /// <summary>
        /// Строгий разбор времени суток расписания синхронизации (ЧЧ:ММ или Ч:ММ; issue #199 —
        /// допускается список времён через запятую). Обычный TryParse принимает «9» как девять
        /// суток и «25:00» как длительность, поэтому проверяем явно и не принимаем значения
        /// от 24 часов и больше. Единая точка разбора — <see cref="ScheduleTimeList"/>.
        /// </summary>
        private static bool IsValidScheduleTime(string value) => ScheduleTimeList.IsValid(value);

        /// <summary>Проверяет, что строка — допустимый шаблон даты-времени .NET.</summary>
        private static bool IsValidTimestampFormat(string? format)
        {
            if (string.IsNullOrWhiteSpace(format))
                return true;
            try
            {
                _ = DateTime.Now.ToString(format!.Trim());
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>
        /// Инициализирует UI вкладки «Настройки» для режима функциональности (Этап 10 StartManager):
        /// выбирает текущий режим и показывает подсказки о портативном режиме и файле 1CLaunch.cfg.
        /// </summary>
        private void InitializeFunctionalModeUi()
        {
            try
            {
                if (FunctionalModeComboBox != null)
                {
                    var mode = _viewModel.FunctionalMode;
                    for (var i = 0; i < FunctionalModeComboBox.Items.Count; i++)
                    {
                        if (FunctionalModeComboBox.Items[i] is ComboBoxItem it &&
                            string.Equals(it.Tag as string, mode, StringComparison.OrdinalIgnoreCase))
                        {
                            FunctionalModeComboBox.SelectedIndex = i;
                            break;
                        }
                    }
                }

                if (FunctionalModeHintText != null)
                {
                    // Подсказка по текущему режиму функциональности (issue #263): у каждого
                    // режима («Пользователь»/«Специалист»/«Разработчик») своё пояснение,
                    // а не только у ограничивающего «Пользователя». Пояснение обновляется
                    // сразу при выборе режима, чтобы разницу «Специалист»/«Разработчик»
                    // пользователь видел без повторного открытия окна.
                    void UpdateFunctionalModeHint()
                    {
                        var code = FunctionalModeComboBox?.SelectedItem is ComboBoxItem it && it.Tag is string c
                            ? c
                            : _viewModel.FunctionalMode;
                        FunctionalModeHintText.Text = Models.FunctionalModes.Parse(code) switch
                        {
                            Models.FunctionalMode.User => LocalizationManager.T("FunctionalMode.UserHint"),
                            Models.FunctionalMode.Developer => LocalizationManager.T("FunctionalMode.DeveloperHint"),
                            _ => LocalizationManager.T("FunctionalMode.SpecialistHint")
                        };
                    }

                    UpdateFunctionalModeHint();
                    if (FunctionalModeComboBox != null)
                        FunctionalModeComboBox.SelectionChanged += (_, __) => UpdateFunctionalModeHint();
                }

                if (LaunchConfigHintText != null)
                {
                    var hasConfig = Workspace1C.Services.OneCLaunchConfigReader.FindConfigFile() != null;
                    LaunchConfigHintText.Text = hasConfig
                        ? LocalizationManager.T("FunctionalMode.LaunchConfigPresent")
                        : LocalizationManager.T("FunctionalMode.LaunchConfigAbsent");
                    if (Workspace1C.Services.PortablePaths.IsPortable)
                        LaunchConfigHintText.Text += " " + LocalizationManager.T("FunctionalMode.Portable");
                }
            }
            catch
            {
                // Инициализация подсказок не должна ломать открытие окна настроек.
            }
        }

        /// <summary>
        /// Открывает редактор структуры меню «Утилиты» (issue #374): дерево компоновки,
        /// перемещение/отключение/группировка пунктов, иконки, сохранение/загрузка в файл.
        /// </summary>
        private void OnUtilitiesMenuEdit_Click(object sender, RoutedEventArgs e)
        {
            var store = AppServices.TryGetService<IUtilitiesMenuLayoutStore>();
            var win = new UtilitiesMenuEditorWindow(store)
            {
                Owner = this,
            };
            win.ShowDialog();
        }

        /// <summary>
        /// Открывает редактор группы «Мои программы» (issue #91): список своих программ под
        /// кнопками запуска, иконки из файла и переключатель «списком / иконками».
        /// После закрытия режим отображения применяется и панель перечитывает список.
        /// Issue #158 (1.0.1.123): окно открывается через общий guard — повторный клик
        /// активирует уже открытый редактор, второе окно не создаётся.
        /// </summary>
        private void OnCustomProgramsEdit_Click(object sender, RoutedEventArgs e)
        {
            var win = CustomProgramsWindow.ShowEditor(this, _viewModel.CustomProgramsViewMode);
            _viewModel.CustomProgramsViewMode = win.ViewMode;
            _viewModel.ReloadCustomPrograms();
        }

        /// <summary>
        /// Открывает редактор структуры контекстного меню базы (issue #56): дерево
        /// компоновки, перемещение/отключение/группировка пунктов, разделители,
        /// сохранение/загрузка в файл context_menu_layout.json.
        /// </summary>
        private void OnContextMenuEdit_Click(object sender, RoutedEventArgs e)
        {
            var store = AppServices.TryGetService<IContextMenuLayoutStore>();
            var win = new ContextMenuEditorWindow(store)
            {
                Owner = this,
            };
            win.ShowDialog();
        }

        /// <summary>
        /// Открывает редактор структуры меню трея (issue #62): дерево блоков, порядок,
        /// видимость, стиль («Блок меню»/«Подменю»), пользовательские группы, разделители,
        /// сохранение/загрузка в файл tray_menu_layout.json.
        /// </summary>
        private void OnTrayMenuEdit_Click(object sender, RoutedEventArgs e)
        {
            var store = AppServices.TryGetService<ITrayMenuLayoutStore>();
            var win = new TrayMenuEditorWindow(store)
            {
                Owner = this,
            };
            win.ShowDialog();
        }

        private void OnSave_Click(object sender, RoutedEventArgs e)
        {
            // Валидация времени расписания синхронизации: обычный TimeSpan.TryParse
            // принимал «9» как девять суток и «25:00» как длительность, из-за чего
            // расписание молча не срабатывало (issue #207). Не сохраняем заведомо
            // неверное значение и показываем пример правильного.
            if (SyncTriggerComboBox.SelectedIndex == (int)IbasesSyncTrigger.Schedule)
            {
                var schedule = SyncScheduleTimePicker.Text?.Trim() ?? string.Empty;
                if (!IsValidScheduleTime(schedule))
                {
                    _dialogs.ShowWarning(LocalizationManager.T("Settings.Ibases.ScheduleTimeInvalid"),
                        LocalizationManager.T("Settings.Ibases.ScheduleTime"));
                    return;
                }
            }

            // Валидация шаблона даты-времени для имени файла выгрузки (issue #207):
            // не сохраняем неверный шаблон, чтобы следующая выгрузка .dt/.cf не падала.
            if (AddTimestampToExportFileNameCheck.IsChecked == true &&
                !IsValidTimestampFormat(ExportTimestampFormatComboBox?.Text))
            {
                _dialogs.ShowWarning(LocalizationManager.T("Settings.TimestampInvalid"),
                    LocalizationManager.T("Settings.Bases.TimestampFormat"));
                return;
            }

            // Сохраняем версии платформы и дополнительные пути поиска.
            _viewModel.SetAdditionalPlatformSearchPaths(_additionalPlatformPaths);
            _viewModel.SetInstalledPlatformVersions(_installedPlatformVersions);

            // Дополнительные каталоги кеша 1С (issue #109): разбор текстового поля —
            // один путь в строке; пустые строки и дубликаты отбрасываются.
            _viewModel.SetAdditionalCacheRoots((AdditionalCacheRootsBox?.Text ?? string.Empty)
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries));

            // Режим «Разрядности по умолчанию» (Настройки → Платформы).
            _viewModel.ApplyDefaultArchitecture(DefaultArchComboBox.SelectedIndex switch
            {
                1 => "X86",
                2 => "Priority",
                _ => "X64"
            });

            // Режим функциональности (Этап 10 StartManager): «Пользователь»/«Специалист»/«Разработчик».
            if (FunctionalModeComboBox?.SelectedItem is ComboBoxItem fmItem &&
                fmItem.Tag is string fmCode &&
                !string.IsNullOrEmpty(fmCode))
            {
                _viewModel.FunctionalMode = fmCode;
            }

            // Уведомления о длительных операциях (issue #131): канал, группа Telegram,
            // порог и единица; сохранение — вместе с остальными настройками окна.
            var longOperationChannel = LongOperationChannelCombo?.SelectedItem is ComboBoxItem loChannel
                                       && loChannel.Tag is string loChannelCode
                ? loChannelCode
                : _viewModel.LongOperationNotificationsChannel;
            var longOperationUnit = LongOperationThresholdUnitCombo?.SelectedItem is ComboBoxItem loUnit
                                    && loUnit.Tag is string loUnitCode
                ? loUnitCode
                : _viewModel.LongOperationThresholdUnit;
            var longOperationThreshold = int.TryParse(LongOperationThresholdBox?.Text?.Trim(), out var loValue)
                ? loValue
                : _viewModel.LongOperationThresholdValue;
            _viewModel.ApplyLongOperationNotificationSettings(
                LongOperationNotificationsCheck?.IsChecked == true,
                longOperationChannel,
                LongOperationTelegramTargetBox?.Text,
                longOperationThreshold,
                longOperationUnit);

            // Сохраняем настройки синхронизации с файлом ibases.v8i.
            var s = _settings.Sync;
            var filePath = SyncFilePathTextBox.Text?.Trim() ?? string.Empty;
            var interval = SettingsViewModel.IbasesSyncSettings.ParseInterval(SyncIntervalTextBox.Text);
            var scheduleTime = SyncScheduleTimePicker.Text?.Trim() ?? string.Empty;
            _viewModel.ApplyIbasesSyncSettings(s.Mode, filePath, s.Trigger, interval, scheduleTime,
                IbasesBackupEnabledCheck.IsChecked ?? true,
                int.TryParse(IbasesBackupKeepCountBox.Text, out var keep) && keep > 0 ? keep : 5,
                IbasesSaveAfterEditCheck?.IsChecked ?? true);

            // Сохраняем настройки резервного копирования профиля.
            _viewModel.ApplyProfileBackupSettings(_profileDirBox.Text, _profileRestoreCheck.IsChecked == true);

            // Сохраняем настройки отображения списка баз.
            // Видимость колонок читается из тех же элементов списка, где задаётся
            // и порядок: флажок каждой строки и есть её видимость.
            bool VisibleOf(string key) => _columnOrderItems.FirstOrDefault(i => i.Key == key)?.Visible ?? true;

            _viewModel.ApplyDisplaySettings(
                ShowFavoritesButtonCheck.IsChecked ?? false,
                ShowPinnedButtonCheck.IsChecked ?? false,
                ShowTagsCheck.IsChecked ?? false,
                VisibleOf("Version"),
                VisibleOf("LaunchMode"),
                VisibleOf("ServerBase"),
                VisibleOf("LastLaunch"),
                GroupByGroupCheck.IsChecked ?? true,
                ShowFavoritesOnlyCheck.IsChecked ?? false,
                VisibleOf("Size"),
                VisibleOf("Modified"),
                VisibleOf("Configuration"),
                VisibleOf("ConfigurationVersion"),
                ShowEmptyGroupsCheck?.IsChecked ?? false,
                _columnOrderItems.Select(i => i.Key).ToList(),
                VisibleOf("Actions"),
                VisibleOf("LastBackup"),
                // «Действия только при наведении» (issue #128).
                ActionsHoverOnlyCheck?.IsChecked ?? false,
                // Линии сетки списка баз (issue #130).
                ShowHorizontalGridLinesCheck?.IsChecked ?? false,
                ShowVerticalGridLinesCheck?.IsChecked ?? false);
            _viewModel.ApplyShowBaseIcons(ShowBaseIconsCheck?.IsChecked ?? true);
            _viewModel.ApplyStickyGroupHeaders(StickyGroupHeadersCheck?.IsChecked ?? false);
            _viewModel.ApplyShowFavoriteSlotColumn(VisibleOf("FavoriteSlot"));
            _viewModel.ApplyConfigurationIconRules(_configIconRules);

            // «Дополнение заголовка программы» (issue #28).
            _viewModel.ApplyTitleSuffixSettings(
                TitleSuffixEnabledCheck?.IsChecked ?? false,
                TitleSuffixTemplateBox?.Text ?? string.Empty);

            _viewModel.ShowRightPanelDetails = ShowRightPanelDetailsCheck?.IsChecked ?? true;
            _viewModel.ShowSessionLaunchPanel = ShowSessionLaunchPanelCheck?.IsChecked ?? true;
            // «Системный заголовок окна» (issue #183): на Windows значение применяется
            // при следующем запуске (главное окно выбирает оформление до создания HWND),
            // а дочерние окна, открытые после сохранения, берут его сразу через хелпер.
            _viewModel.UseSystemTitleBar = SystemTitleBarCheck?.IsChecked == true;
            WindowChromeHelper.ConfigureSystemTitleBar(_viewModel.UseSystemTitleBar);
            _viewModel.ApplyStatusBarSettings(
                StatusShowConnectionPathCheck?.IsChecked ?? true,
                StatusShowArchitectureCheck?.IsChecked ?? true,
                StatusShowLaunchModeCheck?.IsChecked ?? true,
                StatusShowPortCheck?.IsChecked ?? true,
                StatusShowPlatformVersionCheck?.IsChecked ?? true,
                StatusShowClientTypeCheck?.IsChecked ?? false,
                StatusShowConnectionTypeCheck?.IsChecked ?? false,
                StatusShowUserCheck?.IsChecked ?? false,
                StatusShowIdCheck?.IsChecked ?? false);
            var hkEnterprise = ReadHotkeyBox(HotkeyEnterpriseBox);
            var hkConfigurator = ReadHotkeyBox(HotkeyConfiguratorBox);
            var hkFavorite = ReadHotkeyBox(HotkeyFavoriteBox);
            var hkEdit = ReadHotkeyBox(HotkeyEditBox);
            var hkDelete = ReadHotkeyBox(HotkeyDeleteBox);
            var hkClearCache = ReadHotkeyBox(HotkeyClearCacheBox);
            var hkAdd = ReadHotkeyBox(HotkeyAddBox);
            var hkPin = ReadHotkeyBox(HotkeyPinBox);
            var hkShowAll = ReadHotkeyBox(HotkeyShowAllBox);
            var hkShowFavorites = ReadHotkeyBox(HotkeyShowFavoritesBox);
            var hkShowRecent = ReadHotkeyBox(HotkeyShowRecentBox);
            var hkShowRunning = ReadHotkeyBox(HotkeyShowRunningBox);
            var hkClearSearch = ReadHotkeyBox(HotkeyClearSearchBox);
            var hkClearTags = ReadHotkeyBox(HotkeyClearTagsBox);
            var hkRightPanelDetails = ReadHotkeyBox(HotkeyRightPanelDetailsBox);
            var hkFindInList = ReadHotkeyBox(HotkeyFindInListBox);
            // Командная палитра (Ctrl+K).
            var hkCommandPalette = ReadHotkeyBox(HotkeyCommandPaletteBox);
            // Меню закладок (issue #356): настраиваемая горячая клавиша, по умолчанию Ctrl+B.
            var hkBookmarksMenu = ReadHotkeyBox(HotkeyBookmarksMenuBox);
            // Автообновление платформы 1С (функция 9, этап 0.3.9.214): Ctrl+F9.
            var hkPlatformUpdate = ReadHotkeyBox(HotkeyPlatformUpdateBox);
            var hkSwitchUser = ReadHotkeyBox(HotkeySwitchUserBox);
            // Глобальная горячая клавиша «показать главное окно» (issue #82).
            var hkShowWindow = ReadHotkeyBox(GlobalShowWindowHotkeyBox);
            var hkSessionLock = ReadHotkeyBox(HotkeySessionLockBox);
            var hkLockApp = ReadHotkeyBox(HotkeyLockAppBox);
            var hkCheckIntegrity = ReadHotkeyBox(HotkeyCheckIntegrityBox);
            var hkServerConsole = ReadHotkeyBox(HotkeyServerConsoleBox);
            var hkProcessInspector = ReadHotkeyBox(HotkeyProcessInspectorBox);
            var hkServices = ReadHotkeyBox(HotkeyServicesBox);
            // Меню служб (issue #11, пункт 6): настраиваемая горячая клавиша.
            var hkServicesMenu = ReadHotkeyBox(HotkeyServicesMenuBox);
            // «Собрать диагностику» (issue #99, v1.0.1.23): настраиваемая горячая клавиша.
            var hkCollectDiagnostics = ReadHotkeyBox(HotkeyCollectDiagnosticsBox);
            // Копия экрана по хоткею (функция №30, Этап 8).
            var hkScreenshot = ReadHotkeyBox(HotkeyScreenshotBox);
            // Масштаб строк списка (issue #303).
            var hkZoomIn = ReadHotkeyBox(HotkeyZoomInBox);
            var hkZoomOut = ReadHotkeyBox(HotkeyZoomOutBox);
            var hkZoomReset = ReadHotkeyBox(HotkeyZoomResetBox);

            // Проверка: одна клавиша — одно действие (пустые «Нет» не учитываются).
            var assigned = new (string Name, string Key)[]
            {
                (LocalizationManager.T("Main.Enterprise"), hkEnterprise),
                (LocalizationManager.T("Main.SectionConfigurator"), hkConfigurator),
                (LocalizationManager.T("Main.Favorites"), hkFavorite),
                (LocalizationManager.T("Main.EditShort"), hkEdit),
                (LocalizationManager.T("Common.Delete"), hkDelete),
                (LocalizationManager.T("Main.ClearCache"), hkClearCache),
                (LocalizationManager.T("Main.AddBase"), hkAdd),
                (LocalizationManager.T("Main.Pin"), hkPin),
                (LocalizationManager.T("Main.AllBasesTooltip"), hkShowAll),
                (LocalizationManager.T("Main.FavoritesTooltip"), hkShowFavorites),
                (LocalizationManager.T("Main.RecentTooltip"), hkShowRecent),
                (LocalizationManager.T("Main.RunningTooltip"), hkShowRunning),
                (LocalizationManager.T("Main.ClearSearch"), hkClearSearch),
                (LocalizationManager.T("Main.ClearTags"), hkClearTags),
                (LocalizationManager.T("Main.CollapseRightPanel"), hkRightPanelDetails),
                (LocalizationManager.T("Main.FindInList"), hkFindInList),
                (LocalizationManager.T("Settings.Hotkeys.CommandPalette"), hkCommandPalette),
                (LocalizationManager.T("Settings.Hotkeys.BookmarksMenu"), hkBookmarksMenu),
                (LocalizationManager.T("Settings.Hotkeys.PlatformUpdate"), hkPlatformUpdate),
                (LocalizationManager.T("Main.SwitchUser"), hkSwitchUser),
                (LocalizationManager.T("SessionLock.Title"), hkSessionLock),
                (LocalizationManager.T("AppLock.LockTitle"), hkLockApp),
                (LocalizationManager.T("Admin.CheckIntegrityTitle"), hkCheckIntegrity),
                (LocalizationManager.T("Admin.ServerConsoleTitle"), hkServerConsole),
                // Инспектор процессов 1С (issue #134, доработка ArtyoZ).
                (LocalizationManager.T("ProcessInspector.Title"), hkProcessInspector),
                (LocalizationManager.T("Services.MenuItem"), hkServices),
                (LocalizationManager.T("Settings.Hotkeys.ServicesMenu"), hkServicesMenu),
                // «Собрать диагностику» (issue #99, v1.0.1.23).
                (LocalizationManager.T("Settings.Hotkeys.CollectDiagnostics"), hkCollectDiagnostics),
                (LocalizationManager.T("Settings.Hotkeys.ShowWindow"), hkShowWindow),
                (LocalizationManager.T("Settings.Screenshot.Title"), hkScreenshot),
                (LocalizationManager.T("Settings.Hotkeys.ZoomIn"), hkZoomIn),
                (LocalizationManager.T("Settings.Hotkeys.ZoomOut"), hkZoomOut),
                (LocalizationManager.T("Settings.Hotkeys.ZoomReset"), hkZoomReset)
            };
            var duplicates = SettingsViewModel.FindDuplicateHotkeys(assigned).ToList();
            if (duplicates.Count > 0)
            {
                var msg = string.Join("\n", duplicates.Select(g =>
                    string.Format(LocalizationManager.T("Settings.Hotkeys.AssignedTo"), g.Key,
                        string.Join(", ", g.Select(x => x.Name)))));
                _dialogs.ShowWarning(
                    string.Format(LocalizationManager.T("Settings.Hotkeys.DuplicateMsg"), msg),
                    LocalizationManager.T("Settings.Hotkeys.DuplicateTitle"));
                return;
            }

            // Комбинации цифр с модификаторами заняты закладками баз (issue #32):
            // они регистрируются системно и не видны в списке полей — предупреждаем,
            // иначе клавиша «назначится», но не сработает.
            var reserved = ViewModels.BookmarkSlotHelper.FindReservedHotkeyConflicts(assigned);
            if (reserved.Count > 0)
            {
                var msg = string.Join("\n", reserved.Select(r =>
                    string.Format(LocalizationManager.T("Settings.Hotkeys.AssignedTo"), r.Key, r.Name)));
                _dialogs.ShowWarning(
                    string.Format(LocalizationManager.T("Settings.Hotkeys.ReservedConflictMsg"), msg),
                    LocalizationManager.T("Settings.Hotkeys.DuplicateTitle"));
                return;
            }

            // Имя COM-коннектора 1С по шаблону версии платформы (issue #175).
            _viewModel.ComConnectorNameTemplate = ComConnectorNameTemplateBox.Text?.Trim() ?? "";
            // Таймаут определения свойств конфигурации через COM (issue #174).
            if (ComDetectTimeoutMsBox != null
                && int.TryParse(ComDetectTimeoutMsBox.Text, out var detectTimeout))
                _viewModel.ComDetectTimeoutMs = detectTimeout;
            // Быстрая TCP-проверка порта кластера перед COM (функция 12, 0.3.9.233).
            if (AvailabilityTcpPrecheckCheckBox != null)
                _viewModel.AvailabilityTcpPrecheckEnabled = AvailabilityTcpPrecheckCheckBox.IsChecked == true;
            // Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96).
            if (MaintenanceFreeSpaceWarningGbBox != null
                && int.TryParse(MaintenanceFreeSpaceWarningGbBox.Text, out var freeSpaceWarningGb))
                _viewModel.MaintenanceFreeSpaceWarningGb = Math.Max(0, freeSpaceWarningGb);
            // Общий тип СУБД по умолчанию (issue #106, v1.0.1.73).
            if (DefaultDbmsCombo != null)
            {
                _viewModel.DefaultDbmsKind = DefaultDbmsCombo.SelectedIndex switch
                {
                    1 => Services.DbmsDefaults.PostgreSqlSetting,
                    2 => Services.DbmsDefaults.MsSqlSetting,
                    _ => string.Empty
                };
            }
            // Глубина истории запусков одной базы (issue #246).
            if (MaxLaunchHistoryDepthBox != null
                && int.TryParse(MaxLaunchHistoryDepthBox.Text, out var historyDepth))
                _viewModel.MaxLaunchHistoryPerBase = historyDepth;

            // Тема приложения следует за режимом ОС (issue #108): опция применяется
            // сразу — наблюдатель подписывается/отписывается в сеттере свойства.
            _viewModel.ThemeFollowsOs = ThemeFollowsOsCheck?.IsChecked == true;

            // Режим обновления (issue #116): порядок вариантов ComboBox совпадает
            // с порядком значений enum AppUpdateMode; сбой выбора трактуется как
            // «обновлять при запуске» (прошлое поведение по умолчанию).
            var updateMode = UpdateModeComboBox != null && UpdateModeComboBox.SelectedIndex >= 0
                ? (AppUpdateMode)UpdateModeComboBox.SelectedIndex
                : AppUpdateMode.InstallOnStartup;
            SaveUpdateVariantSetting();

            // Периодичность проверки обновлений (issue #116 v1.0.1.54): «значение +
            // единица» поля «Интервал» собираются в минуты (ComposeUpdateInterval);
            // пустое/некорректное значение — параметр не меняется (−1).
            int updateInterval = -1;
            if (UpdateIntervalValueBox != null
                && int.TryParse(UpdateIntervalValueBox.Text?.Trim(), out var intervalValue))
            {
                var intervalUnit = UpdateIntervalUnitCombo != null
                    && UpdateIntervalUnitCombo.SelectedIndex >= 0
                    && UpdateIntervalUnitCombo.SelectedIndex <= (int)Models.UpdateCheckIntervalUnit.Days
                    ? (Models.UpdateCheckIntervalUnit)UpdateIntervalUnitCombo.SelectedIndex
                    : Models.UpdateCheckIntervalUnit.Minutes;
                updateInterval = AppSettings.ComposeUpdateInterval(intervalValue, intervalUnit);
            }

            _viewModel.ApplyAppBehaviorSettings(
                AllowMultipleInstancesCheck.IsChecked ?? false,
                updateMode,
                ShowTagFilterPanelCheck.IsChecked ?? true,
                CloseToTrayCheck.IsChecked ?? false,
                ShowTrayIconCheck.IsChecked ?? true,
                ShowSystemNotificationsCheck.IsChecked ?? true,
                CatchUpMissedTasksCheck.IsChecked ?? true,
                hkEnterprise,
                hkConfigurator,
                hkFavorite,
                hkEdit,
                hkDelete,
                hkClearCache,
                hkAdd,
                hkPin,
                EscapeToTrayCheck.IsChecked ?? true,
                hkShowAll,
                hkShowFavorites,
                hkShowRecent,
                RememberWindowLayoutCheck.IsChecked ?? true,
                ReadAfterLaunchAction(),
                hotkeyClearSearch: hkClearSearch,
                hotkeyClearTags: hkClearTags,
                hotkeyRightPanelDetails: hkRightPanelDetails,
                hotkeyFindInList: hkFindInList,
                hotkeyCommandPalette: hkCommandPalette,
                hotkeySwitchUser: hkSwitchUser,
                hotkeySessionLock: hkSessionLock,
                hotkeyLockApp: hkLockApp,
                hotkeyCheckIntegrity: hkCheckIntegrity,
                hotkeyServerConsole: hkServerConsole,
                hotkeyProcessInspector: hkProcessInspector,
                hotkeyServices: hkServices,
                hotkeyServicesMenu: hkServicesMenu,
                hotkeyCollectDiagnostics: hkCollectDiagnostics,
                hotkeyZoomIn: hkZoomIn,
                hotkeyZoomOut: hkZoomOut,
                hotkeyZoomReset: hkZoomReset,
                hotkeyShowRunning: hkShowRunning,
                hotkeyBookmarksMenu: hkBookmarksMenu,
                updateCheckIntervalMinutes: updateInterval);

            // Глобальная горячая клавиша «показать главное окно» (issue #82): главное
            // окно перерегистрирует нативный хук по PropertyChanged — без перезапуска.
            _viewModel.GlobalShowWindowHotkey = hkShowWindow;

            // Автообновление платформы 1С (функция 9, этап 0.3.9.214).
            _viewModel.HotkeyPlatformUpdate = hkPlatformUpdate;
            // Копия экрана (функция №30, Этап 8): сочетание и каталог сохранения.
            _viewModel.ScreenshotHotkey = hkScreenshot;
            _viewModel.ScreenshotSaveDirectory = ScreenshotDirectoryBox?.Text?.Trim() ?? "";
            // Учётные данные ИТС (issue #333): выбранная запись справочника или «Основная».
            if (ItsAccountsCombo != null && ItsAccountsCombo.SelectedItem is ViewModels.ItsAccountSelectionItem selection)
                _viewModel.ItsAccountId = selection.Id ?? "";
            // Подтверждение выполнения пользовательских действий (функция 7, 0.3.9.197).
            _viewModel.ConfirmCustomActions = ConfirmCustomActionsCheck?.IsChecked ?? true;
            // Правка структуры меню «Утилиты» (issue #374).
            _viewModel.UtilitiesMenuEditingEnabled = UtilitiesMenuEditingCheck?.IsChecked ?? false;
            // Правка структуры меню трея (issue #62).
            _viewModel.TrayMenuEditingEnabled = TrayMenuEditingCheck?.IsChecked ?? false;
            // Правка структуры контекстного меню базы (issue #56).
            _viewModel.ContextMenuEditingEnabled = ContextMenuEditingCheck?.IsChecked ?? false;
            // Общая авторизация для всех ИБ (issue #57): раздельная по режимам запуска —
            // для «1С:Предприятия» и для «Конфигуратора» свои учётные данные. Собираем
            // из подблоков вкладки «Настройки» ДО вызова SaveSettings (он сохраняет
            // и статики лаунчера).
            _viewModel.CommonEnterpriseAuth = new InfobaseAuthSettings
            {
                AuthenticationMode = CommonEnterprisePromptRadio?.IsChecked == true
                    ? AuthenticationMode.Prompt
                    : CommonEnterpriseOsRadio?.IsChecked == true
                        ? AuthenticationMode.Windows
                        : AuthenticationMode.Credentials,
                User = CommonEnterpriseUserBox?.Text ?? string.Empty,
                Password = CommonEnterprisePasswordBox?.Password ?? string.Empty
            };
            _viewModel.CommonConfiguratorAuth = new InfobaseAuthSettings
            {
                AuthenticationMode = CommonConfiguratorPromptRadio?.IsChecked == true
                    ? AuthenticationMode.Prompt
                    : CommonConfiguratorOsRadio?.IsChecked == true
                        ? AuthenticationMode.Windows
                        : AuthenticationMode.Credentials,
                User = CommonConfiguratorUserBox?.Text ?? string.Empty,
                Password = CommonConfiguratorPasswordBox?.Password ?? string.Empty
            };
            _viewModel.SaveSettings();
            // Issue #146: галочка правки структуры меню «Утилиты» применена — главное
            // окно сразу перестраивает кнопки разделов и меню, без перезапуска.
            UtilitiesMenuEvents.RaiseLayoutChanged();

            var templatePaths = TemplatePathsList?.Items.Cast<string>().Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
                ?? new System.Collections.Generic.List<string>();
            _viewModel.SetTemplateCatalogPaths(templatePaths);

            // Добавление даты-времени к имени файла при выгрузке (JSON, .dt, .cf).
            _viewModel.ApplyExportFileNameSettings(AddTimestampToExportFileNameCheck?.IsChecked ?? true);

            // Шаблон (формат) отметки даты и времени для имени файла при выгрузке.
            _viewModel.ApplyExportTimestampFormat(ExportTimestampFormatComboBox?.Text ?? "yyyyMMdd_HHmmss");


            // Порядок горячих клавиш избранного.
            _viewModel.SetFavoriteHotkeyOrder(_favoriteHotkeyItems.Select(i => i.Key));

            // Предпросмотр темы фиксируется при «ОК» (issue #378): если пользователь
            // предпросмотрел тему, но не нажал «Применить», выбор всё равно сохраняется.
            if (_viewModel.HasThemePreview)
                _viewModel.CommitFullThemePreview();

            // Сохраняем все темы, изменённые во вкладке «Цветовое оформление»: каждая тема
            // хранит собственные настройки независимо (встроенные — в своём слоте базовой
            // темы, пользовательские — в своём JSON-файле).
            _settings.PersistEditedSchemes();
            ThemeDebug($"Settings OK: applying '{_settings.CurrentColorScheme.Name}' (colors light={_settings.CurrentColorScheme.LightColors.Count}, dark={_settings.CurrentColorScheme.DarkColors.Count})");
            _viewModel.ApplyColorScheme(_settings.CurrentColorScheme);

            // Сохраняем настройки шрифта интерфейса (общий и отдельных областей).
            ReadFontSelection();
            _viewModel.SaveElementFonts(_settings.ElementFonts);

            // Применяем выбранный язык интерфейса только при сохранении (issue #206):
            // «Отмена» не должна менять язык и перезаписывать settings.json.
            if (!string.IsNullOrEmpty(_pendingLanguageCode) &&
                !string.Equals(_pendingLanguageCode, LocalizationManager.Instance.CurrentLanguage,
                    System.StringComparison.OrdinalIgnoreCase))
            {
                _viewModel.ApplyLanguage(_pendingLanguageCode);
                // Перестраиваем список тем: отображаемые подписи встроенных тем
                // локализованы и должны обновиться при смене языка. Сохранённое имя
                // (канонический ключ «Светлая»/«Тёмная») не меняется.
                RefreshSchemeComboBox();
            }

            // Сохраняем настройки вкладки «Логирование» в trace.json (issue #80):
            // общий выключатель «CM_ON» и галочки направлений/диагностики.
            // Значения применяются сразу — конфиг перечитывается без перезапуска.
            SaveLoggingSettings();

            DialogResult = true;
        }

        private void OnCancel_Click(object sender, RoutedEventArgs e)
        {
            // Отмена возвращает прежнюю тему без сохранения (issue #378).
            _viewModel.RevertFullThemePreview();
            // Issue #145: слайдеры долей цвета применяются сразу, поэтому «Отмена»
            // возвращает исходные значения (в settings.json они не попали).
            _viewModel.GroupColorTintPercent = _originalGroupColorTintPercent;
            _viewModel.GroupColorHoverTintPercent = _originalGroupColorHoverTintPercent;
            DialogResult = false;
        }

        /// <summary>
        /// «Синхронизация настроек…» (п.9, 1.0.0.91): открывает окно двусторонней
        /// синхронизации своих настроек между компьютерами (WebDAV / сетевая папка).
        /// </summary>
        private void OnSettingsSync_Click(object sender, RoutedEventArgs e)
        {
            var syncWindow = new SettingsSyncWindow { Owner = this };
            syncWindow.ShowDialog();
        }

        /// <summary>Заполняет комбобокс «Действие по двойному щелчку» глобальной настройкой (функция №28 StartManager).</summary>
        private void InitGlobalDoubleClickCombo()
        {
            if (DoubleClickActionGlobalCombo is null || _viewModel is null) return;
            DoubleClickActionGlobalCombo.ItemsSource = new[]
            {
                LocalizationManager.T("Connection.DefaultLaunchEnterprise"),
                LocalizationManager.T("Connection.DefaultLaunchConfigurator"),
                LocalizationManager.T("Connection.DblClickNone"),
                // Issue #120 (v1.0.1.55): действие «Активировать окно» — переход к
                // открытому окну Предприятия/Конфигуратора (7OH, обсуждение issue).
                LocalizationManager.T("Connection.DblClickActivate")
            };
            DoubleClickActionGlobalCombo.SelectedIndex = _viewModel.DefaultDoubleClickAction switch
            {
                Workspace1C.Models.DoubleClickAction.Configurator => 1,
                Workspace1C.Models.DoubleClickAction.None => 2,
                Workspace1C.Models.DoubleClickAction.ActivateWindow => 3,
                _ => 0
            };
        }

        /// <summary>Обработчик смены глобального «действия по двойному щелчку» (функция №28).</summary>
        private void OnDoubleClickActionGlobal_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_viewModel is null || sender is not ComboBox combo)
                return;
            _viewModel.SetDefaultDoubleClickAction(combo.SelectedIndex switch
            {
                1 => Workspace1C.Models.DoubleClickAction.Configurator,
                2 => Workspace1C.Models.DoubleClickAction.None,
                3 => Workspace1C.Models.DoubleClickAction.ActivateWindow,
                _ => Workspace1C.Models.DoubleClickAction.Enterprise
            });
        }

        /// <summary>Элемент списка тем.</summary>
        private sealed class SchemeComboItem
        {
            public string Name { get; set; } = string.Empty;
            public string? DisplayName { get; set; }
            public bool IsBuiltIn { get; set; }
            public override string ToString() => string.IsNullOrEmpty(DisplayName) ? Name : DisplayName;
        }

        /// <summary>Элемент редактора цветов: подпись, ключ, HEX и кисть-образец.</summary>
        private sealed class ColorItem : INotifyPropertyChanged
        {
            public string Key { get; set; } = string.Empty;
            public string Label { get; set; } = string.Empty;

            private string _hex = "#000000";
            public string Hex
            {
                get => _hex;
                set
                {
                    _hex = value;
                    OnPropertyChanged(nameof(Hex));
                    ColorBrush = ParseBrush(value);
                    OnPropertyChanged(nameof(ColorBrush));
                }
            }

            private SolidColorBrush _colorBrush = new(Colors.Black);
            public SolidColorBrush ColorBrush
            {
                get => _colorBrush;
                private set { _colorBrush = value; OnPropertyChanged(nameof(ColorBrush)); }
            }

            // Кисть HEX-текста: контрастный цвет по фону редактируемой палитры
            // (issue #26) — в тёмной теме светлый текст, в светлой — тёмный.
            private SolidColorBrush _hexForeground = new(Colors.Black);
            public SolidColorBrush HexForeground
            {
                get => _hexForeground;
                set { _hexForeground = value; OnPropertyChanged(nameof(HexForeground)); }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
            private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

            private static SolidColorBrush ParseBrush(string hex)
            {
                try
                {
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                }
                catch
                {
                    return new SolidColorBrush(Colors.Transparent);
                }
            }
        }

        /// <summary>Элемент списка колонок: хранит ключ, имя и флаг видимости.
        /// Один элемент объединяет порядок и видимость колонки — оба редактируются
        /// в одном списке на вкладке «Отображение».</summary>
        private sealed class ColumnOrderItem
        {
            public string Key { get; init; } = string.Empty;
            public string Display { get; init; } = string.Empty;
            public bool Visible { get; set; } = true;
            public MaterialDesignThemes.Wpf.PackIconKind IconKind { get; init; }

            public override string ToString() => Display;
        }

        /// <summary>Элемент списка областей интерфейса для выбора шрифта.</summary>
        private sealed class ElementScopeItem
        {
            public string Key { get; }
            public ElementScopeItem(string key) { Key = key; }
            public override string ToString() => Themes.ThemeManager.FontScopeDisplayName(Key);
        }

        /// <summary>Доступные начертания шрифта. Технические Weight/Style не локализуются.</summary>
        private static readonly FontFaceItem[] FontFaces =
        {
            new() { Key = "Settings.Font.StyleNormal", Weight = "Normal", Style = "Normal" },
            new() { Key = "Settings.Font.StyleBold", Weight = "Bold", Style = "Normal" },
            new() { Key = "Settings.Font.StyleItalic", Weight = "Normal", Style = "Italic" },
            new() { Key = "Settings.Font.StyleBoldItalic", Weight = "Bold", Style = "Italic" }
        };

        /// <summary>
        /// Компаратор для сортировки версий по убыванию.
        /// Учитывает суффикс разрядности «(32)» / «(64)»: в пределах одной версии
        /// 64-битный вариант считается более новым.
        /// </summary>
        private sealed class VersionComparer : IComparer<string>
        {
            public int Compare(string? x, string? y)
            {
                if (x == y) return 0;
                if (x is null) return -1;
                if (y is null) return 1;

                var result = CompareCore(x, y);
                if (result != 0)
                    return result;

                // Версии совпадают — сравниваем разрядность (64 > 32).
                return GetArch(x).CompareTo(GetArch(y));
            }

            private static int CompareCore(string x, string y)
            {
                PlatformVersionService.ParseVariant(x, out var xv, out _);
                PlatformVersionService.ParseVariant(y, out var yv, out _);

                var xParts = xv.Split('.').Select(int.Parse).ToArray();
                var yParts = yv.Split('.').Select(int.Parse).ToArray();

                var length = Math.Max(xParts.Length, yParts.Length);
                for (var i = 0; i < length; i++)
                {
                    var xVal = i < xParts.Length ? xParts[i] : 0;
                    var yVal = i < yParts.Length ? yParts[i] : 0;
                    if (xVal != yVal)
                        return xVal.CompareTo(yVal);
                }

                return 0;
            }

            private static int GetArch(string variant)
            {
                PlatformVersionService.ParseVariant(variant, out _, out var architecture);
                return architecture == "64" ? 1 : 0;
            }
        }

        /// <summary>
        /// Preview-обработчик ESC в окне настроек (issue #270): первый ESC закрывает открытые
        /// всплывающие подсказки, а не всё окно целиком. Если подсказка была закрыта — событие
        /// помечается обработанным, и на этом же ESC кнопка «Отмена» (IsCancel) окно не закроет;
        /// повторный ESC уже закрывает окно как обычно. Инвариант «сначала подсказка, потом окно»
        /// тот же, что у главного окна (issue #261).
        /// </summary>
        private void OnSettingsPreviewKeyDown(object sender, KeyEventArgs e)
        {
            // issue #207: сначала очистка поиска (фокус в поле + непустой текст) —
            // окно на этом Esc не закрывается; см. TryClearSettingsSearchOnEscape.
            if (TryClearSettingsSearchOnEscape(e))
                return;

            if (e.Key == Key.Escape &&
                Keyboard.Modifiers == ModifierKeys.None &&
                ToolTipCloser.CloseAll(suppressReopen: true))
            {
                e.Handled = true;
            }
        }

        // ---- Учётные данные ИТС (issue #333): выбор записи справочника its_accounts.json ----

        /// <summary>Перестраивает ComboBox выбора учётной записи ИТС (виртуальный пункт
        /// «Основная» — только если в справочнике нет реальной записи с таким именем).</summary>
        private void ReloadItsAccountsCombo()
        {
            if (ItsAccountsCombo is null)
                return;

            var items = ItsAccountSelectionBuilder.Build(
                AppServices.GetRequiredService<IItsAccountsStore>());
            ItsAccountsCombo.ItemsSource = items;
            var index = ItsAccountSelectionBuilder.IndexOf(items, _viewModel.ItsAccountId);
            ItsAccountsCombo.SelectedIndex = Math.Max(0, Math.Min(index, items.Count - 1));
        }

        /// <summary>Открывает окно справочника учётных записей ИТС; после закрытия обновляет список.</summary>
        private void OnItsAccountsManageClick(object sender, RoutedEventArgs e)
        {
            var win = new ItsAccountsWindow { Owner = this };
            win.ShowDialog();
            _viewModel.RefreshItsAccounts();
            ReloadItsAccountsCombo();
        }

        // ---- Доли цвета строки-папки (issue #145) ----

        /// <summary>
        /// Заполняет слайдеры «Доля цвета папки» и «Доля цвета папки при наведении»
        /// текущими значениями главной модели. Значения по умолчанию — 30/45 %;
        /// изменение применяется сразу, без перезапуска.
        /// </summary>
        private void InitializeGroupColorTintUi()
        {
            if (GroupColorTintSlider is null || GroupColorHoverTintSlider is null)
                return;

            _originalGroupColorTintPercent = _viewModel.GroupColorTintPercent;
            _originalGroupColorHoverTintPercent = _viewModel.GroupColorHoverTintPercent;
            _suppressGroupTintEvent = true;
            GroupColorTintSlider.Value = _originalGroupColorTintPercent;
            GroupColorHoverTintSlider.Value = _originalGroupColorHoverTintPercent;
            _suppressGroupTintEvent = false;
            UpdateGroupColorTintLabels();
        }

        /// <summary>Слайдер «Доля цвета папки»: применяет значение сразу.</summary>
        private void OnGroupColorTintChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressGroupTintEvent)
                return;
            _viewModel.GroupColorTintPercent = (int)Math.Round(e.NewValue);
            UpdateGroupColorTintLabels();
        }

        /// <summary>Слайдер «Доля цвета папки при наведении»: применяет значение сразу.</summary>
        private void OnGroupColorHoverTintChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressGroupTintEvent)
                return;
            _viewModel.GroupColorHoverTintPercent = (int)Math.Round(e.NewValue);
            UpdateGroupColorTintLabels();
        }

        /// <summary>Обновляет подписи-проценты рядом со слайдерами долей цвета.</summary>
        private void UpdateGroupColorTintLabels()
        {
            var format = LocalizationManager.T("Settings.GroupColorTintPercentFormat");
            if (GroupColorTintValueText is not null)
                GroupColorTintValueText.Text = string.Format(format, _viewModel.GroupColorTintPercent);
            if (GroupColorHoverTintValueText is not null)
                GroupColorHoverTintValueText.Text = string.Format(format, _viewModel.GroupColorHoverTintPercent);
        }

        // ---- Соответствие конфигураций и значков (issue #231) ----

        private readonly List<ConfigurationIconRule> _configIconRules = new();

        private sealed record ConfigIconComboItem(string Key, string Label)
        {
            public override string ToString() => Label;
        }

        private void InitializeConfigIconRulesUi()
        {
            _configIconRules.Clear();
            foreach (var r in _viewModel.ConfigurationIconRules)
                _configIconRules.Add(new ConfigurationIconRule { Pattern = r.Pattern, Icon = r.Icon, Color = r.Color });

            if (ConfigRulePatternCombo is not null)
            {
                ConfigRulePatternCombo.Items.Clear();
                foreach (var cfg in _viewModel.GetKnownConfigurationNames())
                    ConfigRulePatternCombo.Items.Add(cfg);
            }

            if (ConfigRuleIconCombo is not null)
            {
                ConfigRuleIconCombo.Items.Clear();
                foreach (var opt in CardIconResolver.Catalog)
                    ConfigRuleIconCombo.Items.Add(new ConfigIconComboItem(opt.Key, LocalizationManager.T(opt.LabelKey)));
                if (ConfigRuleIconCombo.Items.Count > 0)
                    ConfigRuleIconCombo.SelectedIndex = 0;
            }

            if (ConfigRuleColorCombo is not null)
            {
                ConfigRuleColorCombo.Items.Clear();
                foreach (var col in CardIconResolver.ColorPresets)
                    ConfigRuleColorCombo.Items.Add(new ConfigIconComboItem(col.Hex, LocalizationManager.T(col.LabelKey)));
                if (ConfigRuleColorCombo.Items.Count > 0)
                    ConfigRuleColorCombo.SelectedIndex = 0;
            }

            RenderConfigIconRulesList();
        }

        private void AddConfigIconRuleButton_Click(object sender, RoutedEventArgs e)
        {
            var pattern = (ConfigRulePatternCombo?.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(pattern))
                return;

            var iconKey = (ConfigRuleIconCombo?.SelectedItem as ConfigIconComboItem)?.Key ?? "accounting";
            var colorHex = (ConfigRuleColorCombo?.SelectedItem as ConfigIconComboItem)?.Key ?? string.Empty;

            var existing = _configIconRules.FindIndex(r => string.Equals(r.Pattern, pattern, StringComparison.OrdinalIgnoreCase));
            var rule = new ConfigurationIconRule { Pattern = pattern, Icon = iconKey, Color = colorHex };
            if (existing >= 0)
                _configIconRules[existing] = rule;
            else
                _configIconRules.Add(rule);

            if (ConfigRulePatternCombo is not null)
                ConfigRulePatternCombo.Text = string.Empty;

            RenderConfigIconRulesList();
        }

        private void RenderConfigIconRulesList()
        {
            if (ConfigIconRulesListPanel is null)
                return;

            ConfigIconRulesListPanel.Children.Clear();
            if (_configIconRules.Count == 0)
            {
                ConfigIconRulesListPanel.Children.Add(new TextBlock
                {
                    Text = LocalizationManager.T("Settings.ConfigIconRules.Empty"),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                }.ApplyDynamicForeground("TextSecondaryBrush"));
                return;
            }

            var isDark = Workspace1C.Themes.ThemeManager.CurrentFullTheme.IsDark;
            for (var i = 0; i < _configIconRules.Count; i++)
            {
                var idx = i;
                var rule = _configIconRules[i];
                var desc = CardIconResolver.FindByKey(rule.Icon) ?? CardIconResolver.Catalog[0].Descriptor;
                if (!string.IsNullOrWhiteSpace(rule.Color))
                    desc = CardIconResolver.ApplyCustomColor(desc, rule.Color);

                var bgHex = isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex;
                var fgHex = isDark ? desc.DarkForegroundHex : desc.LightForegroundHex;

                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var badge = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(5),
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = (Brush)new BrushConverter().ConvertFromString(bgHex)!,
                    Child = new Viewbox
                    {
                        Width = 14,
                        Height = 14,
                        Child = new System.Windows.Shapes.Path
                        {
                            Data = Geometry.Parse(desc.SvgPathData),
                            Fill = (Brush)new BrushConverter().ConvertFromString(fgHex)!
                        }
                    }
                };
                Grid.SetColumn(badge, 0);

                var patternText = new TextBlock
                {
                    Text = rule.Pattern,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }.ApplyDynamicForeground("TextPrimaryBrush");
                Grid.SetColumn(patternText, 1);

                var iconOpt = CardIconResolver.Catalog.FirstOrDefault(o => string.Equals(o.Key, rule.Icon, StringComparison.OrdinalIgnoreCase));
                var iconLabel = iconOpt is not null ? LocalizationManager.T(iconOpt.LabelKey) : rule.Icon;
                var metaText = new TextBlock
                {
                    Text = iconLabel,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11.5,
                    Margin = new Thickness(8, 0, 8, 0)
                }.ApplyDynamicForeground("TextSecondaryBrush");
                Grid.SetColumn(metaText, 2);

                var removeBtn = new Button
                {
                    Content = "×",
                    Width = 22,
                    Height = 22,
                    Padding = new Thickness(0),
                    ToolTip = LocalizationManager.T("Settings.ConfigIconRules.RemoveTooltip")
                };
                removeBtn.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryButton");
                removeBtn.Click += (_, _) =>
                {
                    if (idx >= 0 && idx < _configIconRules.Count)
                    {
                        _configIconRules.RemoveAt(idx);
                        RenderConfigIconRulesList();
                    }
                };
                Grid.SetColumn(removeBtn, 3);

                row.Children.Add(badge);
                row.Children.Add(patternText);
                row.Children.Add(metaText);
                row.Children.Add(removeBtn);
                ConfigIconRulesListPanel.Children.Add(row);
            }
        }

        private void InitializeUpdateVariantUi()
        {
            if (UpdateVariantComboBox is null)
                return;

            var saved = AppServices.TryGetService<IInfobaseRepository>()?.LoadSettings()?.PreferredUpdateVariant ?? "Auto";
            var idx = 0;
            for (int i = 0; i < UpdateVariantComboBox.Items.Count; i++)
            {
                if (UpdateVariantComboBox.Items[i] is ComboBoxItem item
                    && string.Equals(item.Tag as string, saved, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            UpdateVariantComboBox.SelectedIndex = idx;

            if (UpdateVariantStatusText is not null)
            {
                var dotNet = DotNetRuntimeDetector.Check();
                var currentBuild = LocalizationManager.T(
                    GitHubReleaseService.IsFrameworkDependentBuild
                        ? "Settings.UpdateVariant.CurrentLite"
                        : "Settings.UpdateVariant.CurrentFull");
                var dotNetInfo = dotNet.IsInstalled
                    ? string.Format(LocalizationManager.T("Settings.UpdateVariant.DotNetFound"), dotNet.DetectedVersion)
                    : LocalizationManager.T("Settings.UpdateVariant.DotNetMissing");
                UpdateVariantStatusText.Text = $"{currentBuild} • {dotNetInfo}";
                UpdateVariantStatusText.SetResourceReference(
                    TextBlock.ForegroundProperty,
                    dotNet.IsInstalled ? "SuccessBrush" : "WarningBrush");
            }
        }

        private void SaveUpdateVariantSetting()
        {
            if (UpdateVariantComboBox is null)
                return;
            try
            {
                var selected = (UpdateVariantComboBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "Auto";
                var repo = AppServices.TryGetService<IInfobaseRepository>();
                if (repo is null)
                    return;
                var st = repo.LoadSettings();
                st.PreferredUpdateVariant = selected;
                repo.SaveSettings(st);
            }
            catch { }
        }

    }

    internal static class SettingsTextBlockExtensions
    {
        public static TextBlock ApplyDynamicForeground(this TextBlock tb, string resourceKey)
        {
            tb.SetResourceReference(TextBlock.ForegroundProperty, resourceKey);
            return tb;
        }
    }
}
#endif