#if LINUX
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia;
using Avalonia.Reactive;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Services.Licensing;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Диалог настроек приложения (Avalonia/Linux). Восемь вкладок: «Настройки»,
    /// «Платформы», «Отображение», «Цветовое оформление», «Базы», «Резервное
    /// копирование», «Клавиши», «О программе». Блок ibases.v8i вложен во вкладку
    /// «Базы», тогда как в версии для Windows это отдельная вкладка.
    /// </summary>
    public partial class SettingsWindow : ModalWindowBase
    {
        private readonly MainViewModel _viewModel;

        /// <summary>Чекбокс «Правка структуры меню „Утилиты“» (issue #374): читается в «Сохранить».</summary>
        private ToggleButton? _utilitiesMenuEditingCheck;

        /// <summary>Чекбокс «Правка структуры меню трея» (issue #62): читается в «Сохранить».</summary>
        private ToggleButton? _trayMenuEditingCheck;

        // Issue #145: исходные доли цвета строки-папки на момент открытия окна.
        // Слайдеры применяют значения сразу, а «Отмена» возвращает исходные.
        private int _originalGroupColorTintPercent = Models.ColorScheme.DefaultGroupRowTintPercent;
        private int _originalGroupColorHoverTintPercent = Models.ColorScheme.DefaultGroupRowHoverTintPercent;

        /// <summary>Чекбокс «Правка структуры контекстного меню» (issue #56): читается в «Сохранить».</summary>
        private ToggleButton? _contextMenuEditingCheck;

        /// <summary>Пара «подпись режима функциональности — канонический код» для списка выбора (issue #263).</summary>
        private sealed class FunctionalModeOption
        {
            public FunctionalModeOption(string label, string code)
            {
                Label = label;
                Code = code;
            }

            public string Label { get; }
            public string Code { get; }
        }

        /// <summary>Главный контрол вкладок окна (полоса слева).</summary>
        private TabControl? _settingsTabs;

        /// <summary>Вкладка «Отображение» внутри главного контрола вкладок.</summary>
        private TabItem? _displayTab;

        /// <summary>Вкладка «Меню „Утилиты“» внутри главного контрола вкладок (issue #374).</summary>
        private TabItem? _utilitiesMenuTab;

        /// <summary>Контрол вложенных вкладок раздела «Отображение» (Значки/Колонки/…).</summary>
        private TabControl? _displaySubTabs;

        // ---- Поиск по настройкам (issue #201) ----
        // Ссылки на верхние вкладки и контролы под-вкладок: по ним навигация из
        // результатов поиска переключает нужный раздел (логика — в
        // SettingsSearchIndex/SettingsSearchFilter).
        private TabItem? _tabGeneral;
        private TabItem? _tabDisplay;
        private TabItem? _tabThemes;
        private TabItem? _tabAppearance;
        private TabItem? _tabHotkeys;
        private TabItem? _tabUtilitiesMenu;
        private TabItem? _tabPlatforms;
        private TabItem? _tabIbases;
        private TabItem? _tabBases;
        private TabItem? _tabLogging;
        private TabItem? _tabAbout;
        private TabControl? _generalSubTabs;
        private TabControl? _basesSubTabs;
        // Вложенные под-вкладки «Поведение и язык» (issue #201): «Поведение приложения» / «Запуск и трей».
        private TabControl? _behaviorSubTabs;

        // ---- Блок «Лицензия» вкладки «О программе» (пункт 3 плана ПРО) ----
        // Ссылки на контролы сохраняются в полях: RefreshAboutLicenseUi меняет
        // текст и видимость без пересборки окна (в том числе после смены языка).
        private TextBlock? _aboutLicenseProMark;
        private TextBlock? _aboutLicenseEditionText;
        private TextBlock? _aboutLicenseOwnerText;
        private TextBlock? _aboutLicenseKeyInfoText;
        private TextBlock? _aboutLicenseMachineCodeLabel;
        private TextBlock? _aboutLicenseMachineCodeText;
        private TextBlock? _aboutLicenseStatusText;
        private TextBlock? _aboutLicenseCommunityText;
        private Button? _aboutBuyProButton;

        /// <summary>
        /// Переключает окно настроек сразу на подвкладку «Колонки» (issue #173).
        /// Используется из контекстного меню заголовка колонки списка баз.
        /// </summary>
        public void SelectColumnsTab()
        {
            if (_settingsTabs is not null && _displayTab is not null)
                _settingsTabs.SelectedItem = _displayTab;
            if (_displaySubTabs is not null)
                _displaySubTabs.SelectedIndex = 1;
        }

        /// <summary>
        /// Переключает окно настроек сразу на вкладку «Меню „Утилиты“» (issue #374).
        /// Используется из контекстного меню кнопки «Утилиты» главного окна.
        /// </summary>
        public void SelectUtilitiesMenuTab()
        {
            if (_settingsTabs is not null && _utilitiesMenuTab is not null)
                _settingsTabs.SelectedItem = _utilitiesMenuTab;
        }

        /// <summary>
        /// Создаёт диалог настроек приложения.
        /// </summary>
        /// <param name="viewModel">Главная модель представления приложения.</param>
        public SettingsWindow(MainViewModel viewModel)
        {
            Title = LocalizationManager.T("Settings.Title");
            // Семь вкладок с длинными подписями в одну строку не помещаются
            // ни в какую разумную ширину, поэтому полоса вкладок слева.
            // Размеры и кегль окна из разметки (SettingsWindow.xaml:14-21).
            // Issue #119 (T3): целевой стартовый размер из таблицы 1.4 (паритет с WPF);
            // MinWidth/MinHeight не меняются — их держит страховка Issue55AdaptiveLayout.
            Width = 1000;
            Height = 720;
            MinWidth = 960;
            MinHeight = 720;
            FontSize = 13;

            // issue #71 (комментарий 7OH «Я всё ещё могу сжать настройки почти до нуля»):
            // гарантированный зажим размера окна к MinWidth/MinHeight при ЛЮБОМ способе
            // изменения (ресайз мышью, растяжение оконным менеджером Linux) — не только
            // при открытии. Подписка на ClientSize; повторные события после установки
            // Width/Height уже удовлетворяют условию и не вызывают цикл.
            this.GetObservable(ClientSizeProperty).Subscribe(new SettingsObserver<Size>(size =>
            {
                if (MinWidth > 0 && size.Width < MinWidth)
                    Width = MinWidth;
                if (MinHeight > 0 && size.Height < MinHeight)
                    Height = MinHeight;
            }));

            _viewModel = viewModel;
            // Issue #198: до построения окна сверяем настройку автозапуска с фактическим
            // состоянием системы (файл автозапуска мог быть изменён вне приложения).
            _viewModel.SyncAutoStartState();
            // issue #71 (последний комментарий RizvanShikhammatov «нельзя ли запоминать
            // размеры этого окна?»): восстановление сохранённых размеров окна (до показа,
            // чтобы не «мигало») и сохранение фактических размеров при закрытии. Размер
            // зажимается к MinWidth/MinHeight; 0 в настройках — стартовый размер ниже.
            RestoreSavedWindowSize();
            Closed += (_, _) => SaveWindowSize();
            // Без контекста привязки переключателей клиента и разрядности
            // не находили свойств и всегда стояли пустыми.
            DataContext = viewModel;
            Content = BuildRoot();
            // Блок «Лицензия» уже построен вместе с вкладкой «О программе»:
            // заполняем его сводкой и подписываемся на смену редакции.
            // Отписка от статического события — при закрытии окна.
            InitializeAboutLicense();
            // Кнопки окно строит само, поэтому подписку на смену языка
            // базовый класс не включает: включаем явно.
            EnsureLanguageSubscription();
        }

        // ---- Запоминание размеров окна «Настройки» (issue #71) ----

        /// <summary>
        /// Восстанавливает сохранённые размеры окна (issue #71): 0 в настройках —
        /// «не задано», остаётся стартовый размер (1100×760); иначе размер зажимается
        /// к MinWidth/MinHeight. Источник — кэш <see cref="MainViewModel.Settings"/>.
        /// </summary>
        private void RestoreSavedWindowSize()
        {
            var settings = _viewModel.Settings;
            var width = WindowSizeStore.ApplyMin(settings.SettingsWindowWidth, MinWidth);
            var height = WindowSizeStore.ApplyMin(settings.SettingsWindowHeight, MinHeight);
            if (width > 0) Width = width;
            if (height > 0) Height = height;
        }

        /// <summary>
        /// Сохраняет фактические размеры окна при закрытии (issue #71): только в обычном
        /// состоянии окна и не ниже минимумов. Размеры пишутся в кэш
        /// <see cref="MainViewModel.Settings"/> и персистятся общим механизмом
        /// <see cref="MainViewModel.PersistSettings"/> — единый путь сохранения
        /// (риск «размер перезапишется при следующем сохранении» исключён).
        /// </summary>
        private void SaveWindowSize()
        {
            if (WindowState != Avalonia.Controls.WindowState.Normal)
                return;
            if (!(Bounds.Width >= MinWidth && Bounds.Height >= MinHeight))
                return;
            WindowSizeStore.SaveSize(_viewModel.Settings, WindowSizeStore.StoredWindowKind.Settings,
                Bounds.Width, Bounds.Height);
            _viewModel.PersistSettings();
        }

        /// <summary>Наблюдатель за значением свойства контрола.</summary>
        private sealed class SettingsObserver<T> : IObserver<T>
        {
            private readonly Action<T> _apply;
            public SettingsObserver(Action<T> apply) => _apply = apply;
            public void OnCompleted() { }
            public void OnError(Exception error) { }
            public void OnNext(T value) => _apply(value);
        }

        /// <summary>Форматы метки времени в имени файла выгрузки, как в версии для Windows.</summary>
        private static readonly string[] TimestampFormats =
        {
            "yyyyMMdd_HHmmss",
            "yyyy-MM-dd_HH-mm-ss",
            "yyyy-MM-dd_HHmmss",
            "dd.MM.yyyy HH-mm-ss",
            "yyyyMMdd",
            "HHmmss"
        };

        /// <summary>
        /// Пересобирает окно при смене языка: подписи вкладок, флажков и кнопок
        /// создаются в коде через LocalizationManager.T, поэтому сами по себе
        /// они не переключаются. Базовая реализация обновляет только ОК и
        /// Отмену, а язык здесь применяется сразу при выборе в списке, и без
        /// пересборки окно оставалось наполовину на прежнем языке.
        /// Введённые, но не сохранённые значения при этом читаются заново
        /// из настроек: сменить язык посреди правки означает начать её заново.
        /// </summary>
        protected override void OnLanguageChanged(object? sender, EventArgs e)
        {
            base.OnLanguageChanged(sender, e);

            // Пересборка создаёт новые контролы блока лицензии: после неё
            // заполняем их заново, иначе блок остался бы пустым.
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            {
                Content = BuildRoot();
                RefreshAboutLicenseUi();
            }
            else
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    Content = BuildRoot();
                    RefreshAboutLicenseUi();
                });
            }
        }

        private Control BuildRoot()
        {
            var grid = new Grid { Margin = new Thickness(16) };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            // Поиск по настройкам (issue #201): навигатор «поверх» существующей
            // раскладки вкладок — поле ввода и всплывающий список совпадений.
            var settingsSearchBar = BuildSettingsSearchBar();
            Grid.SetRow(settingsSearchBar, 0);
            grid.Children.Add(settingsSearchBar);

            // Вид колонки вкладок задаёт тема из словаря; TabStripPlacement её
            // шаблон не читает, но свойство ставится, чтобы состояние контрола
            // отвечало фактическому расположению полосы, как в разметке.
            var tabs = new TabControl { TabStripPlacement = Dock.Left };
            tabs.Styled(ControlThemes.SettingsTabControl);
            _settingsTabs = tabs;

            // ===== Настройки =====
            // Общего зазора у панели нет: в Avalonia он складывается с полями
            // соседей, а поля взяты из разметки поштучно (SettingsWindow.xaml:1106
            // и далее), поэтому иначе каждый промежуток вырос бы на 6.
            // issue #95: содержимое вкладки «Настройки» разложено на четыре
            // под-вкладки («Поведение и язык», «Функциональность», «COM-Коннектор»,
            // «Общая авторизация») — по одной панели на каждую под-вкладку.
            // issue #198 п.4: «Поведение и язык» разбито на две под-вкладки ниже «Языка»,
            // чтобы содержимое помещалось без вертикального скролла. settingsBehaviorHost —
            // внешний контейнер под-вкладки (язык + вложенные вкладки), settingsBehavior —
            // содержимое первой вкладки «Поведение приложения», settingsStartup — второй
            // вкладки «Запуск и трей».
            var settingsBehaviorHost = new StackPanel();
            var settingsBehavior = new StackPanel();
            var settingsStartup = new StackPanel();
            var settingsFunctionality = new StackPanel();
            var settingsCom = new StackPanel();
            var settingsCommonAuth = new StackPanel();

            // Тема оформления. Редактируемая схема и колбэк обновления редактора объявляются
            // здесь, чтобы выбор полноценной темы (Светлая/Тёмная/Синяя/Зелёная) показывал
            // в редакторе палитры именно схему выбранной темы.
            var editedScheme = _viewModel.ActiveColorScheme.Clone();
            System.Action? refreshEditedScheme = null;
            // Вкладка «Темы»: выбор полноценной темы вынесен из «Настройки» в отдельную
            // вкладку (Задача 1 плана theme-system-rework). Редактируемая схема и колбэк
            // обновления редактора объявляются здесь, чтобы выбор темы показывал в
            // редакторе палитры именно схему выбранной темы.
            var tabThemes = BuildThemesTab(
                scheme => editedScheme = scheme,
                () => refreshEditedScheme?.Invoke());

            // Язык интерфейса лежит в рамке с заголовком, отступом 8 и полем
            // снизу 12 (SettingsWindow.xaml:1088). Список 280 на 34, подпись
            // с полем 10 до него, пояснение с верхним отступом 8.
            var langRow = new StackPanel { Orientation = Orientation.Horizontal };
            langRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.LanguageLabel"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var langBox = new ComboBox
            {
                MinWidth = 280,
                Height = 34,
                Margin = new Thickness(10, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            langBox.ItemsSource = LocalizationManager.Instance.AvailableLanguages;
            langBox.DisplayMemberBinding = new Avalonia.Data.Binding("Name");
            langBox.SelectedItem = LocalizationManager.Instance.AvailableLanguages
                .FirstOrDefault(l => l.Code == LocalizationManager.Instance.CurrentLanguage);
            // Язык применяется сразу при выборе (и сохраняется в настройках), чтобы
            // интерфейс перестраивался на новый язык без нажатия «OK».
            langBox.SelectionChanged += (_, _) =>
            {
                if (langBox.SelectedItem is LanguageInfo li &&
                    !string.Equals(li.Code, LocalizationManager.Instance.CurrentLanguage, StringComparison.Ordinal))
                {
                    _viewModel.ApplyLanguage(li.Code);
                }
            };
            langRow.Children.Add(langBox);

            var langContent = new StackPanel();
            langContent.Children.Add(langRow);
            var langHint = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Language.AppliedHint"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            ThemeBrushes.Bind(langHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            langContent.Children.Add(langHint);

            settingsBehaviorHost.Children.Add(Controls.GroupBoxPanel.Build(
                "Settings.Language", langContent,
                margin: new Thickness(0, 0, 0, 12),
                padding: new Thickness(8)));

            // Режим функциональности (Этап 10 StartManager): «Пользователь»/«Специалист»/«Разработчик».
            // В режиме «Пользователь» ограничивается доступ к системному меню. Блок повторяет
            // разметку WPF (SettingsWindow.xaml:1450) и показывает пояснение по каждому режиму
            // (issue #263): разницу «Специалист»/«Разработчик» пользователь видит сразу при выборе.
            var functionalModeOptions = new List<FunctionalModeOption>
            {
                new FunctionalModeOption(LocalizationManager.T("FunctionalMode.User"), Models.FunctionalModes.User),
                new FunctionalModeOption(LocalizationManager.T("FunctionalMode.Specialist"), Models.FunctionalModes.Specialist),
                new FunctionalModeOption(LocalizationManager.T("FunctionalMode.Developer"), Models.FunctionalModes.Developer)
            };

            var functionalModeContent = new StackPanel();
            var functionalModeIntro = new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.FunctionalModeHint"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ThemeBrushes.Bind(functionalModeIntro, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            functionalModeContent.Children.Add(functionalModeIntro);

            var functionalModeBox = new ComboBox
            {
                Height = 34,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 8)
            };
            functionalModeBox.ItemsSource = functionalModeOptions;
            functionalModeBox.DisplayMemberBinding = new Avalonia.Data.Binding("Label");
            functionalModeBox.SelectedItem = functionalModeOptions.FirstOrDefault(o =>
                string.Equals(o.Code, _viewModel.FunctionalMode, StringComparison.OrdinalIgnoreCase));

            var functionalModeHint = new TextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            };
            ThemeBrushes.Bind(functionalModeHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");

            var launchConfigHint = new TextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            ThemeBrushes.Bind(launchConfigHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");

            // Подсказка по выбранному режиму и по 1CLaunch.cfg/портативному режиму.
            void UpdateFunctionalModeHints()
            {
                functionalModeHint.Text = (functionalModeBox.SelectedItem as FunctionalModeOption)?.Code switch
                {
                    Models.FunctionalModes.User => LocalizationManager.T("FunctionalMode.UserHint"),
                    Models.FunctionalModes.Developer => LocalizationManager.T("FunctionalMode.DeveloperHint"),
                    _ => LocalizationManager.T("FunctionalMode.SpecialistHint")
                };
                var hasConfig = OneCLaunchConfigReader.FindConfigFile() != null;
                launchConfigHint.Text = hasConfig
                    ? LocalizationManager.T("FunctionalMode.LaunchConfigPresent")
                    : LocalizationManager.T("FunctionalMode.LaunchConfigAbsent");
                if (PortablePaths.IsPortable)
                    launchConfigHint.Text += " " + LocalizationManager.T("FunctionalMode.Portable");
            }

            functionalModeBox.SelectionChanged += (_, _) =>
            {
                if (functionalModeBox.SelectedItem is FunctionalModeOption opt)
                    _viewModel.FunctionalMode = opt.Code;
                UpdateFunctionalModeHints();
            };

            functionalModeContent.Children.Add(functionalModeBox);
            functionalModeContent.Children.Add(functionalModeHint);
            functionalModeContent.Children.Add(launchConfigHint);

            UpdateFunctionalModeHints();

            settingsFunctionality.Children.Add(Controls.GroupBoxPanel.Build(
                "FunctionalMode.Label", functionalModeContent,
                margin: new Thickness(0, 14, 0, 0),
                padding: new Thickness(8)));

            // issue #198 п.4: заголовок группы «Поведение приложения» стал заголовком
            // первой вкладки (SubTab ниже) — отдельным TextBlock он больше не добавляется.

            // Несколько экземпляров: настройка лежит в общем с версией для
            // Windows файле и уже учитывается при запуске (App.axaml.cs),
            // но в Linux-сборке её нечем было изменить.
            var multipleInstancesCheck = SettingsSwitch("Settings.General.AllowMultipleInstances", _viewModel.AllowMultipleInstances, "IconApplicationOutline", "@InfoBrush");
            multipleInstancesCheck.Margin = new Thickness(0, 0, 0, 6);
            settingsStartup.Children.Add(multipleInstancesCheck);

            // Режим обновления приложения (issue #116): единый ComboBox с четырьмя
            // вариантами вместо двух переключателей. Цвет значка взят из разметки
            // Windows; значка Update в наборе Icons.axaml нет, поэтому стоит
            // ближайший IconRefresh.
            var updateModeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var updateModeIcon = IconHelper.MakeIcon("IconRefresh", UiMetrics.Scaled(16),
                Themes.ThemeBrushes.FromSpec("@SuccessBrush"));
            updateModeIcon.Margin = new Thickness(0, 0, 8, 0);
            updateModeIcon.VerticalAlignment = VerticalAlignment.Center;
            updateModeRow.Children.Add(updateModeIcon);
            var updateModeLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.UpdateMode"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            ThemeBrushes.Bind(updateModeLabel, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            updateModeRow.Children.Add(updateModeLabel);

            var updateModeCombo = new ComboBox { MinWidth = 280, VerticalAlignment = VerticalAlignment.Center };
            foreach (var modeKey in new[]
                     {
                         "Settings.General.UpdateMode.InstallOnStartup",
                         "Settings.General.UpdateMode.DownloadAskInstall",
                         "Settings.General.UpdateMode.NotifyOnly",
                         "Settings.General.UpdateMode.Manual"
                     })
            {
                updateModeCombo.Items.Add(new ComboBoxItem
                {
                    Content = new TextBlock { Text = LocalizationManager.T(modeKey) }
                });
            }
            // Порядок вариантов совпадает с порядком значений enum AppUpdateMode.
            updateModeCombo.SelectedIndex = (int)_viewModel.UpdateMode;
            ToolTip.SetTip(updateModeCombo, LocalizationManager.T("Settings.General.UpdateModeTooltip"));
            updateModeRow.Children.Add(updateModeCombo);
            settingsBehavior.Children.Add(updateModeRow);

            // Вариант сборки при обновлении: Авто / Полная / Облегчённая (Lite) + проверка .NET 10.
            var updateVariantRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 4, 0, 2) };
            var updateVariantLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.UpdateVariant.Label"),
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(updateVariantLabel, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
            updateVariantRow.Children.Add(updateVariantLabel);

            var updateVariantCombo = new ComboBox { MinWidth = 280, VerticalAlignment = VerticalAlignment.Center };
            var variantItems = new (string Tag, string Key)[]
            {
                ("Auto", "Settings.UpdateVariant.Auto"),
                ("Full", "Settings.UpdateVariant.Full"),
                ("Lite", "Settings.UpdateVariant.Lite")
            };
            var currentSavedVariant = AppServices.TryGetService<IInfobaseRepository>()?.LoadSettings()?.PreferredUpdateVariant ?? "Auto";
            var selectedVariantIdx = 0;
            for (var vi = 0; vi < variantItems.Length; vi++)
            {
                updateVariantCombo.Items.Add(new ComboBoxItem
                {
                    Tag = variantItems[vi].Tag,
                    Content = new TextBlock { Text = LocalizationManager.T(variantItems[vi].Key) }
                });
                if (string.Equals(variantItems[vi].Tag, currentSavedVariant, StringComparison.OrdinalIgnoreCase))
                    selectedVariantIdx = vi;
            }
            updateVariantCombo.SelectedIndex = selectedVariantIdx;
            updateVariantRow.Children.Add(updateVariantCombo);
            settingsBehavior.Children.Add(updateVariantRow);

            var dotNetCheck = DotNetRuntimeDetector.Check();
            var currentBuildText = LocalizationManager.T(
                GitHubReleaseService.IsFrameworkDependentBuild
                    ? "Settings.UpdateVariant.CurrentLite"
                    : "Settings.UpdateVariant.CurrentFull");
            var dotNetText = dotNetCheck.IsInstalled
                ? string.Format(LocalizationManager.T("Settings.UpdateVariant.DotNetFound"), dotNetCheck.DetectedVersion)
                : LocalizationManager.T("Settings.UpdateVariant.DotNetMissing");
            var updateVariantStatus = new TextBlock
            {
                Text = $"{currentBuildText} • {dotNetText}",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            ThemeBrushes.Bind(updateVariantStatus, TextBlock.ForegroundProperty,
                dotNetCheck.IsInstalled ? "SuccessBrush" : "WarningBrush");
            settingsBehavior.Children.Add(updateVariantStatus);

            // Периодичность проверки обновлений (issue #116 v1.0.1.54): поле «Интервал»
            // (число) + выбор периодичности (минуты/часы/дни) — как в планировщике
            // заданий; хранение в минутах (AppSettings.ComposeUpdateInterval /
            // DecomposeUpdateInterval). Ряд идёт ОТДЕЛЬНОЙ строкой вертикальной
            // компоновки (issue #116 п.2 v1.0.1.50).
            var updateIntervalRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var updateIntervalIcon = IconHelper.MakeIcon("IconRefresh", UiMetrics.Scaled(16),
                Themes.ThemeBrushes.FromSpec("@SuccessBrush"));
            updateIntervalIcon.Margin = new Thickness(0, 0, 8, 0);
            updateIntervalIcon.VerticalAlignment = VerticalAlignment.Center;
            updateIntervalRow.Children.Add(updateIntervalIcon);
            var updateIntervalLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.UpdateInterval"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            ThemeBrushes.Bind(updateIntervalLabel, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            updateIntervalRow.Children.Add(updateIntervalLabel);

            var updateIntervalValueBox = new TextBox
            {
                MinWidth = 80,
                VerticalAlignment = VerticalAlignment.Center,
                Text = string.Empty
            };
            ToolTip.SetTip(updateIntervalValueBox, LocalizationManager.T("Settings.General.UpdateIntervalTooltip"));

            var updateIntervalUnitCombo = new ComboBox
            {
                Width = 130,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var unitKey in new[]
                     {
                         "Settings.General.UpdateIntervalUnit.Minutes",
                         "Settings.General.UpdateIntervalUnit.Hours",
                         "Settings.General.UpdateIntervalUnit.Days"
                     })
            {
                updateIntervalUnitCombo.Items.Add(new ComboBoxItem
                {
                    Content = new TextBlock { Text = LocalizationManager.T(unitKey) }
                });
            }
            ToolTip.SetTip(updateIntervalUnitCombo, LocalizationManager.T("Settings.General.UpdateIntervalTooltip"));

            Models.AppSettings.DecomposeUpdateInterval(
                _viewModel.UpdateCheckIntervalMinutes, out var intervalValue, out var intervalUnit);
            updateIntervalValueBox.Text = intervalValue.ToString();
            updateIntervalUnitCombo.SelectedIndex = (int)intervalUnit;

            updateIntervalRow.Children.Add(updateIntervalValueBox);
            updateIntervalRow.Children.Add(updateIntervalUnitCombo);
            settingsBehavior.Children.Add(updateIntervalRow);

            // Учётные данные ИТС (issue #333): выбор записи справочника its_accounts.json
            // (первый пункт — «Основная») + кнопка открытия окна справочника.
            var itsAccountsContent = new StackPanel();
            var itsAccountsHint = new TextBlock
            {
                Text = LocalizationManager.T("ItsAccounts.SettingsHint"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ThemeBrushes.Bind(itsAccountsHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            itsAccountsContent.Children.Add(itsAccountsHint);

            var itsAccountsRow = new StackPanel { Orientation = Orientation.Horizontal };
            itsAccountsRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("ItsAccounts.AccountLabel"),
                VerticalAlignment = VerticalAlignment.Center,
                Width = 140
            });

            _itsAccountsCombo = new ComboBox
            {
                Height = 30,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                DisplayMemberBinding = new Avalonia.Data.Binding(nameof(ViewModels.ItsAccountSelectionItem.Name))
            };
            ReloadItsAccountsCombo();
            ToolTip.SetTip(_itsAccountsCombo, new TextBlock
            {
                Text = LocalizationManager.T("ItsAccounts.SettingsHint"),
                MaxWidth = 320,
                TextWrapping = TextWrapping.Wrap
            });
            itsAccountsRow.Children.Add(_itsAccountsCombo);

            var manageButton = new Button
            {
                Content = LocalizationManager.T("ItsAccounts.OpenStore"),
                Height = 30,
                Margin = new Thickness(8, 0, 0, 0)
            };
            manageButton.Styled(ControlThemes.SelectAllButton);
            manageButton.Click += (_, _) => OnItsAccountsManageClick();
            itsAccountsRow.Children.Add(manageButton);

            itsAccountsContent.Children.Add(itsAccountsRow);

            settingsFunctionality.Children.Add(Controls.GroupBoxPanel.Build(
                "ItsAccounts.Title", itsAccountsContent,
                margin: new Thickness(0, 14, 0, 0),
                padding: new Thickness(8)));

            // Уведомления о длительных операциях (issue #131): галочка «Уведомлять»,
            // правее — «Куда уведомлять», ниже отдельная группа/подгруппа Telegram,
            // ещё ниже — «Длительность простоя» и единица измерения. Сохраняется
            // вместе с остальными настройками окна; монитор читает настройки на
            // каждом опросе — применение без перезапуска.
            var longOperationContent = new StackPanel();

            var longOperationNotifyCheck = SettingsSwitch(
                "LongOperation.Settings.Enabled", _viewModel.LongOperationNotificationsEnabled,
                "IconScheduler", "@InfoBrush");
            longOperationNotifyCheck.Margin = new Thickness(0, 0, 0, 8);
            longOperationContent.Children.Add(longOperationNotifyCheck);

            var longOperationChannelRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8)
            };
            longOperationChannelRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("LongOperation.Settings.ChannelLabel"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var longOperationChannelCombo = new ComboBox
            {
                MinWidth = 220,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var channelKey in new[]
                     {
                         "LongOperation.Settings.Channel.System",
                         "LongOperation.Settings.Channel.Telegram"
                     })
            {
                longOperationChannelCombo.Items.Add(new ComboBoxItem
                {
                    Content = new TextBlock { Text = LocalizationManager.T(channelKey) }
                });
            }
            longOperationChannelCombo.SelectedIndex = string.Equals(
                _viewModel.LongOperationNotificationsChannel,
                Models.LongOperationNotificationChannels.Telegram, StringComparison.Ordinal)
                ? 1
                : 0;
            longOperationChannelRow.Children.Add(longOperationChannelCombo);
            longOperationContent.Children.Add(longOperationChannelRow);

            var longOperationTargetHint = new TextBlock
            {
                Text = LocalizationManager.T("LongOperation.Settings.TelegramTargetHint"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            ThemeBrushes.Bind(longOperationTargetHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            longOperationContent.Children.Add(longOperationTargetHint);

            var longOperationTargetBox = new TextBox
            {
                Text = _viewModel.LongOperationTelegramTarget,
                Margin = new Thickness(0, 0, 0, 10)
            };
            ToolTip.SetTip(longOperationTargetBox,
                LocalizationManager.T("LongOperation.Settings.TelegramTargetTooltip"));
            longOperationContent.Children.Add(longOperationTargetBox);

            var longOperationThresholdRow = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            longOperationThresholdRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("LongOperation.Settings.ThresholdLabel"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var longOperationThresholdBox = new TextBox
            {
                Text = _viewModel.LongOperationThresholdValue.ToString(),
                MinWidth = 90,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            longOperationThresholdRow.Children.Add(longOperationThresholdBox);

            var longOperationUnitCombo = new ComboBox
            {
                MinWidth = 140,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var unitKey in new[]
                     {
                         "LongOperation.Settings.Unit.Seconds",
                         "LongOperation.Settings.Unit.Minutes",
                         "LongOperation.Settings.Unit.Hours"
                     })
            {
                longOperationUnitCombo.Items.Add(new ComboBoxItem
                {
                    Content = new TextBlock { Text = LocalizationManager.T(unitKey) }
                });
            }
            longOperationUnitCombo.SelectedIndex = (int)LongOperationThreshold.ParseUnit(
                _viewModel.LongOperationThresholdUnit);
            longOperationThresholdRow.Children.Add(longOperationUnitCombo);
            longOperationContent.Children.Add(longOperationThresholdRow);

            var longOperationHint = new TextBlock
            {
                Text = LocalizationManager.T("LongOperation.Settings.Hint"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            ThemeBrushes.Bind(longOperationHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            longOperationContent.Children.Add(longOperationHint);

            settingsFunctionality.Children.Add(Controls.GroupBoxPanel.Build(
                "LongOperation.Settings.GroupTitle", longOperationContent,
                margin: new Thickness(0, 14, 0, 0),
                padding: new Thickness(8)));

            // Поведение значка в области уведомлений. До этого три настройки
            // жили только в файле и в версии для Windows: в Linux-сборке ни
            // флажков, ни учёта не было.
            var trayIconCheck = SettingsSwitch("Settings.General.ShowTrayIcon", _viewModel.ShowTrayIcon, "IconTrayFull", "@InfoBrush");
            var closeToTrayCheck = SettingsSwitch("Settings.General.CloseToTray", _viewModel.CloseToTray, "IconWindowMinimize", "@WarningBrush");
            var escapeToTrayCheck = SettingsSwitch("Settings.General.EscapeToTray", _viewModel.EscapeToTray, "IconKeyboard", "@PurpleAccentBrush");
            // Системные уведомления ОС о завершении фоновых операций (функция №4):
            // резервная копия, задание по расписанию, найденное обновление приложения.
            var notificationsCheck = SettingsSwitch(
                "Settings.General.ShowSystemNotifications", _viewModel.ShowSystemNotifications, "IconInformationOutline", "@InfoBrush");
            // Догоняющее выполнение пропущенных заданий (функция №7): задания, чьё
            // плановое время наступило, пока приложение было выключено, выполняются
            // сразу при следующем старте — один раз (только свежие пропуски).
            var catchUpCheck = SettingsSwitch(
                "Settings.General.CatchUpMissedTasks", _viewModel.CatchUpMissedTasks, "IconHistory", "@PurpleAccentBrush");
            // Тема приложения следует за режимом ОС (issue #108): на Linux наблюдатель
            // режима ОС — заглушка, галочка сохраняется, но не влияет на тему.
            var themeFollowsOsCheck = SettingsSwitch(
                "Settings.ThemeFollowsOs", _viewModel.ThemeFollowsOs, "IconTheme", "@InfoBrush");
            trayIconCheck.Margin = new Thickness(0, 0, 0, 6);
            closeToTrayCheck.Margin = new Thickness(0, 0, 0, 6);
            escapeToTrayCheck.Margin = new Thickness(0, 0, 0, 6);
            notificationsCheck.Margin = new Thickness(0, 0, 0, 6);
            catchUpCheck.Margin = new Thickness(0, 0, 0, 6);
            themeFollowsOsCheck.Margin = new Thickness(0, 0, 0, 6);
            // issue #198 п.4: значки/сворачивание в трей — во вкладке «Запуск и трей»;
            // уведомления, догон задач и тема по ОС остаются в «Поведении приложения».
            settingsStartup.Children.Add(trayIconCheck);
            settingsStartup.Children.Add(closeToTrayCheck);
            settingsStartup.Children.Add(escapeToTrayCheck);
            settingsBehavior.Children.Add(notificationsCheck);
            settingsBehavior.Children.Add(catchUpCheck);
            settingsBehavior.Children.Add(themeFollowsOsCheck);

            // Issue #198 (п.1): настройки автозапуска и каталога копий экрана перенесены
            // из «Базы → Обслуживание» сюда, в «Поведение и язык». Без рамки группы;
            // галочки — в стиле целевой группы (SettingsToggle через SettingsSwitch);
            // длинные подсказки — в кружок «?» (HelpLink, параметр helpTextKey).
            var autoStartCheck = SettingsSwitch(
                "Settings.AutoStartEnable", _viewModel.AutoStartEnabled,
                "IconRocketLaunch", "@SuccessBrush", helpTextKey: "Settings.AutoStartHint");
            autoStartCheck.Margin = new Thickness(0, 0, 0, 6);
            settingsStartup.Children.Add(autoStartCheck);

            var minimizeOnStartupCheck = SettingsSwitch(
                "Settings.MinimizeOnStartupEnable", _viewModel.MinimizeOnStartup,
                "IconWindowMinimize", "@WarningBrush", helpTextKey: "Settings.MinimizeOnStartupHint");
            minimizeOnStartupCheck.Margin = new Thickness(0, 0, 0, 6);
            settingsStartup.Children.Add(minimizeOnStartupCheck);

            var screenshotDirLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Screenshot.DirectoryLabel"),
                Margin = new Thickness(0, 4, 0, 4)
            };
            ThemeBrushes.Bind(screenshotDirLabel, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            settingsBehavior.Children.Add(screenshotDirLabel);

            var screenshotDirRow = new Grid();
            screenshotDirRow.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            screenshotDirRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            var screenshotDirBox = new TextBox
            {
                Text = _viewModel.ScreenshotSaveDirectory,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                Height = 34
            };
            screenshotDirBox.Styled(ControlThemes.ModernTextBox);
            screenshotDirRow.Children.Add(screenshotDirBox);
            var screenshotBrowse = new Button
            {
                Content = LocalizationManager.T("Common.Browse"),
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(12, 6)
            };
            // Вторичный стиль темы (issue #46): раньше кнопка «Обзор» рисовалась
            // дефолтным стилем и не переключалась с темой.
            screenshotBrowse.Styled(ControlThemes.SecondaryButton);
            screenshotBrowse.Click += (_, _) =>
            {
                var picked = _viewModel.PickFolder(
                    LocalizationManager.T("Settings.Screenshot.ChooseDir"), screenshotDirBox.Text);
                if (!string.IsNullOrWhiteSpace(picked))
                    screenshotDirBox.Text = picked;
            };
            Grid.SetColumn(screenshotBrowse, 1);
            screenshotDirRow.Children.Add(screenshotBrowse);
            settingsBehavior.Children.Add(screenshotDirRow);


            // Параметры текущей сессии
            var defaultClientLabel = new TextBlock { Text = LocalizationManager.T("Settings.DefaultClientLabel"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
            ThemeBrushes.Bind(defaultClientLabel, TextBlock.ForegroundProperty, "FormLabelBrush");
            settingsBehavior.Children.Add(defaultClientLabel);
            // Пять вариантов клиента в строку не помещаются в окно, поэтому переносятся.
            var clientPanel = new WrapPanel { Orientation = Orientation.Horizontal };
            clientPanel.Children.Add(Radio("SessionClient", "IsSessionClientAuto", LocalizationManager.T("Main.SessionClientAuto")));
            clientPanel.Children.Add(Radio("SessionClient", "IsSessionClientThin", LocalizationManager.T("Main.SessionClientThin")));
            clientPanel.Children.Add(Radio("SessionClient", "IsSessionClientThick", LocalizationManager.T("Main.SessionClientThickManaged")));
            clientPanel.Children.Add(Radio("SessionClient", "IsSessionClientOrdinary", LocalizationManager.T("Main.SessionClientOrdinary")));
            settingsBehavior.Children.Add(clientPanel);

            var defaultArchLabel = new TextBlock { Text = LocalizationManager.T("Settings.DefaultArch"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
            ThemeBrushes.Bind(defaultArchLabel, TextBlock.ForegroundProperty, "FormLabelBrush");
            settingsBehavior.Children.Add(defaultArchLabel);
            var archPanel = new WrapPanel { Orientation = Orientation.Horizontal };
            archPanel.Children.Add(Radio("SessionArch", "IsSessionArchAuto", LocalizationManager.T("Main.SessionClientAuto")));
            archPanel.Children.Add(Radio("SessionArch", "IsSessionArch32", "32"));
            archPanel.Children.Add(Radio("SessionArch", "IsSessionArch64", "64"));
            settingsBehavior.Children.Add(archPanel);

            // Действие после запуска идёт одной строкой: значок, подпись
            // с полем 10 и список 230 на 30 (SettingsWindow.xaml:1131-1136).
            var afterLaunchRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 6)
            };
            var afterLaunchIcon = IconHelper.MakeIcon("IconRocketLaunch", 16, Themes.ThemeBrushes.Get("SuccessBrush", "#16A34A"));
            afterLaunchIcon.Margin = new Thickness(0, 0, 8, 0);
            afterLaunchIcon.VerticalAlignment = VerticalAlignment.Center;
            afterLaunchRow.Children.Add(afterLaunchIcon);
            afterLaunchRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.AfterLaunchAction"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var afterLaunchBox = new ComboBox { MinWidth = 230, Height = 30 };
            afterLaunchBox.ItemsSource = new[]
            {
                LocalizationManager.T("Settings.General.AfterLaunchAction.None"),
                LocalizationManager.T("Settings.General.AfterLaunchAction.Minimize"),
                LocalizationManager.T("Settings.General.AfterLaunchAction.MinimizeToTray"),
                LocalizationManager.T("Settings.General.AfterLaunchAction.Close")
            };
            afterLaunchBox.SelectedIndex = (int)Models.AfterLaunchActionHelper.Parse(_viewModel.AfterLaunchAction);
            afterLaunchRow.Children.Add(afterLaunchBox);
            settingsBehavior.Children.Add(afterLaunchRow);

            // Запоминание геометрии окна. Значения лежали в общем файле настроек,
            // но Linux-сборка их не читала и не писала вовсе.
            var rememberLayoutCheck = SettingsSwitch("Settings.General.RememberWindowLayout", _viewModel.RememberWindowLayout, "IconMonitor", "@PinkAccentBrush");
            // У автора у этой строки своего отступа нет (SettingsWindow.xaml:1139).
            rememberLayoutCheck.Margin = new Thickness(0);
            settingsBehavior.Children.Add(rememberLayoutCheck);

            // Компактный режим интерфейса.
            var compactToggle = SettingsSwitch("Settings.CompactMode", _viewModel.CompactMode, "IconCompress", "@SuccessBrush");
            // Отступ сверху из разметки (SettingsWindow.xaml:1144).
            compactToggle.Margin = new Thickness(0, 12, 0, 0);
            compactToggle.IsCheckedChanged += (_, _) =>
            {
                var value = compactToggle.IsChecked == true;
                _viewModel.CompactMode = value;
                _viewModel.ApplyCompactMode(value);
            };
            settingsBehavior.Children.Add(compactToggle);

            // issue #198 п.4: ниже «Языка» — две вложенные под-вкладки. Заголовок первой —
            // существующий ключ Settings.General.Behavior, второй — Settings.General.Subtab.Startup.
            var behaviorTabs = new TabControl { Margin = new Thickness(0, 4, 0, 0) };
            behaviorTabs.Styled(ControlThemes.SettingsSubTabControl);
            behaviorTabs.Items.Add(SubTab("Settings.General.Behavior", "Settings.General.Subtab.BehaviorTooltip", "IconSettings", settingsBehavior));
            behaviorTabs.Items.Add(SubTab("Settings.General.Subtab.Startup", "Settings.General.Subtab.StartupTooltip", "IconRocketLaunch", settingsStartup));
            // Ссылка на вложенные под-вкладки нужна навигации поиска (issue #201).
            _behaviorSubTabs = behaviorTabs;
            settingsBehaviorHost.Children.Add(behaviorTabs);

            // Имя COM-коннектора 1С по шаблону версии платформы (issue #175).
            var comTemplateHint = new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComConnectorTemplateHint"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 6)
            };
            ThemeBrushes.Bind(comTemplateHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            settingsCom.Children.Add(comTemplateHint);

            var comTemplateRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            comTemplateRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComConnectorTemplate"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            // Пояснение пункта вынесено под знак «?» рядом с заголовком (как в WPF).
            comTemplateRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.General.ComConnectorTemplateTooltip"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var comTemplateBox = new TextBox
            {
                Text = _viewModel.ComConnectorNameTemplate,
                MinWidth = 280,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                // Placeholder с примером шаблона по умолчанию (issue #175): при пустом поле
                // видно, какая строка берётся, если настройка не задана. Пустое значение
                // означает стандартные ProgID (V85/V83/V82/V81.COMConnector), а развёрнутый
                // по версии платформы «V%V12%.ComConnector» даёт V83.COMConnector для 8.3.
                Watermark = "V%V12%.ComConnector"
            }.Styled(ControlThemes.ModernTextBox);
            comTemplateRow.Children.Add(comTemplateBox);
            settingsCom.Children.Add(comTemplateRow);

            // Интерактивный предпросмотр имени COM-коннектора (issue #175):
            // редактируемая версия + результат разворота шаблона. Поле версии
            // исключительно для предпросмотра, в настройки не сохраняется.
            var comPreviewRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            comPreviewRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComConnectorPreviewVersionLabel"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var previewVersionBox = new TextBox
            {
                Text = "8.3.45.6789",
                MinWidth = 120,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            }.Styled(ControlThemes.ModernTextBox);
            comPreviewRow.Children.Add(previewVersionBox);
            comPreviewRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComConnectorPreviewResultLabel"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 10, 0)
            });
            var previewResultBox = new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComConnectorPreviewEmpty"),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            };
            comPreviewRow.Children.Add(previewResultBox);
            settingsCom.Children.Add(comPreviewRow);

            void UpdateComConnectorPreview()
            {
                var result = ComConnectorTemplate.Expand(comTemplateBox.Text, previewVersionBox.Text);
                previewResultBox.Text = result ?? LocalizationManager.T("Settings.General.ComConnectorPreviewEmpty");
            }

            comTemplateBox.TextChanged += (_, _) => UpdateComConnectorPreview();
            previewVersionBox.TextChanged += (_, _) => UpdateComConnectorPreview();
            UpdateComConnectorPreview();

            // Таймаут определения свойств конфигурации через COM (issue #174).
            var detectTimeoutHint = new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComDetectTimeoutHint"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 6)
            };
            ThemeBrushes.Bind(detectTimeoutHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            settingsCom.Children.Add(detectTimeoutHint);

            var detectTimeoutRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            detectTimeoutRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComDetectTimeout"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            // Пояснение пункта вынесено под знак «?» рядом с заголовком (как в WPF).
            detectTimeoutRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.General.ComDetectTimeoutTooltip"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var detectTimeoutBox = new TextBox
            {
                Text = _viewModel.ComDetectTimeoutMs.ToString(),
                MinWidth = 120,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            }.Styled(ControlThemes.ModernTextBox);
            detectTimeoutRow.Children.Add(detectTimeoutBox);
            detectTimeoutRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.General.ComDetectTimeoutUnit"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            });
            settingsCom.Children.Add(detectTimeoutRow);

            // Быстрая TCP-проверка порта кластера перед COM (функция 12, 0.3.9.233).
            var precheckBox = new CheckBox
            {
                Content = LocalizationManager.T("Settings.General.AvailabilityTcpPrecheck"),
                IsChecked = _viewModel.AvailabilityTcpPrecheckEnabled,
                Margin = new Thickness(0, 8, 0, 0)
            };
            settingsCom.Children.Add(precheckBox);

            // Управление учётными записями (профилями).
            // Кнопка учётных записей: значок и тема из разметки
            // (SettingsWindow.xaml:1151-1157).
            var profilesIcon = IconHelper.MakeIcon("IconAccountMultiple", 16, Themes.ThemeBrushes.Get("InfoBrush", "#0EA5E9"));
            profilesIcon.Margin = new Thickness(0, 0, 8, 0);
            profilesIcon.VerticalAlignment = VerticalAlignment.Center;
            var manageProfilesButton = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        profilesIcon,
                        new TextBlock
                        {
                            Text = LocalizationManager.T("Settings.General.ManageProfiles"),
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                },
                HorizontalAlignment = HorizontalAlignment.Left,
                // Числа из разметки (SettingsWindow.xaml:1151).
                MinWidth = 250,
                Height = 36,
                Margin = new Thickness(0, 18, 0, 0)
            };
            manageProfilesButton.Styled(ControlThemes.ModernButton);
            manageProfilesButton.Click += (_, _) =>
            {
                var profiles = AppServices.GetRequiredService<IProfileService>();
                new ProfilesWindow(profiles).ShowDialogSync(this);
            };
            // Issue #175 (1.0.1.128): «Учётные записи» — отдельная вкладка, как в
            // Windows (раньше кнопка управления профилями жила в «Функциональности»).
            // Кнопка добавляется в свою вкладку ниже, в BuildRoot.

            // ----- Общая авторизация для всех ИБ (issue #57) -----
            // Раздельная по режимам запуска: для «1С:Предприятия» и «Конфигуратора» свои
            // учётные данные; fallback при незаданной собственной авторизации ИБ
            // (InfobaseAuthResolver). Поля логина/пароля видны только в режиме
            // «Автоматический вход».

            // --- «1С:Предприятие» ---
            var entCommonAuth = _viewModel.CommonEnterpriseAuth;
            var entCommonAuthMode = entCommonAuth?.AuthenticationMode ?? AuthenticationMode.Prompt;

            settingsCommonAuth.Children.Add(GroupSectionHeader("Settings.CommonAuth.GroupTitleEnterprise"));
            settingsCommonAuth.Children.Add(Hint(LocalizationManager.T("Settings.CommonAuth.Hint"), bottom: 10));

            var entCommonAuthPromptRadio = new RadioButton
            {
                Content = LocalizationManager.T("Settings.CommonAuth.ModePrompt"),
                GroupName = "CommonEnterpriseAuth",
                IsChecked = entCommonAuthMode == AuthenticationMode.Prompt
            };
            var entCommonAuthCredentialsRadio = new RadioButton
            {
                Content = LocalizationManager.T("Settings.CommonAuth.ModeCredentials"),
                GroupName = "CommonEnterpriseAuth",
                IsChecked = entCommonAuthMode == AuthenticationMode.Credentials
            };
            var entCommonAuthOsRadio = new RadioButton
            {
                Content = LocalizationManager.T("Settings.CommonAuth.ModeOs"),
                GroupName = "CommonEnterpriseAuth",
                IsChecked = entCommonAuthMode == AuthenticationMode.Windows
            };
            var entCommonAuthModes = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 16,
                Margin = new Thickness(0, 0, 0, 2)
            };
            entCommonAuthModes.Children.Add(entCommonAuthPromptRadio);
            entCommonAuthModes.Children.Add(entCommonAuthCredentialsRadio);
            entCommonAuthModes.Children.Add(entCommonAuthOsRadio);
            settingsCommonAuth.Children.Add(entCommonAuthModes);

            var entCommonAuthUserRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 4)
            };
            entCommonAuthUserRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.CommonAuth.Login"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var entCommonAuthUserBox = new TextBox
            {
                Text = entCommonAuth?.User ?? string.Empty,
                MinWidth = 260,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernTextBox);
            entCommonAuthUserRow.Children.Add(entCommonAuthUserBox);
            settingsCommonAuth.Children.Add(entCommonAuthUserRow);

            var entCommonAuthPasswordRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4)
            };
            entCommonAuthPasswordRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.CommonAuth.Password"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var entCommonAuthPasswordBox = new PasswordBox
            {
                Password = entCommonAuth?.Password ?? string.Empty,
                MinWidth = 260,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernPasswordBox);
            entCommonAuthPasswordRow.Children.Add(entCommonAuthPasswordBox);
            settingsCommonAuth.Children.Add(entCommonAuthPasswordRow);

            // --- «Конфигуратор» ---
            var cfgCommonAuth = _viewModel.CommonConfiguratorAuth;
            var cfgCommonAuthMode = cfgCommonAuth?.AuthenticationMode ?? AuthenticationMode.Prompt;

            settingsCommonAuth.Children.Add(GroupSectionHeader("Settings.CommonAuth.GroupTitleConfigurator"));
            settingsCommonAuth.Children.Add(Hint(LocalizationManager.T("Settings.CommonAuth.Hint"), bottom: 10));

            var cfgCommonAuthPromptRadio = new RadioButton
            {
                Content = LocalizationManager.T("Settings.CommonAuth.ModePrompt"),
                GroupName = "CommonConfiguratorAuth",
                IsChecked = cfgCommonAuthMode == AuthenticationMode.Prompt
            };
            var cfgCommonAuthCredentialsRadio = new RadioButton
            {
                Content = LocalizationManager.T("Settings.CommonAuth.ModeCredentials"),
                GroupName = "CommonConfiguratorAuth",
                IsChecked = cfgCommonAuthMode == AuthenticationMode.Credentials
            };
            var cfgCommonAuthOsRadio = new RadioButton
            {
                Content = LocalizationManager.T("Settings.CommonAuth.ModeOs"),
                GroupName = "CommonConfiguratorAuth",
                IsChecked = cfgCommonAuthMode == AuthenticationMode.Windows
            };
            var cfgCommonAuthModes = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 16,
                Margin = new Thickness(0, 0, 0, 2)
            };
            cfgCommonAuthModes.Children.Add(cfgCommonAuthPromptRadio);
            cfgCommonAuthModes.Children.Add(cfgCommonAuthCredentialsRadio);
            cfgCommonAuthModes.Children.Add(cfgCommonAuthOsRadio);
            settingsCommonAuth.Children.Add(cfgCommonAuthModes);

            var cfgCommonAuthUserRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 4)
            };
            cfgCommonAuthUserRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.CommonAuth.Login"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var cfgCommonAuthUserBox = new TextBox
            {
                Text = cfgCommonAuth?.User ?? string.Empty,
                MinWidth = 260,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernTextBox);
            cfgCommonAuthUserRow.Children.Add(cfgCommonAuthUserBox);
            settingsCommonAuth.Children.Add(cfgCommonAuthUserRow);

            var cfgCommonAuthPasswordRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4)
            };
            cfgCommonAuthPasswordRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.CommonAuth.Password"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            var cfgCommonAuthPasswordBox = new PasswordBox
            {
                Password = cfgCommonAuth?.Password ?? string.Empty,
                MinWidth = 260,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernPasswordBox);
            cfgCommonAuthPasswordRow.Children.Add(cfgCommonAuthPasswordBox);
            settingsCommonAuth.Children.Add(cfgCommonAuthPasswordRow);

            void UpdateCommonAuthFieldsVisibility()
            {
                entCommonAuthUserRow.IsVisible = entCommonAuthCredentialsRadio.IsChecked == true;
                entCommonAuthPasswordRow.IsVisible = entCommonAuthCredentialsRadio.IsChecked == true;
                cfgCommonAuthUserRow.IsVisible = cfgCommonAuthCredentialsRadio.IsChecked == true;
                cfgCommonAuthPasswordRow.IsVisible = cfgCommonAuthCredentialsRadio.IsChecked == true;
            }

            entCommonAuthPromptRadio.IsCheckedChanged += (_, _) => UpdateCommonAuthFieldsVisibility();
            entCommonAuthCredentialsRadio.IsCheckedChanged += (_, _) => UpdateCommonAuthFieldsVisibility();
            entCommonAuthOsRadio.IsCheckedChanged += (_, _) => UpdateCommonAuthFieldsVisibility();
            cfgCommonAuthPromptRadio.IsCheckedChanged += (_, _) => UpdateCommonAuthFieldsVisibility();
            cfgCommonAuthCredentialsRadio.IsCheckedChanged += (_, _) => UpdateCommonAuthFieldsVisibility();
            cfgCommonAuthOsRadio.IsCheckedChanged += (_, _) => UpdateCommonAuthFieldsVisibility();
            UpdateCommonAuthFieldsVisibility();

            // issue #95: содержимое «Настроек» разложено на четыре под-вкладки,
            // как во вкладке «Отображение» (displayTabs). SubTab сам заворачивает
            // содержимое в прокрутку, отдельный ScrollViewer не нужен.
            var generalTabs = new TabControl { Margin = new Thickness(0, 4, 0, 0) };
            generalTabs.Styled(ControlThemes.SettingsSubTabControl);
            generalTabs.Items.Add(SubTab("Settings.General.Subtab.Behavior", "Settings.General.Subtab.BehaviorTooltip", "IconSettings", settingsBehaviorHost));
            generalTabs.Items.Add(SubTab("Settings.General.Subtab.Functionality", "Settings.General.Subtab.FunctionalityTooltip", "IconTune", settingsFunctionality));
            generalTabs.Items.Add(SubTab("Settings.General.Subtab.ComConnector", "Settings.General.Subtab.ComConnectorTooltip", "IconLink", settingsCom));
            generalTabs.Items.Add(SubTab("Settings.General.Subtab.CommonAuth", "Settings.General.Subtab.CommonAuthTooltip", "IconAccountKey", settingsCommonAuth));
            _generalSubTabs = generalTabs;

            // Аудит UI P1-1: «Настройки» — заголовок группы, а не выбранный пункт,
            // поэтому он не получает акцентную плашку (SettingsGroupTabItem).
            var tabGeneral = MainTab("IconApplicationCog", "Settings.TabGeneral", generalTabs,
                groupHeader: true);

            // ===== Платформы =====
            // Раздел собран гридом из пяти строк, как в разметке
            // (SettingsWindow.xaml:302-310), а не панелью с общим зазором:
            // строка дерева тянется, остальные идут по содержимому, поэтому
            // дерево прокручивается внутри себя, а карточки ниже остаются
            // на экране при любом числе найденных версий.
            // Три строки вместо пяти (issue #55): дерево тянется в своей строке,
            // а статус/пути/разрядность живут в нижней строке внутри ScrollViewer,
            // чтобы при уменьшении высоты окна контент прокручивался, а не обрезался.
            // Issue #174 (1.0.1.127): боковые отступы содержимого вкладок — как в
            // Windows (12), иначе галочки и поля прилипали к краю окна.
            var platforms = new Grid { Margin = new Thickness(12, 12, 12, 0) };
            platforms.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            platforms.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));
            platforms.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));

            // Кегль вводной строки в разметке не задан, то есть берётся оконный
            // 13 (SettingsWindow.xaml:21), а не 12 общего пояснения.
            var platformsIntro = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Platforms.Intro"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ThemeBrushes.Bind(platformsIntro, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            platforms.Children.Add(platformsIntro);

            // Дерево вместо плоского списка, как в разметке (SettingsWindow.xaml:322):
            // линия 8.3, группа сборок 8.3.27, сама сборка с путём под именем.
            var versionsTree = new TreeView
            {
                MinHeight = 180,
                SelectionMode = SelectionMode.Single,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 4)
            };
            ThemeBrushes.Bind(versionsTree, TemplatedControl.BackgroundProperty, "CardBackgroundColorBrush");
            ThemeBrushes.Bind(versionsTree, TemplatedControl.BorderBrushProperty, "BorderColorBrush");
            versionsTree.ItemTemplate = new FuncTreeDataTemplate(
                typeof(object),
                (item, _) => BuildPlatformRow(item),
                item => item is PlatformVersionGroup group && group.Children.Count > 0 ? group.Children : Array.Empty<PlatformVersionGroup>());
            // Дерево раскрыто целиком, как задаёт ItemContainerStyle разметки
            // (SettingsWindow.xaml:386): группировка видна сразу, а свернуть узел
            // вручную по-прежнему можно.
            versionsTree.Styles.Add(new Style(x => x.OfType<TreeViewItem>())
            {
                Setters = { new Setter(TreeViewItem.IsExpandedProperty, true) }
            });
            if (Application.Current?.TryFindResource(ControlThemes.ModernTreeItem, out var platformItemTheme) == true
                && platformItemTheme is ControlTheme platformTreeItemTheme)
            {
                versionsTree.ItemContainerTheme = platformTreeItemTheme;
            }
            ToolTip.SetTip(versionsTree, LocalizationManager.T("Settings.Platforms.TreeTooltip"));

            // Строка состояния под деревом, как в разметке (SettingsWindow.xaml:400):
            // число найденных версий, а при пустом дереве пояснение вместо него.
            var versionsStatus = Hint(string.Empty, bottom: 12);

            var pathsList = new ListBox
            {
                MinHeight = 80,
                MaxHeight = 140,
                BorderThickness = new Thickness(1)
            };
            // Фон и рамка списка из стиля ListBox в темах автора
            // (DarkTheme.xaml:853): штатный фон Avalonia заметно темнее карточки.
            ThemeBrushes.Bind(pathsList, TemplatedControl.BackgroundProperty, "CardBackgroundColorBrush");
            ThemeBrushes.Bind(pathsList, TemplatedControl.BorderBrushProperty, "BorderColorBrush");
            // Обе полосы прокрутки Auto, как в стиле ListBox тем автора
            // (DarkTheme.xaml:860): без горизонтальной длинный путь обрезается
            // по правому краю и хвост не прочитать.
            ScrollViewer.SetHorizontalScrollBarVisibility(pathsList, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(pathsList, ScrollBarVisibility.Auto);
            ToolTip.SetTip(pathsList, LocalizationManager.T("Settings.AdditionalPaths.ListTooltip"));
            // Наблюдаемый список: список сам обновляется и не теряет выделение
            // с прокруткой, как было бы при подмене ItemsSource.
            var paths = new ObservableCollection<string>(_viewModel.AdditionalPlatformSearchPaths);
            pathsList.ItemsSource = paths;

            void RefreshVersions()
            {
                var infos = PlatformVersionService.FindInstalledVersionInfos(paths);
                versionsTree.ItemsSource = PlatformVersionService.BuildGroupedTree(infos);
                // Пустое дерево без пояснения выглядит как поломка, поэтому
                // показываем ту же подсказку, что и WPF-версия.
                versionsStatus.Text = infos.Count == 0
                    ? LocalizationManager.T("Settings.PlatformsNotFound")
                    : string.Format(LocalizationManager.T("Settings.PlatformsFound"), infos.Count);
            }

            RefreshVersions();

            // Кнопка обновления стоит справа от дерева и прижата к его верху
            // (SettingsWindow.xaml:389), а не под ним.
            var refreshButton = new Button
            {
                Content = IconTextContent("IconRefresh", "@InfoBrush", "Settings.Platforms.Refresh"),
                Padding = new Thickness(12, 8),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            refreshButton.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(refreshButton, LocalizationManager.T("Settings.Platforms.RefreshTooltip"));
            refreshButton.Click += (_, _) => RefreshVersions();

            var versionsRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            versionsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            versionsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(refreshButton, 1);
            versionsRow.Children.Add(versionsTree);
            versionsRow.Children.Add(refreshButton);
            Grid.SetRow(versionsRow, 1);
            platforms.Children.Add(versionsRow);
            var platformsBottom = new StackPanel();
            platformsBottom.Children.Add(versionsStatus);

            var pathButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var addPath = new Button
            {
                Content = IconTextContent("IconFolderPlus", "@SuccessBrush", "Settings.AdditionalPaths.Add"),
                Padding = new Thickness(12, 8),
                Margin = new Thickness(0, 0, 8, 0)
            };
            addPath.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(addPath, LocalizationManager.T("Settings.AdditionalPaths.AddTooltip"));
            addPath.Click += (_, _) =>
            {
                var folder = _viewModel.PickFolder(LocalizationManager.T("Settings.AdditionalPaths.Add"))?.Trim();
                if (string.IsNullOrWhiteSpace(folder))
                    return;
                // На дубле WPF показывает предупреждение (SettingsWindow.Platforms.cs:56),
                // иначе кнопка выглядит нерабочей.
                if (paths.Contains(folder, StringComparer.OrdinalIgnoreCase))
                {
                    _viewModel.ShowInfo(LocalizationManager.T("Settings.PathAlreadyAdded"),
                        LocalizationManager.T("Settings.AdditionalPathsTitle"));
                    return;
                }
                paths.Add(folder);
                // Дерево версий пересчитывается сразу, как в WPF-версии.
                RefreshVersions();
            };
            // Кнопка «Изменить» из разметки WPF (SettingsWindow.xaml:434). Поведение
            // повторяет OnEditPlatformPath_Click целиком, включая оба сообщения:
            // без них при пустом выделении кнопка выглядит нерабочей, а на дубле
            // строка молча исчезала бы вместо предупреждения.
            var editPath = new Button
            {
                Content = IconTextContent("IconFolderEdit", "@WarningBrush", "Common.Edit"),
                Padding = new Thickness(12, 8),
                Margin = new Thickness(0, 0, 8, 0)
            };
            editPath.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(editPath, LocalizationManager.T("Settings.AdditionalPaths.EditTooltip"));
            editPath.Click += (_, _) =>
            {
                if (pathsList.SelectedItem is not string selected || string.IsNullOrEmpty(selected))
                {
                    _viewModel.ShowInfo(LocalizationManager.T("Settings.SelectPathToEdit"),
                        LocalizationManager.T("Settings.AdditionalPathsTitle"));
                    return;
                }

                // Диалог открывается на редактируемом каталоге, как в версии
                // для Windows: иначе искать приходится с начала.
                var folder = _viewModel.PickFolder(
                    LocalizationManager.T("Settings.ChooseNewPlatformFolder"), selected)?.Trim();
                if (string.IsNullOrWhiteSpace(folder)
                    || string.Equals(folder, selected, StringComparison.OrdinalIgnoreCase))
                    return;

                if (paths.Any(existing => !string.Equals(existing, selected, StringComparison.OrdinalIgnoreCase)
                                          && string.Equals(existing, folder, StringComparison.OrdinalIgnoreCase)))
                {
                    _viewModel.ShowInfo(LocalizationManager.T("Settings.PathAlreadyAdded"),
                        LocalizationManager.T("Settings.AdditionalPathsTitle"));
                    return;
                }

                var index = paths.IndexOf(selected);
                if (index < 0)
                    return;
                paths[index] = folder;
                pathsList.SelectedItem = folder;
                RefreshVersions();
            };

            // Удаление пути платформы — опасное действие: DangerButton (P2-1).
            // Цвет задаёт стиль, поэтому значок белый (DangerTextBrush).
            var removePath = new Button
            {
                Content = IconTextContent("IconFolderRemove", "@DangerTextBrush", "Common.Delete"),
                Padding = new Thickness(12, 8)
            };
            removePath.Styled(ControlThemes.DangerButton);
            ToolTip.SetTip(removePath, LocalizationManager.T("Settings.AdditionalPaths.RemoveTooltip"));
            removePath.Click += (_, _) =>
            {
                if (pathsList.SelectedItem is not string selected)
                {
                    _viewModel.ShowInfo(LocalizationManager.T("Settings.SelectPathToRemove"),
                        LocalizationManager.T("Settings.AdditionalPathsTitle"));
                    return;
                }
                paths.Remove(selected);
                RefreshVersions();
            };
            pathButtons.Children.Add(addPath);
            pathButtons.Children.Add(editPath);
            pathButtons.Children.Add(removePath);

            var pathsBody = new StackPanel();
            pathsBody.Children.Add(Hint(LocalizationManager.T("Settings.AdditionalPaths.HintLinux"), bottom: 8));
            pathsBody.Children.Add(pathsList);
            pathsBody.Children.Add(pathButtons);
            var pathsGroup = SettingsGroup(LocalizationManager.T("Settings.AdditionalPaths"),
                pathsBody, new Thickness(10, 8), bottom: 8);
            platformsBottom.Children.Add(pathsGroup);

            // Разрядность: подпись и список в одну строку, как в разметке
            // (SettingsWindow.xaml:458), а не подпись над списком.
            var archRow = new Grid();
            archRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            archRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var archLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.DefaultArch.Hint"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            var archBox = new ComboBox
            {
                MinWidth = 200,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            // Подписи локализованные, как в WPF (SettingsWindow.Display.cs:35),
            // а наружу по-прежнему уходит режим по номеру строки: X64 / X86 / Priority.
            archBox.ItemsSource = new[]
            {
                LocalizationManager.T("Settings.Arch64Recommended"),
                LocalizationManager.T("Settings.Arch32"),
                LocalizationManager.T("Settings.ArchBasePriority")
            };
            archBox.SelectedIndex =
                string.Equals(_viewModel.DefaultArchitecture, "X86", StringComparison.OrdinalIgnoreCase) ? 1
                : string.Equals(_viewModel.DefaultArchitecture, "Priority", StringComparison.OrdinalIgnoreCase) ? 2
                : 0;
            Grid.SetColumn(archBox, 1);
            archRow.Children.Add(archLabel);
            archRow.Children.Add(archBox);
            var archGroup = SettingsGroup(LocalizationManager.T("Settings.DefaultArch"),
                archRow, new Thickness(10, 8), bottom: 8);
            platformsBottom.Children.Add(archGroup);

            // Нижний блок прокручивается при нехватке высоты окна (issue #55):
            // группировки статуса, путей и разрядности становятся доступны
            // прокруткой, а не обрезаются. Горизонтальная прокрутка отключена
            // (issue #71): окно не сужается меньше MinWidth.
            // Issue #174 (1.0.1.133): правый отступ задаётся Border внутри
            // прокрутки, а не Padding самого ScrollViewer (см. SettingsScroll).
            var platformsBottomScroll = SettingsScroll(platformsBottom, SettingsScrollPadding);
            Grid.SetRow(platformsBottomScroll, 2);
            platforms.Children.Add(platformsBottomScroll);

            var tabPlatforms = MainTab("IconServer", "Settings.TabPlatforms", platforms);

            // ===== Отображение =====
            // Общего зазора у панелей нет: он складывается с полями детей,
            // а поля взяты из разметки поштучно (SettingsWindow.xaml:495 и далее).
            var displayIcons = new StackPanel();
            var displayColumns = new StackPanel();
            var displayPanels = new StackPanel();
            var displayStatus = new StackPanel();
            var displayFont = new StackPanel();

            displayIcons.Children.Add(Hint(LocalizationManager.T("Settings.Icons.Description"), bottom: 10));
            // Значки и их цвета из разметки (SettingsWindow.xaml:498-517).
            var favoritesCheck = DisplayCheck("Settings.Icons.FavoritesButton", _viewModel.ShowFavoritesButton, "IconStar", "@WarningBrush");
            var pinnedCheck = DisplayCheck("Settings.Icons.PinButton", _viewModel.ShowPinnedButton, "IconPin", "@WarningBrush");
            var tagsCheck = DisplayCheck("Settings.Icons.Tags", _viewModel.ShowTags, "IconTag", "@PinkAccentBrush");
            var tagPanelCheck = DisplayCheck("Settings.Icons.TagFilterPanel", _viewModel.ShowTagFilterPanel, "IconFilter", "@PinkAccentBrush");
            var baseIconsCheck = DisplayCheck("Settings.Icons.BaseIcons", _viewModel.ShowBaseIcons, "IconDatabase", "@InfoBrush");
            foreach (var check in new[] { favoritesCheck, pinnedCheck, tagsCheck, tagPanelCheck, baseIconsCheck })
                displayIcons.Children.Add(check);

            // Соответствие конфигураций и значков (issue #231)
            var configIconRules = _viewModel.ConfigurationIconRules
                .Select(r => new ConfigurationIconRule { Pattern = r.Pattern, Icon = r.Icon, Color = r.Color })
                .ToList();
            var rulesCard = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 12, 0, 0)
            };
            ThemeBrushes.Bind(rulesCard, Border.BackgroundProperty, "CardBackgroundBrush");
            ThemeBrushes.Bind(rulesCard, Border.BorderBrushProperty, "BorderBrushColor");
            var rulesStack = new StackPanel { Spacing = 8 };
            var rulesTitle = new TextBlock
            {
                Text = LocalizationManager.T("Settings.ConfigIconRules.Title"),
                FontWeight = FontWeight.SemiBold,
                FontSize = 13
            };
            ThemeBrushes.Bind(rulesTitle, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            rulesStack.Children.Add(rulesTitle);
            rulesStack.Children.Add(Hint(LocalizationManager.T("Settings.ConfigIconRules.Hint"), bottom: 2));

            var rulePatternInput = new AutoCompleteBox
            {
                Watermark = LocalizationManager.T("Settings.ConfigIconRules.PatternPlaceholder"),
                ItemsSource = _viewModel.GetKnownConfigurationNames(),
                FilterMode = AutoCompleteFilterMode.Contains,
                MinimumPrefixLength = 0,
                MinWidth = 150
            };
            var iconItems = CardIconResolver.Catalog
                .Select(o => new KeyValuePair<string, string>(o.Key, LocalizationManager.T(o.LabelKey)))
                .ToList();
            var ruleIconCombo = new ComboBox
            {
                ItemsSource = iconItems.Select(x => x.Value).ToList(),
                SelectedIndex = 0,
                Width = 145
            };
            var colorItems = CardIconResolver.ColorPresets
                .Select(c => new KeyValuePair<string, string>(c.Hex, LocalizationManager.T(c.LabelKey)))
                .ToList();
            var ruleColorCombo = new ComboBox
            {
                ItemsSource = colorItems.Select(x => x.Value).ToList(),
                SelectedIndex = 0,
                Width = 120
            };
            var addRuleBtn = new Button
            {
                Content = LocalizationManager.T("Settings.ConfigIconRules.Add"),
                Padding = new Thickness(10, 4)
            };
            addRuleBtn.Styled(Themes.ControlThemes.SecondaryButton);

            var addRuleRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,8,Auto,8,Auto,8,Auto")
            };
            Grid.SetColumn(rulePatternInput, 0);
            Grid.SetColumn(ruleIconCombo, 2);
            Grid.SetColumn(ruleColorCombo, 4);
            Grid.SetColumn(addRuleBtn, 6);
            addRuleRow.Children.Add(rulePatternInput);
            addRuleRow.Children.Add(ruleIconCombo);
            addRuleRow.Children.Add(ruleColorCombo);
            addRuleRow.Children.Add(addRuleBtn);
            rulesStack.Children.Add(addRuleRow);

            var rulesListPanel = new StackPanel { Spacing = 4 };
            void RenderAvaloniaConfigIconRules()
            {
                rulesListPanel.Children.Clear();
                if (configIconRules.Count == 0)
                {
                    rulesListPanel.Children.Add(Hint(LocalizationManager.T("Settings.ConfigIconRules.Empty"), bottom: 0));
                    return;
                }

                var isDark = Workspace1C.Themes.ThemeManager.CurrentFullTheme.IsDark;
                for (var i = 0; i < configIconRules.Count; i++)
                {
                    var idx = i;
                    var rule = configIconRules[i];
                    var desc = CardIconResolver.FindByKey(rule.Icon) ?? CardIconResolver.Catalog[0].Descriptor;
                    if (!string.IsNullOrWhiteSpace(rule.Color))
                        desc = CardIconResolver.ApplyCustomColor(desc, rule.Color);

                    var bgHex = isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex;
                    var fgHex = isDark ? desc.DarkForegroundHex : desc.LightForegroundHex;

                    var rowGrid = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto")
                    };
                    var badge = new Border
                    {
                        Width = 22,
                        Height = 22,
                        CornerRadius = new CornerRadius(5),
                        Margin = new Thickness(0, 0, 8, 0),
                        Background = Avalonia.Media.Brush.Parse(bgHex),
                        Child = new Viewbox
                        {
                            Width = 14,
                            Height = 14,
                            Child = new Avalonia.Controls.Shapes.Path
                            {
                                Data = Avalonia.Media.Geometry.Parse(desc.SvgPathData),
                                Fill = Avalonia.Media.Brush.Parse(fgHex)
                            }
                        }
                    };
                    Grid.SetColumn(badge, 0);

                    var patternTb = new TextBlock
                    {
                        Text = rule.Pattern,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = FontWeight.Medium,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    ThemeBrushes.Bind(patternTb, TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    Grid.SetColumn(patternTb, 1);

                    var iconOpt = CardIconResolver.Catalog.FirstOrDefault(o => string.Equals(o.Key, rule.Icon, StringComparison.OrdinalIgnoreCase));
                    var metaTb = new TextBlock
                    {
                        Text = iconOpt is not null ? LocalizationManager.T(iconOpt.LabelKey) : rule.Icon,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontSize = 11.5,
                        Margin = new Thickness(8, 0, 8, 0)
                    };
                    ThemeBrushes.Bind(metaTb, TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    Grid.SetColumn(metaTb, 2);

                    var delBtn = new Button
                    {
                        Content = "×",
                        Width = 24,
                        Height = 24,
                        Padding = new Thickness(0)
                    };
                    delBtn.Styled(Themes.ControlThemes.SecondaryButton);
                    ToolTip.SetTip(delBtn, LocalizationManager.T("Settings.ConfigIconRules.RemoveTooltip"));
                    delBtn.Click += (_, _) =>
                    {
                        if (idx >= 0 && idx < configIconRules.Count)
                        {
                            configIconRules.RemoveAt(idx);
                            RenderAvaloniaConfigIconRules();
                        }
                    };
                    Grid.SetColumn(delBtn, 3);

                    rowGrid.Children.Add(badge);
                    rowGrid.Children.Add(patternTb);
                    rowGrid.Children.Add(metaTb);
                    rowGrid.Children.Add(delBtn);
                    rulesListPanel.Children.Add(rowGrid);
                }
            }

            addRuleBtn.Click += (_, _) =>
            {
                var pattern = (rulePatternInput.Text ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(pattern))
                    return;
                var iconKey = ruleIconCombo.SelectedIndex >= 0 && ruleIconCombo.SelectedIndex < iconItems.Count
                    ? iconItems[ruleIconCombo.SelectedIndex].Key
                    : "accounting";
                var colorHex = ruleColorCombo.SelectedIndex >= 0 && ruleColorCombo.SelectedIndex < colorItems.Count
                    ? colorItems[ruleColorCombo.SelectedIndex].Key
                    : string.Empty;
                var existing = configIconRules.FindIndex(r => string.Equals(r.Pattern, pattern, StringComparison.OrdinalIgnoreCase));
                var nextRule = new ConfigurationIconRule { Pattern = pattern, Icon = iconKey, Color = colorHex };
                if (existing >= 0)
                    configIconRules[existing] = nextRule;
                else
                    configIconRules.Add(nextRule);
                rulePatternInput.Text = string.Empty;
                RenderAvaloniaConfigIconRules();
            };

            RenderAvaloniaConfigIconRules();
            rulesStack.Children.Add(rulesListPanel);
            rulesCard.Child = rulesStack;
            displayIcons.Children.Add(rulesCard);

            // Видимость и порядок колонок редактируются в одном списке: у каждой
            // строки есть флажок видимости, а порядок задаётся кнопками «Вверх»/«Вниз»
            // по выбранной строке. Так не нужно держать две раздельные группы настроек.
            displayColumns.Children.Add(Hint(LocalizationManager.T("Settings.Columns.Description"), bottom: 10));
            // Заголовок порядка колонок и его пояснение по числам разметки
            // (SettingsWindow.xaml:544-548).
            var orderTitle = GroupTitle(LocalizationManager.T("Settings.Columns.OrderTitle"));
            orderTitle.FontSize = ThemeManager.FontSizeSubtitle;
            orderTitle.Margin = new Thickness(0, 12, 0, 4);
            displayColumns.Children.Add(orderTitle);
            displayColumns.Children.Add(Hint(LocalizationManager.T("Settings.Columns.OrderHint"), bottom: 10));

            static string ColumnOrderLabel(string key) => LocalizationManager.T(key switch
            {
                "Version" => "Column.Version",
                "Configuration" => "Column.Configuration",
                "ConfigurationVersion" => "Column.ConfigurationVersion",
                "LaunchMode" => "Column.LaunchMode",
                "ServerBase" => "Column.ServerBase",
                "LastLaunch" => "Column.LastLaunch",
                "Size" => "Column.Size",
                "Modified" => "Column.Modified",
                "LastBackup" => "Column.LastBackup",
                "Actions" => "Column.Actions",
                "FavoriteSlot" => "Column.FavoriteSlot",
                _ => "Column.Name"
            });

            bool ColumnVisible(string key) => key switch
            {
                "Version" => _viewModel.ShowVersionColumn,
                "Configuration" => _viewModel.ShowConfigurationColumn,
                "ConfigurationVersion" => _viewModel.ShowConfigurationVersionColumn,
                "LaunchMode" => _viewModel.ShowLaunchModeColumn,
                "ServerBase" => _viewModel.ShowServerColumn,
                "LastLaunch" => _viewModel.ShowLastLaunchColumn,
                "Size" => _viewModel.ShowSizeColumn,
                "Modified" => _viewModel.ShowModifiedColumn,
                "LastBackup" => _viewModel.ShowLastBackupColumn,
                "Actions" => _viewModel.ShowActionsColumn,
                "FavoriteSlot" => _viewModel.ShowFavoriteSlotColumn,
                _ => true
            };

            var orderItems = new ObservableCollection<ColumnOrderItem>(
                _viewModel.ColumnOrderKeys.Select(k => new ColumnOrderItem(k, ColumnOrderLabel(k), ColumnVisible(k), IconHelper.ColumnIconKey(k))));
            var orderList = new ListBox
            {
                ItemsSource = orderItems,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                MinHeight = UiMetrics.Scaled(180),
                MaxHeight = UiMetrics.Scaled(240),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                // Каждая строка — флажок видимости с именем колонки; переключение
                // правит только видимость, порядок меняется кнопками ниже. Иконка
                // колонки совпадает с иконкой заголовка списка баз.
                ItemTemplate = new FuncDataTemplate<ColumnOrderItem>((item, _) =>
                {
                    // Переработка контейнеров виртуализацией строит шаблон с null:
                    // ClearContainerForItemOverride сбрасывает Content, и ContentPresenter
                    // зовёт шаблон ещё раз уже без данных.
                    if (item is null)
                        return new Control();

                    var content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    // Размер значка из разметки (SettingsWindow.xaml:577).
                    content.Children.Add(IconHelper.MakeIcon(item.IconKey, 16, "TextSecondaryBrush"));
                    var label = new TextBlock
                    {
                        Text = item.Display,
                        VerticalAlignment = VerticalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    Themes.ThemeBrushes.Bind(label, TextBlock.ForegroundProperty, "TextPrimaryBrush");
                    content.Children.Add(label);
                    ToolTip.SetTip(content, LocalizationManager.T("Settings.Columns.RowSelectHint"));

                    // Пилюля-переключатель стиля ColumnVisibilitySwitch разметки
                    // (SettingsWindow.xaml:31): дорожка без подписи.
                    var check = new ToggleButton();
                    check.Styled(ControlThemes.ColumnVisibilitySwitch);
                    check.Bind(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty,
                        new Avalonia.Data.Binding(nameof(ColumnOrderItem.Visible))
                        { Mode = Avalonia.Data.BindingMode.TwoWay });

                    var row = new Grid { Margin = new Thickness(4, 3) };
                    row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
                    row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                    Grid.SetColumn(content, 0);
                    Grid.SetColumn(check, 1);
                    row.Children.Add(content);
                    row.Children.Add(check);
                    return row;
                })
            };
            // Колонка «Название» закреплена и всегда первая, её тумблер неактивен.
            // В разметке WPF она стоит отдельной строкой над списком, за ней
            // разделитель, и всё вместе лежит в карточке.
            var nameRowContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };
            // Значок закреплённой строки «Название» акцентно-синий, как в разметке
            // (SettingsWindow.xaml:556), и того же размера 16.
            nameRowContent.Children.Add(IconHelper.MakeIcon(IconHelper.ColumnIconKey("Name"), 16,
                Themes.ThemeBrushes.Get("InfoBrush", "#0EA5E9")));
            var nameRowLabel = new TextBlock
            {
                Text = LocalizationManager.T("Column.Name"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Themes.ThemeBrushes.Bind(nameRowLabel, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            nameRowContent.Children.Add(nameRowLabel);

            var nameRow = new Grid { Margin = new Thickness(4, 3) };
            nameRow.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            nameRow.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            // Строка «Название» закреплена: переключатель показан отмеченным
            // и недоступен, стиль тот же (SettingsWindow.xaml:554).
            var nameRowSwitch = new ToggleButton
            {
                IsChecked = true,
                IsEnabled = false
            };
            nameRowSwitch.Styled(ControlThemes.ColumnVisibilitySwitch);
            Grid.SetColumn(nameRowContent, 0);
            Grid.SetColumn(nameRowSwitch, 1);
            nameRow.Children.Add(nameRowContent);
            nameRow.Children.Add(nameRowSwitch);

            var orderCard = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6)
            };
            Themes.ThemeBrushes.Bind(orderCard, Border.BackgroundProperty, "CardBackgroundBrush");
            Themes.ThemeBrushes.Bind(orderCard, Border.BorderBrushProperty, "BorderColorBrush");
            var orderCardBody = new StackPanel();
            orderCardBody.Children.Add(nameRow);
            orderCardBody.Children.Add(new Separator { Margin = new Thickness(0, 2, 0, 4) });
            orderCardBody.Children.Add(orderList);
            orderCard.Child = orderCardBody;

            // Список колонок и кнопки перестановки справа — та же сетка, что
            // во вкладке «Клавиши» для избранного: список по ширине, справа
            // узкая колонка с вертикально расположенными кнопками «Вверх»/«Вниз».
            var orderGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            orderGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            orderGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(orderCard, 0);
            orderGrid.Children.Add(orderCard);

            var orderButtons = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Spacing = 6,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            var moveUp = new Button { Content = "\u2191", IsEnabled = false };
            ToolTip.SetTip(moveUp, LocalizationManager.T("Settings.Columns.MoveUpTooltip"));
            var moveDown = new Button { Content = "\u2193", IsEnabled = false };
            ToolTip.SetTip(moveDown, LocalizationManager.T("Settings.Columns.MoveDownTooltip"));
            void UpdateOrderButtons()
            {
                var idx = orderList.SelectedIndex;
                moveUp.IsEnabled = idx > 0;
                moveDown.IsEnabled = idx >= 0 && idx < orderItems.Count - 1;
            }
            // В разметке у этого списка свой ItemContainerStyle без BasedOn
            // (SettingsWindow.xaml:565-570), то есть тема строки там отключена и
            // работает штатный контейнер WPF. Дословно повторить это нельзя:
            // штатный контейнер Avalonia красит выбранную строку акцентом,
            // и замер даёт оранжевый 210,151,12 против синего 32,69,97 на снимке
            // Windows, тогда как ModernListBoxItem даёт 30,58,95. Механизм
            // расходится, вид совпадает, поэтому тема оставлена.
            // Отступы контейнера строки из разметки (SettingsWindow.xaml:566-570):
            // у штатной темы Avalonia они заметно больше, и карточка растёт.
            orderList.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
            {
                Setters =
                {
                    new Setter(ListBoxItem.PaddingProperty, new Thickness(4, 2)),
                    new Setter(ListBoxItem.MinHeightProperty, 0d),
                    new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
                }
            });
            orderList.SelectionChanged += (_, _) => UpdateOrderButtons();

            moveUp.Click += (_, _) =>
            {
                var idx = orderList.SelectedIndex;
                if (idx <= 0) return;
                orderItems.Move(idx, idx - 1);
                orderList.SelectedIndex = idx - 1;
                UpdateOrderButtons();
            };
            moveDown.Click += (_, _) =>
            {
                var idx = orderList.SelectedIndex;
                if (idx < 0 || idx >= orderItems.Count - 1) return;
                orderItems.Move(idx, idx + 1);
                orderList.SelectedIndex = idx + 1;
                UpdateOrderButtons();
            };
            orderButtons.Children.Add(moveUp);
            orderButtons.Children.Add(moveDown);
            Grid.SetColumn(orderButtons, 1);
            orderGrid.Children.Add(orderButtons);
            displayColumns.Children.Add(orderGrid);

            // «Действия только при наведении» (issue #128): кнопки колонки
            // «Действия» в строке базы показываются только под курсором;
            // кнопка-чип запущенного режима (Конфигуратор/Предприятие) видна
            // без наведения, пока процесс работает.
            var actionsHoverOnlyCheck = DisplayCheck(
                "Settings.Columns.ActionsHoverOnly", _viewModel.ActionsHoverOnly,
                "IconPlay", "@WarningBrush");
            displayColumns.Children.Add(actionsHoverOnlyCheck);
            displayColumns.Children.Add(Hint(LocalizationManager.T("Settings.Columns.ActionsHoverOnlyHint"), bottom: 12));

            // Линии сетки списка баз (issue #130): горизонтальные — между строками,
            // вертикальные — между столбцами, включая заголовок. «Зебра» не включается.
            var showHorizontalGridLinesCheck = DisplayCheck(
                "Settings.Columns.ShowHorizontalGridLines", _viewModel.ShowHorizontalGridLines,
                iconKey: null, iconColor: null);
            displayColumns.Children.Add(showHorizontalGridLinesCheck);
            var showVerticalGridLinesCheck = DisplayCheck(
                "Settings.Columns.ShowVerticalGridLines", _viewModel.ShowVerticalGridLines,
                iconKey: null, iconColor: null);
            displayColumns.Children.Add(showVerticalGridLinesCheck);
            displayColumns.Children.Add(Hint(LocalizationManager.T("Settings.Columns.GridLinesHint"), bottom: 12));

            // Фиксация заголовков групп при прокрутке (issue #243).
            var stickyGroupHeadersCheck = DisplayCheck(
                "Settings.Columns.StickyGroupHeaders", _viewModel.StickyGroupHeaders,
                iconKey: null, iconColor: null);
            displayColumns.Children.Add(stickyGroupHeadersCheck);
            displayColumns.Children.Add(Hint(LocalizationManager.T("Settings.Columns.StickyGroupHeadersHint"), bottom: 12));

            displayPanels.Children.Add(Hint(LocalizationManager.T("Settings.Panels.Description"), bottom: 10));
            var rightPanelCheck = DisplayCheck("Settings.Panels.RightPanelDetails", _viewModel.ShowRightPanelDetails, "IconPageLayoutSidebarRight", "@InfoBrush");
            var sessionPanelCheck = DisplayCheck("Settings.Panels.SessionLaunchPanel", _viewModel.ShowSessionLaunchPanel, "IconMonitor", "@PurpleAccentBrush");
            var groupByGroupCheck = DisplayCheck("Settings.Panels.GroupByGroups", _viewModel.GroupByGroup, "IconFolderMultiple", "@InfoBrush");
            // Системный заголовок окна вместо собственного безрамкового (issue #152).
            var systemTitleBarCheck = DisplayCheck("Settings.SystemTitleBar", _viewModel.UseSystemTitleBar, "IconMonitoring", "@PurpleAccentBrush");
            // Режим списка «только избранные» тот же, что переключается кнопкой
            // в главном окне: флажок и кнопка меняют одно значение.
            var favoritesOnlyCheck = DisplayCheck("Settings.Panels.ShowFavoritesOnly", _viewModel.IsListModeFavorites, "IconStarCircle", "@WarningBrush");
            var emptyGroupsCheck = DisplayCheck("Settings.Panels.ShowEmptyGroups", _viewModel.ShowEmptyGroups, "IconFolderOutline", "@InfoBrush");

            // Пояснения под переключателями стоят там же, где в разметке WPF
            // (SettingsWindow.xaml:628): у правой панели, у блока сессии
            // и у пустых групп. Ключи для них были в локализации, но не
            // использовались нигде.
            displayPanels.Children.Add(rightPanelCheck);
            var hintRightPanelDetailsHint = Hint(LocalizationManager.T("Settings.Panels.RightPanelDetailsHint"), bottom: 12);
            // Пояснение под переключателем сдвинуто на ширину переключателя
            // (SettingsWindow.xaml:636).
            hintRightPanelDetailsHint.Margin = new Thickness(24, 0, 0, 12);
            displayPanels.Children.Add(hintRightPanelDetailsHint);
            displayPanels.Children.Add(sessionPanelCheck);
            var hintSessionLaunchPanelHint = Hint(LocalizationManager.T("Settings.Panels.SessionLaunchPanelHint"), bottom: 12);
            // Пояснение под переключателем сдвинуто на ширину переключателя
            // (SettingsWindow.xaml:636).
            hintSessionLaunchPanelHint.Margin = new Thickness(24, 0, 0, 12);
            displayPanels.Children.Add(hintSessionLaunchPanelHint);
            displayPanels.Children.Add(groupByGroupCheck);
            // Пояснение к переключателю системного заголовка (issue #152).
            displayPanels.Children.Add(systemTitleBarCheck);
            displayPanels.Children.Add(favoritesOnlyCheck);
            displayPanels.Children.Add(emptyGroupsCheck);
            var hintShowEmptyGroupsHint = Hint(LocalizationManager.T("Settings.Panels.ShowEmptyGroupsHint"), bottom: 12);
            // Пояснение под переключателем сдвинуто на ширину переключателя
            // (SettingsWindow.xaml:636).
            hintShowEmptyGroupsHint.Margin = new Thickness(24, 0, 0, 12);
            displayPanels.Children.Add(hintShowEmptyGroupsHint);

            // ---- Заголовок окна (issue #28): дополнение заголовка шаблоном с переменными. ----
            displayPanels.Children.Add(GroupTitle(LocalizationManager.T("Settings.Display.TitleSuffix")));

            var titleSuffixEnabledCheck = DisplayCheck(
                "Settings.Display.TitleSuffixEnabled", _viewModel.TitleSuffixEnabled,
                iconKey: null, iconColor: null);
            displayPanels.Children.Add(titleSuffixEnabledCheck);

            var titleSuffixRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Margin = new Thickness(0, 6, 0, 4)
            };
            titleSuffixRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.Display.TitleSuffixTemplate"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var titleSuffixTemplateBox = new TextBox
            {
                Text = _viewModel.TitleSuffixTemplate,
                MinWidth = 260,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernTextBox);
            titleSuffixRow.Children.Add(titleSuffixTemplateBox);
            displayPanels.Children.Add(titleSuffixRow);

            var titleSuffixPreview = new TextBlock
            {
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
            ThemeBrushes.Bind(titleSuffixPreview, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            displayPanels.Children.Add(titleSuffixPreview);
            displayPanels.Children.Add(Hint(LocalizationManager.T("Settings.Display.TitleSuffixHints"), bottom: 4));

            // Токены-подсказки: клик вставляет токен в поле шаблона.
            var titleSuffixTokens = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var token in Workspace1C.Services.TitleSuffixResolver.Tokens)
            {
                var tokenButton = new Button
                {
                    Content = token,
                    FontSize = 11,
                    Padding = new Thickness(6, 2),
                    Margin = new Thickness(0, 0, 4, 4)
                };
                tokenButton.Click += (_, _) =>
                {
                    titleSuffixTemplateBox.Text = (titleSuffixTemplateBox.Text ?? string.Empty) + token;
                    UpdateAvaloniaTitleSuffixPreview(titleSuffixTemplateBox, titleSuffixPreview);
                };
                titleSuffixTokens.Children.Add(tokenButton);
            }
            displayPanels.Children.Add(titleSuffixTokens);

            void UpdateAvaloniaTitleSuffixPreview(TextBox box, TextBlock preview)
            {
                // %app_user% — имя активной учётной записи (issue #164).
                var appUser = AppServices.TryGetService<Workspace1C.Services.IProfileService>()?.CurrentProfile?.Name;
                var resolved = Workspace1C.Services.TitleSuffixResolver.Resolve(box.Text ?? string.Empty, appUser);
                preview.Text = string.Format(
                    LocalizationManager.T("Settings.Display.TitleSuffixPreviewFormat"),
                    resolved.Length == 0
                        ? LocalizationManager.T("Settings.Display.TitleSuffixPreviewEmpty")
                        : resolved);
            }

            titleSuffixTemplateBox.GetObservable(TextBox.TextProperty)
                .Subscribe(new SettingsObserver<string?>(_ => UpdateAvaloniaTitleSuffixPreview(titleSuffixTemplateBox, titleSuffixPreview)));
            UpdateAvaloniaTitleSuffixPreview(titleSuffixTemplateBox, titleSuffixPreview);

            displayStatus.Children.Add(Hint(LocalizationManager.T("Settings.Status.Description"), bottom: 10));
            var statusPathCheck = DisplayCheck("Settings.Status.ConnectionPath", _viewModel.StatusShowConnectionPath, "IconFolderOutline", "@InfoBrush");
            var statusPortCheck = DisplayCheck("Settings.Status.Port", _viewModel.StatusShowPort, "IconLan", "@PurpleAccentBrush");
            var statusArchCheck = DisplayCheck("Settings.Status.Architecture", _viewModel.StatusShowArchitecture, "IconChip", "@PurpleAccentBrush");
            var statusVersionCheck = DisplayCheck("Column.Version", _viewModel.StatusShowPlatformVersion, "IconCubeOutline", "@PurpleAccentBrush");
            var statusLaunchModeCheck = DisplayCheck("Column.LaunchMode", _viewModel.StatusShowLaunchMode, "IconPlayCircleOutline", "@SuccessBrush");
            var statusClientTypeCheck = DisplayCheck("Settings.Status.ClientType", _viewModel.StatusShowClientType, "IconMonitor", "@PinkAccentBrush");
            var statusConnectionTypeCheck = DisplayCheck("Settings.Status.ConnectionType", _viewModel.StatusShowConnectionType, "IconDatabase", "@PurpleAccentBrush");
            var statusUserCheck = DisplayCheck("Settings.Status.User", _viewModel.StatusShowUser, "IconAccount", "@TextSecondaryBrush");
            var statusIdCheck = DisplayCheck("Settings.Status.Id", _viewModel.StatusShowId, "IconIdentifier", "@InfoBrush");
            foreach (var check in new[]
            {
                statusPathCheck, statusPortCheck, statusArchCheck, statusVersionCheck, statusLaunchModeCheck,
                statusClientTypeCheck, statusConnectionTypeCheck, statusUserCheck, statusIdCheck
            })
                displayStatus.Children.Add(check);

            // Подвкладка «Шрифт»: область интерфейса, семейство, размер, начертание,
            // образец и кнопка предпросмотра. Состав и порядок из SettingsWindow.xaml:752.
            var editedFonts = new Dictionary<string, ElementFontSettings>();
            foreach (var kv in _viewModel.ElementFonts)
                editedFonts[kv.Key] = kv.Value?.Clone() ?? new ElementFontSettings();
            if (!editedFonts.ContainsKey(ThemeManager.FontDefault))
                editedFonts[ThemeManager.FontDefault] = new ElementFontSettings
                {
                    FontFamily = _viewModel.FontFamily,
                    FontSize = _viewModel.FontSize,
                    FontWeight = _viewModel.FontWeight,
                    FontStyle = _viewModel.FontStyle
                };

            displayFont.Children.Add(Hint(LocalizationManager.T("Settings.Font.Description"), bottom: 12));
            var fontElementLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Font.Element"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            Themes.ThemeBrushes.Bind(fontElementLabel, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            displayFont.Children.Add(fontElementLabel);

            // Числа из разметки (SettingsWindow.xaml:717): список области шрифта
            // высотой 34 с нижним отступом 12.
            var fontScopeBox = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 34,
                Margin = new Thickness(0, 0, 0, 12)
            };
            foreach (var key in ThemeManager.AllFontScopes)
                fontScopeBox.Items.Add(new FontScopeItem(key));
            fontScopeBox.SelectedIndex = 0;
            displayFont.Children.Add(fontScopeBox);

            var fontGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            fontGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { MinWidth = 150 });
            fontGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            for (var i = 0; i < 3; i++)
                fontGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            // Поле семейства редактируемое (issue #329): системные шрифты можно и ввести
            // вручную, и выбрать; поведение как у WPF-версии (IsEditable=True).
            var fontFamilyBox = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 34,
                Margin = new Thickness(0, 0, 0, 8),
                IsEditable = true
            };
            // Первыми идут те же десять имён, что и у автора
            // (Views/SettingsWindow.Fonts.cs:53-60): настройка, сделанная
            // на Windows, должна открываться на Linux своим же значением.
            var authorFamilies = new[]
            {
                "Segoe UI", "Arial", "Calibri", "Tahoma", "Verdana",
                "Trebuchet MS", "Georgia", "Times New Roman", "Courier New", "Consolas"
            };
            foreach (var family in authorFamilies)
                fontFamilyBox.Items.Add(family);
            // Дальше установленные в системе. Без них список на Linux наполовину
            // мёртвый: четырёх имён автора здесь нет, а Skia подставляет вместо
            // них Noto Sans молча, без исключения и без записи в журнал, поэтому
            // выбор такого имени внешне не менял ничего.
            foreach (var family in InstalledFontFamilies(authorFamilies))
                fontFamilyBox.Items.Add(family);

            // Размер можно и выбрать из списка, и набрать руками: в разметке WPF
            // у этого списка стоит IsEditable, и в Avalonia он тоже есть.
            // Текст редактируемого поля центрируем по вертикали: без этого при
            // фиксированной высоте число прижимается к верху/низу (issue #216).
            var fontSizeBox = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 34,
                Margin = new Thickness(0, 0, 0, 8),
                IsEditable = true,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            // VerticalContentAlignment у ComboBox выравнивает только содержимое
            // в режиме «выбранное значение» (SelectionBoxItem). В редактируемом
            // режиме число рисует вложенный TextBox — часть шаблона
            // PART_EditableText, и у него собственное вертикальное выравнивание,
            // которое по умолчанию прижимает текст к краю (issue #216).
            // Стили-селекторы здесь не помогают: шаблонная часть не является
            // логическим потомком ComboBox, поэтому ни OfType/Descendant,
            // ни прежний селектор по WPF-имени PART_EditableTextBox не сработали
            // (фиксы 0.3.7.5 и 0.3.7.11). Надёжный способ — дождаться материализации
            // шаблона (TemplateApplied) и выставить выравнивание прямо на найденной
            // части как локальное значение: приоритет локального значения выше,
            // чем у темы и стилей, поэтому тема его не перекроет.
            fontSizeBox.TemplateApplied += (_, e) =>
            {
                if (e.NameScope.Find("PART_EditableText") is TextBox edit)
                {
                    edit.VerticalContentAlignment = VerticalAlignment.Center;
                    // Вертикальный отступ Fluent-шаблона уводит число вниз при
                    // фиксированной высоте поля: обнуляем его, сохраняя боковые.
                    edit.Padding = new Thickness(edit.Padding.Left, 0, edit.Padding.Right, 0);
                }
            };
            foreach (var size in new double[]
            {
                8, 9, 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24,
                26, 28, 32, 36, 40, 48, 56, 64, 72
            })
                fontSizeBox.Items.Add(size);

            var fontFaceBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Height = 34 };
            foreach (var face in FontFaces)
                fontFaceBox.Items.Add(face);

            void AddFontRow(int row, string labelKey, Control editor)
            {
                var label = new TextBlock
                {
                    Text = LocalizationManager.T(labelKey),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, row < 2 ? 8 : 0)
                };
                Grid.SetRow(label, row);
                Grid.SetColumn(label, 0);
                Grid.SetRow(editor, row);
                Grid.SetColumn(editor, 1);
                fontGrid.Children.Add(label);
                fontGrid.Children.Add(editor);
            }

            AddFontRow(0, "Settings.Font.Family", fontFamilyBox);
            AddFontRow(1, "Settings.Font.Size", fontSizeBox);
            AddFontRow(2, "Settings.Font.Style", fontFaceBox);
            displayFont.Children.Add(fontGrid);

            var fontPreview = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Font.Preview"),
                TextWrapping = TextWrapping.Wrap
            };
            Themes.ThemeBrushes.Bind(fontPreview, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            var fontPreviewCard = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = fontPreview
            };
            Themes.ThemeBrushes.Bind(fontPreviewCard, Border.BackgroundProperty, "CardBackgroundBrush");
            Themes.ThemeBrushes.Bind(fontPreviewCard, Border.BorderBrushProperty, "BorderColorBrush");
            displayFont.Children.Add(fontPreviewCard);

            var fontApplyContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            // Кнопка «Применить» — акцентная (ModernButton): текст и значок берут
            // TextOnAccentBrush, который ThemeManager пересчитывает по WCAG для акцента
            // темы (аудит UI P0-1; ButtonTextBrush на синем #2563EB давал лишь 4.05:1).
            fontApplyContent.Children.Add(IconHelper.MakeIcon("IconFormatFont", UiMetrics.Scaled(16), "TextOnAccentBrush"));
            var fontApplyLabel = new TextBlock
            {
                Text = LocalizationManager.T("Common.Apply"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Themes.ThemeBrushes.Bind(fontApplyLabel, TextBlock.ForegroundProperty, "TextOnAccentBrush");
            fontApplyContent.Children.Add(fontApplyLabel);
            var fontApply = new Button
            {
                Content = fontApplyContent,
                Padding = new Thickness(12, 6),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            // Тема кнопки целиком, а не только цвета: у автора здесь акцентная
            // кнопка с минимальной высотой и скруглением (SettingsWindow.xaml:800).
            fontApply.Styled(ControlThemes.PrimaryButton);
            ToolTip.SetTip(fontApply, LocalizationManager.T("Settings.Font.ApplyTooltip"));
            displayFont.Children.Add(fontApply);

            // Правки живут в editedFonts: переключение области их не теряет,
            // а «Сохранить» пишет весь набор разом.
            var suppressFontLoad = false;

            void StoreFontScope()
            {
                if (suppressFontLoad || fontScopeBox.SelectedItem is not FontScopeItem scope)
                    return;
                // Пока поля не заполнены загрузкой области, писать нечего:
                // иначе в набор уйдут значения по умолчанию вместо сохранённых.
                if (fontFamilyBox.SelectedItem is null && fontFaceBox.SelectedItem is null)
                    return;
                var face = fontFaceBox.SelectedItem as FontFaceItem ?? FontFaces[0];
                editedFonts[scope.Key] = new ElementFontSettings
                {
                    // Сохраняем введённый текст, а не SelectedItem: набранное вручную имя
                    // шрифта не должно молча сбрасываться на шрифт по умолчанию (issue #329).
                    FontFamily = FontFamilyResolver.Resolve(fontFamilyBox.Text, ThemeManager.DefaultFontFamily),
                    FontSize = SelectedFontSize(),
                    FontWeight = face.Weight,
                    FontStyle = face.Style
                };
                UpdateFontPreview();
            }

            void UpdateFontPreview()
            {
                var face = fontFaceBox.SelectedItem as FontFaceItem ?? FontFaces[0];
                fontPreview.FontFamily = new FontFamily(
                    FontFamilyResolver.Resolve(fontFamilyBox.Text, ThemeManager.DefaultFontFamily));
                fontPreview.FontSize = SelectedFontSize();
                fontPreview.FontWeight = string.Equals(face.Weight, "Bold", StringComparison.OrdinalIgnoreCase)
                    ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.Normal;
                fontPreview.FontStyle = string.Equals(face.Style, "Italic", StringComparison.OrdinalIgnoreCase)
                    ? Avalonia.Media.FontStyle.Italic : Avalonia.Media.FontStyle.Normal;
            }

            void LoadFontScope()
            {
                if (fontScopeBox.SelectedItem is not FontScopeItem scope)
                    return;
                if (!editedFonts.TryGetValue(scope.Key, out var fs) || fs is null)
                    fs = editedFonts.TryGetValue(ThemeManager.FontDefault, out var def) && def is not null
                        ? def.Clone()
                        : new ElementFontSettings();

                suppressFontLoad = true;
                var known = fontFamilyBox.Items.OfType<string>()
                    .FirstOrDefault(f => string.Equals(f, fs.FontFamily, StringComparison.OrdinalIgnoreCase));
                if (known is null && !string.IsNullOrWhiteSpace(fs.FontFamily))
                {
                    // Сохранённое семейство дописывается в список, а не подменяется
                    // умолчанием: перечислены десять шрифтов Windows, и любой
                    // системный шрифт Linux иначе потерялся бы при первом сохранении.
                    fontFamilyBox.Items.Insert(0, fs.FontFamily);
                }
                // Редактируемое поле: сохранённое семейство показываем текстом,
                // даже если его нет в списке установленных (issue #329).
                fontFamilyBox.SelectedItem = known;
                fontFamilyBox.Text = string.IsNullOrWhiteSpace(fs.FontFamily)
                    ? ThemeManager.DefaultFontFamily
                    : fs.FontFamily;
                var listed = fontSizeBox.Items.OfType<double>()
                    .FirstOrDefault(v => Math.Abs(v - fs.FontSize) < 0.01);
                if (listed > 0)
                    fontSizeBox.SelectedItem = listed;
                else
                {
                    // Размер задан вручную и в списке его нет: показываем текстом.
                    fontSizeBox.SelectedItem = null;
                    fontSizeBox.Text = fs.FontSize > 0
                        ? fs.FontSize.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : ThemeManager.DefaultFontSize.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                fontFaceBox.SelectedItem = FontFaces.FirstOrDefault(x =>
                    string.Equals(x.Weight, fs.FontWeight, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Style, fs.FontStyle, StringComparison.OrdinalIgnoreCase)) ?? FontFaces[0];
                suppressFontLoad = false;

                UpdateFontPreview();
            }

            // Набранный руками размер приходит в Text, а не в SelectedItem.
            double SelectedFontSize()
            {
                if (fontSizeBox.SelectedItem is double picked && picked > 0)
                    return picked;
                if (double.TryParse((fontSizeBox.Text ?? string.Empty).Trim().Replace(',', '.'),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var typed)
                    && typed >= 6 && typed <= 96)
                    return typed;
                return ThemeManager.DefaultFontSize;
            }

            fontScopeBox.SelectionChanged += (_, _) => LoadFontScope();
            fontFamilyBox.SelectionChanged += (_, _) => StoreFontScope();
            // Ввод имени шрифта руками меняет Text, а не SelectedItem: следим за текстом,
            // чтобы правка сразу попадала в рабочий набор и в предпросмотр (issue #329).
            fontFamilyBox.GetObservable(ComboBox.TextProperty)
                .Subscribe(new ValueObserver<string?>(_ =>
                {
                    if (!suppressFontLoad)
                        StoreFontScope();
                }));
            fontSizeBox.SelectionChanged += (_, _) => StoreFontScope();
            fontFaceBox.SelectionChanged += (_, _) => StoreFontScope();
            fontApply.Click += (_, _) =>
            {
                StoreFontScope();
                _viewModel.PreviewElementFonts(editedFonts);
                // «Применить» сохраняет сразу: не нужно закрывать окно настроек,
                // чтобы подобрать размер каждого элемента (issue #303). Масштаб
                // строк пересчитывается, так как зависит от области шрифта.
                _viewModel.ApplyListZoom();
                _viewModel.SaveElementFonts(editedFonts);
            };
            // Подписка оформляется до загрузки области, и это важно:
            // GetObservable отдаёт текущее значение прямо при подписке. Пока поля
            // пусты, StoreFontScope выходит сразу, а установки внутри самой
            // загрузки закрыты флагом suppressFontLoad. Если подписаться после
            // загрузки, немедленный вызов запишет в набор показанное значение
            // поверх сохранённого, и «Сохранить» унесёт его в настройки.
            fontSizeBox.GetObservable(ComboBox.TextProperty)
                .Subscribe(new SettingsObserver<string?>(_ => StoreFontScope()));

            LoadFontScope();

            // Раздел «Отображение» разложен по вложенным вкладкам, как в разметке WPF:
            // подвкладки «Значки», «Колонки», «Панели», «Статус» и «Шрифт».
            var displayTabs = new TabControl { Margin = new Thickness(0, 4, 0, 0) };
            displayTabs.Styled(ControlThemes.SettingsSubTabControl);
            _displaySubTabs = displayTabs;
            displayTabs.Items.Add(SubTab("Settings.Subtab.Icons", "Settings.Subtab.IconsTooltip", "IconStarOutline", displayIcons));
            displayTabs.Items.Add(SubTab("Settings.Subtab.Columns", "Settings.Subtab.ColumnsTooltip", "IconViewColumn", displayColumns));
            displayTabs.Items.Add(SubTab("Settings.Subtab.Panels", "Settings.Subtab.PanelsTooltip", "IconPageLayoutSidebarRight", displayPanels));
            displayTabs.Items.Add(SubTab("Settings.Subtab.Status", "Settings.Subtab.StatusTooltip", "IconDockBottom", displayStatus));
            displayTabs.Items.Add(SubTab("Settings.Subtab.Font", "Settings.Subtab.FontTooltip", "IconFormatFont", displayFont));

            var tabDisplay = MainTab("IconEye", "Settings.TabDisplay", displayTabs);
            _displayTab = tabDisplay;

            // ===== Оформление =====
            // Контейнер вкладки — Grid, заполняющий всю доступную высоту, чтобы правая
            // колонка со списком цветов могла прокручиваться внутри оставшейся высоты.
            // Issue #174 (1.0.1.129): внешнее боковое поле вкладки, чтобы карточки
            // и правый предпросмотр стояли на одном правом краю с другими вкладками.
            var appearance = new Grid
            {
                Margin = new Thickness(
                    UiMetrics.SettingsSideInset, UiMetrics.SettingsSideInset,
                    UiMetrics.SettingsSideInset, 0)
            };
            // Две колонки: слева управление схемой и превью, справа список цветов
            // (превью — часть левой колонки под блоком схемы, по варианту 2 из #155).
            var schemeColumn = new StackPanel();
            // Issue #175 (1.0.1.128): группы «Цветового оформления» — такие же
            // карточки с видимой рамкой, как в остальных вкладках (раньше это были
            // только заголовки без границ, и группы сливались с фоном).
            var themeGroupContent = new StackPanel();
            var tintGroupContent = new StackPanel();
            var colorsGroupContent = new StackPanel();

            // Правки идут по копии сохранённой схемы, а не применённой предпросмотром:
            // закрытие окна крестиком не должно оставлять редактор на непринятых цветах.
            editedScheme = _viewModel.ActiveColorScheme.Clone();
            // Какая палитра сейчас редактируется/показывается (светлая или тёмная).
            var previewDark = ThemeManager.CurrentTheme == ThemeManager.DarkThemeName;

            // Живой предпросмотр темы — одно миниатюрное окно, перекрашивается текущей
            // редактируемой палитрой при каждом изменении цветов через RepaintThemePreview.
            _preview = BuildThemePreview();

            // Список схем 280 на 34 с левым полем 10 (SettingsWindow.xaml:829).
            var schemeBox = new ComboBox
            {
                MinWidth = 240,
                Height = 34,
                Margin = new Thickness(10, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var colorsPanel = new StackPanel { Spacing = 2 };
            var schemeNames = new List<string>();
            var suppressSchemeEvent = false;
            Button? renameButton = null;
            Button? deleteButton = null;

            static bool IsBuiltInScheme(string name)
                => string.Equals(name, ColorScheme.CreateLight().Name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ColorScheme.CreateDark().Name, StringComparison.OrdinalIgnoreCase);

            static string SchemeDisplayName(string name)
            {
                if (string.Equals(name, ColorScheme.CreateLight().Name, StringComparison.OrdinalIgnoreCase))
                    return LocalizationManager.T("Theme.Light");
                if (string.Equals(name, ColorScheme.CreateDark().Name, StringComparison.OrdinalIgnoreCase))
                    return LocalizationManager.T("Theme.Dark");
                return name;
            }

            void UpdateSchemeButtons()
            {
                var index = schemeBox.SelectedIndex;
                var builtIn = index >= 0 && index < schemeNames.Count && IsBuiltInScheme(schemeNames[index]);
                if (renameButton is not null)
                    renameButton.IsEnabled = !builtIn;
                if (deleteButton is not null)
                    deleteButton.IsEnabled = !builtIn;
            }

            void ReloadSchemes(string? select = null)
            {
                var target = select ?? editedScheme.Name;
                schemeNames.Clear();
                schemeNames.AddRange(ThemeManager.EnumerateAllSchemes().Select(x => x.Name));
                if (!schemeNames.Any(n => string.Equals(n, target, StringComparison.OrdinalIgnoreCase)))
                    schemeNames.Add(target);

                suppressSchemeEvent = true;
                schemeBox.ItemsSource = schemeNames.Select(SchemeDisplayName).ToList();
                var index = schemeNames.FindIndex(n => string.Equals(n, target, StringComparison.OrdinalIgnoreCase));
                schemeBox.SelectedIndex = index >= 0 ? index : 0;
                suppressSchemeEvent = false;
                UpdateSchemeButtons();
            }

            void RefreshColors()
            {
                colorsPanel.Children.Clear();
                foreach (var (key, label) in Models.ColorScheme.Definitions)
                {
                    var current = editedScheme.PaletteValue(previewDark, key);
                    colorsPanel.Children.Add(ColorRow(editedScheme, previewDark, key, label, current));
                }
                RepaintThemePreview(editedScheme, previewDark);
            }

            bool NameTaken(string name)
                => IsBuiltInScheme(name) || ThemeManager.FindCustomScheme(name) is not null;

            void ReportSchemeFailure(Exception ex)
                => _viewModel.ShowError(string.Format(LocalizationManager.T("Settings.SchemeFailedLinux"), ex.Message));

            string? SelectedSchemeName()
            {
                var index = schemeBox.SelectedIndex;
                return index >= 0 && index < schemeNames.Count ? schemeNames[index] : null;
            }

            schemeBox.SelectionChanged += (_, _) =>
            {
                if (suppressSchemeEvent)
                    return;
                var name = SelectedSchemeName();
                if (name is null)
                    return;
                var scheme = ThemeManager.EnumerateAllSchemes()
                    .FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (scheme is null)
                    return;
                // Правки встроенных тем («Светлая»/«Тёмная») хранятся в активной схеме,
                // а не в EnumerateAllSchemes, которая возвращает «чистые» дефолты
                // (issue #26): если выбранная тема совпадает с активной, берём её
                // сохранённые правки, иначе редактор показывает #FDBF00/#E0A800.
                var active = _viewModel.ActiveColorScheme;
                if (active is not null
                    && string.Equals(active.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    scheme = active;
                }
                editedScheme = scheme.Clone();
                RefreshColors();
                UpdateSchemeButtons();
            };

            ReloadSchemes();
            RefreshColors();
            refreshEditedScheme = () => { ReloadSchemes(editedScheme.Name); RefreshColors(); };
            themeGroupContent.Children.Add(schemeBox);
            themeGroupContent.Children.Add(Hint(LocalizationManager.T("Settings.Theme.Description"), bottom: 10));

            var schemeButtons = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };

            Button SchemeButton(string textKey, string tooltipKey, Action action, bool danger = false)
            {
                // Числа из разметки (SettingsWindow.xaml:843): отступ 10 на 6,
                // поля справа 8 и снизу 4, вторичная тема. Удаление темы —
                // опасное действие: DangerButton (P2-1).
                var button = new Button
                {
                    Content = LocalizationManager.T(textKey),
                    Padding = new Thickness(12, 8),
                    Margin = new Thickness(0, 0, 8, 4)
                };
                button.Styled(danger ? ControlThemes.DangerButton : ControlThemes.SecondaryButton);
                ToolTip.SetTip(button, LocalizationManager.T(tooltipKey));
                button.Click += (_, _) => action();
                schemeButtons.Children.Add(button);
                return button;
            }

            SchemeButton("Common.Apply", "Settings.Theme.ApplyTooltip", () =>
            {
                ThemeManager.ApplyScheme(editedScheme);
                // Общий цвет папок применяется при построении дерева — пересобираем его.
                _viewModel.RebuildTree();
            });

            SchemeButton("Settings.CreateTheme", "Settings.CreateThemeTooltip", () =>
            {
                var name = AskName(LocalizationManager.T("Settings.CreateTheme"),
                    string.Format(LocalizationManager.T("Settings.CopyOf"), editedScheme.Name));
                if (string.IsNullOrWhiteSpace(name))
                    return;
                name = name.Trim();
                if (NameTaken(name))
                {
                    _viewModel.ShowWarning(LocalizationManager.T("Settings.ReservedName"));
                    return;
                }

                var copy = editedScheme.Clone();
                copy.Name = name;
                try
                {
                    ThemeManager.SaveCustomScheme(copy);
                }
                catch (Exception ex)
                {
                    ReportSchemeFailure(ex);
                    return;
                }

                editedScheme = copy;
                // Имя берём после сохранения: при конфликте со встроенной темой оно
                // могло быть изменено (issue #376).
                ReloadSchemes(copy.Name);
                RefreshColors();
            });

            renameButton = SchemeButton("Settings.Rename", "Settings.RenameTooltip", () =>
            {
                var current = SelectedSchemeName();
                if (current is null)
                    return;
                if (IsBuiltInScheme(current))
                {
                    _viewModel.ShowInfo(LocalizationManager.T("Settings.CannotRenameBuiltIn"));
                    return;
                }

                var name = AskName(LocalizationManager.T("Settings.Rename"), current);
                if (string.IsNullOrWhiteSpace(name)
                    || string.Equals(name.Trim(), current, StringComparison.OrdinalIgnoreCase))
                    return;
                name = name.Trim();
                if (NameTaken(name))
                {
                    _viewModel.ShowWarning(LocalizationManager.T("Settings.ReservedName"));
                    return;
                }

                var scheme = ThemeManager.FindCustomScheme(current);
                if (scheme is not null)
                {
                    scheme.Name = name;
                    try
                    {
                        ThemeManager.RenameCustomScheme(scheme, current);
                    }
                    catch (Exception ex)
                    {
                        ReportSchemeFailure(ex);
                        return;
                    }
                }

                // Имя берём после сохранения: при конфликте со встроенной темой оно
                // могло быть изменено (issue #376).
                var resolvedName = scheme?.Name ?? name;
                if (string.Equals(editedScheme.Name, current, StringComparison.OrdinalIgnoreCase))
                    editedScheme.Name = resolvedName;
                ReloadSchemes(resolvedName);
                RefreshColors();
            });

            deleteButton = SchemeButton("Common.Delete", "Settings.DeleteThemeTooltip", () =>
            {
                var current = SelectedSchemeName();
                if (current is null)
                    return;
                if (IsBuiltInScheme(current))
                {
                    _viewModel.ShowInfo(LocalizationManager.T("Settings.CannotDeleteBuiltIn"));
                    return;
                }
                if (!_viewModel.Confirm(string.Format(LocalizationManager.T("Settings.DeleteThemeConfirm"), current)))
                    return;

                try
                {
                    ThemeManager.DeleteCustomScheme(current);
                }
                catch (Exception ex)
                {
                    ReportSchemeFailure(ex);
                    return;
                }

                if (string.Equals(editedScheme.Name, current, StringComparison.OrdinalIgnoreCase))
                    editedScheme = ColorScheme.CreateLight();
                ReloadSchemes(editedScheme.Name);
                RefreshColors();
            }, danger: true);

            SchemeButton("Settings.ResetColors", "Settings.ResetColorsTooltip", () =>
            {
                // Сброс обеих палитр на значения по умолчанию.
                editedScheme = ColorScheme.Create(editedScheme.Name, false);
                RefreshColors();
            });

            SchemeButton("Settings.ExportTheme", "Settings.ExportThemeTooltip", () =>
            {
                var path = _viewModel.PickSaveFile(LocalizationManager.T("Settings.ExportSchemeTitle"),
                    editedScheme.Name + ".json");
                if (string.IsNullOrWhiteSpace(path))
                    return;
                try
                {
                    ThemeManager.ExportScheme(editedScheme, path);
                    _viewModel.ShowInfo(string.Format(LocalizationManager.T("Settings.ExportedOk"), path));
                }
                catch (Exception ex)
                {
                    _viewModel.ShowError(string.Format(LocalizationManager.T("Settings.ExportFailed"), ex.Message));
                }
            });

            SchemeButton("Settings.ImportTheme", "Settings.ImportThemeTooltip", () =>
            {
                var path = _viewModel.PickFile(LocalizationManager.T("Settings.ImportSchemeTitle"), string.Empty);
                if (string.IsNullOrWhiteSpace(path))
                    return;
                ColorScheme? imported;
                try
                {
                    imported = ThemeManager.ImportScheme(path);
                }
                catch
                {
                    imported = null;
                }

                if (imported is null
                    || (imported.LightColors.Count == 0 && imported.DarkColors.Count == 0)
                    || string.IsNullOrWhiteSpace(imported.Name))
                {
                    _viewModel.ShowError(LocalizationManager.T("Settings.ImportFailed"));
                    return;
                }

                if (IsBuiltInScheme(imported.Name))
                {
                    _viewModel.ShowWarning(LocalizationManager.T("Settings.ReservedName"));
                    return;
                }

                if (ThemeManager.FindCustomScheme(imported.Name) is not null
                    && !_viewModel.Confirm(string.Format(
                        LocalizationManager.T("Settings.ImportReplaceLinux"), imported.Name)))
                    return;

                try
                {
                    ThemeManager.SaveCustomScheme(imported);
                }
                catch (Exception ex)
                {
                    ReportSchemeFailure(ex);
                    return;
                }

                editedScheme = imported;
                ReloadSchemes(imported.Name);
                RefreshColors();
                _viewModel.ShowInfo(string.Format(LocalizationManager.T("Settings.ImportedOk"), imported.Name));
            });

            // Автогенерация схемы из одного базового цвета (issue #271): пользователь выбирает
            // цвет (по умолчанию — текущий акцент), обе палитры строятся автоматически.
            SchemeButton("Settings.GenerateScheme", "Settings.GenerateSchemeTooltip", () =>
            {
                var baseColor = editedScheme.PaletteValue(previewDark, "AccentColor");
                var picker = new ColorPickerWindow(baseColor);
                if (!picker.ShowDialogSync(this))
                    return;

                var generated = ColorScheme.GenerateFromColor(picker.Result);
                editedScheme.LightColors.Clear();
                foreach (var (key, value) in generated.LightColors)
                    editedScheme.LightColors[key] = value;
                editedScheme.DarkColors.Clear();
                foreach (var (key, value) in generated.DarkColors)
                    editedScheme.DarkColors[key] = value;
                RefreshColors();
            });

            // Кнопки создаются после первого ReloadSchemes, поэтому доступность
            // для встроенной темы выставляется здесь, а не только по смене выбора.
            UpdateSchemeButtons();

            themeGroupContent.Children.Add(schemeButtons);
            // Issue #175 (1.0.1.128): группа «Тема» — карточка с видимой рамкой.
            schemeColumn.Children.Add(SettingsGroup(
                LocalizationManager.T("Settings.Theme"), themeGroupContent,
                new Thickness(10, 8), 10));

            // Issue #145: доли цвета строки-папки (0–100 %).
            // 0 — цвет группы не подмешивается, 100 — чистый цвет группы.
            tintGroupContent.Children.Add(Hint(LocalizationManager.T("Settings.GroupColorTintHint"), bottom: 6));
            _originalGroupColorTintPercent = _viewModel.GroupColorTintPercent;
            _originalGroupColorHoverTintPercent = _viewModel.GroupColorHoverTintPercent;

            var tintIdleValue = new TextBlock
            {
                MinWidth = 48,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            var tintHoverValue = new TextBlock
            {
                MinWidth = 48,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            var suppressTint = false;
            string FormatTint(int value) => string.Format(
                LocalizationManager.T("Settings.GroupColorTintPercentFormat"), value);
            void UpdateTintLabels()
            {
                tintIdleValue.Text = FormatTint(_viewModel.GroupColorTintPercent);
                tintHoverValue.Text = FormatTint(_viewModel.GroupColorHoverTintPercent);
            }

            Slider AddTintSlider(StackPanel target, string labelKey, int value, Action<int> apply, TextBlock valueText)
            {
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(220)));
                row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                var label = new TextBlock
                {
                    Text = LocalizationManager.T(labelKey),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var slider = new Slider
                {
                    Minimum = 0,
                    Maximum = 100,
                    TickFrequency = 1,
                    IsSnapToTickEnabled = true,
                    Value = value,
                    Margin = new Thickness(8, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                slider.PropertyChanged += (_, e) =>
                {
                    if (e.Property == Slider.ValueProperty && !suppressTint)
                        apply((int)Math.Round(slider.Value));
                };
                Grid.SetColumn(label, 0);
                Grid.SetColumn(slider, 1);
                Grid.SetColumn(valueText, 2);
                row.Children.Add(label);
                row.Children.Add(slider);
                row.Children.Add(valueText);
                target.Children.Add(row);
                return slider;
            }

            suppressTint = true;
            AddTintSlider(tintGroupContent, "Settings.GroupColorTint", _viewModel.GroupColorTintPercent,
                v => { _viewModel.GroupColorTintPercent = v; UpdateTintLabels(); }, tintIdleValue);
            AddTintSlider(tintGroupContent, "Settings.GroupColorHoverTint", _viewModel.GroupColorHoverTintPercent,
                v => { _viewModel.GroupColorHoverTintPercent = v; UpdateTintLabels(); }, tintHoverValue);
            suppressTint = false;
            UpdateTintLabels();
            // Issue #175 (1.0.1.128): группа «Доли цвета» — карточка с видимой рамкой.
            schemeColumn.Children.Add(SettingsGroup(
                LocalizationManager.T("Settings.GroupColorTintGroup"), tintGroupContent,
                new Thickness(10, 8), 10));

            // Редактор цветов выбранной палитры — в левой колонке, под блоком схемы.
            colorsGroupContent.Children.Add(Hint(LocalizationManager.T("Settings.Colors.Description"), bottom: 8));

            // Переключатель палитры: какая сейчас редактируется и показывается (светлая/тёмная).
            var lightPalette = new RadioButton { Content = LocalizationManager.T("Theme.Light"), GroupName = "Palette", IsChecked = !previewDark };
            var darkPalette = new RadioButton { Content = LocalizationManager.T("Theme.Dark"), GroupName = "Palette", IsChecked = previewDark };
            void SelectPalette(bool dark)
            {
                if (previewDark == dark)
                    return;
                previewDark = dark;
                RefreshColors();
            }
            // IsCheckedChanged (вместо устаревшего ToggleButton.Checked) срабатывает и при
            // снятии отметки; повторная отрисовка гасится внутренней проверкой в SelectPalette.
            lightPalette.IsCheckedChanged += (_, _) => SelectPalette(false);
            darkPalette.IsCheckedChanged += (_, _) => SelectPalette(true);
            var paletteSwitch = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(0, 4, 0, 0) };
            paletteSwitch.Children.Add(lightPalette);
            paletteSwitch.Children.Add(darkPalette);
            colorsGroupContent.Children.Add(paletteSwitch);
            colorsGroupContent.Children.Add(colorsPanel);
            // Issue #175 (1.0.1.128): группа «Цвета» — карточка с видимой рамкой.
            schemeColumn.Children.Add(SettingsGroup(
                LocalizationManager.T("Settings.Colors"), colorsGroupContent,
                new Thickness(10, 8), 10));

            // Единый живой предпросмотр текущей редактируемой палитры — в правой колонке.
            RepaintThemePreview(editedScheme, previewDark);
            var previewGroup = SettingsGroup(
                LocalizationManager.T("Settings.Preview"),
                new ScrollViewer
                {
                    Content = _preview.Shell,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    MaxHeight = 520
                },
                new Thickness(8), bottom: 0);
            previewGroup.VerticalAlignment = VerticalAlignment.Top;
            // Issue #174 (1.0.1.129): правый край предпросмотра совпадает с правым
            // краем прокручиваемых карточек левой колонки.
            previewGroup.Margin = new Thickness(0, 0, UiMetrics.SettingsContentRightPadding, 0);

            // Корневой Grid из двух колонок: слева прокручиваемые настройки (тема +
            // редактор цветов), справа закреплённый живой предпросмотр, который НЕ
            // скроллится вместе со списком цветов (Auto — по содержимому).
            var appearanceGrid = new Grid();
            appearanceGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            appearanceGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            // Левая колонка — в собственном вертикальном ScrollViewer, чтобы при нехватке
            // высоты окна контент прокручивался и панели управления оставались доступны.
            // Issue #174 (1.0.1.133): тот же правый отступ, что у остальных вкладок.
            var schemeScroll = SettingsScroll(schemeColumn, SettingsScrollPadding);
            schemeColumn.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(schemeScroll, 0);
            Grid.SetColumn(previewGroup, 1);
            appearanceGrid.Children.Add(schemeScroll);
            appearanceGrid.Children.Add(previewGroup);
            appearance.Children.Add(appearanceGrid);

            var tabAppearance = MainTab("IconPalette", "Settings.TabAppearance", appearance);

            // ===== Базы =====
            // Issue #174 (1.0.1.129): «Базы» содержат вложенные подвкладки, поэтому
            // внешнее боковое поле задаётся здесь, а правый запас под скроллбар —
            // в SubTab (nestedInInset: true). Суммарный правый край — как у всех.
            var bases = new StackPanel
            {
                Spacing = 6,
                Margin = new Thickness(
                    UiMetrics.SettingsSideInset, UiMetrics.SettingsSideInset,
                    UiMetrics.SettingsSideInset, 0)
            };

            // Подвкладки раздела «Базы»: список баз, каталоги шаблонов и обслуживание.
            // Каждая секция собирается в свой StackPanel, затем кладётся во вложенный
            // TabControl с горизонтальной полосой подвкладок (как в разметке WPF).
            var basesListPanel = new StackPanel { Spacing = 6 };
            var basesTemplatesPanel = new StackPanel { Spacing = 6 };
            var basesMaintenancePanel = new StackPanel { Spacing = 6 };

            // Вводное описание вкладки, как в разметке WPF (SettingsWindow.xaml:1326).
            // Пояснение вкладки держим на том же правом краю, что и подвкладки.
            var basesDescription = Hint(LocalizationManager.T("Settings.Bases.Description"));
            basesDescription.Margin = new Thickness(0, 0, UiMetrics.SettingsContentRightPadding, 0);
            bases.Children.Add(basesDescription);

            // Каталоги шаблонов конфигураций: список путей и правка вручную,
            // как на этой же вкладке в версии для Windows.
            var templatePaths = new ObservableCollection<string>(_viewModel.TemplateCatalogPaths);
            var templateList = new ListBox
            {
                ItemsSource = templatePaths,
                Height = 110,
                SelectionMode = SelectionMode.Single
            };

            basesTemplatesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.TemplateDirs")));
            basesTemplatesPanel.Children.Add(Hint(LocalizationManager.T("Settings.Bases.TemplateDirsHintLinux")));
            basesTemplatesPanel.Children.Add(templateList);

            // Перенос на следующую строку, как WrapPanel в разметке WPF: горизонтальной
            // прокрутки у подвкладки нет, и на увеличенном шрифте кнопок строка из
            // четырёх кнопок уходила за край окна без возможности их нажать.
            var templateButtons = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };

            var addTemplate = new Button { Content = LocalizationManager.T("Settings.Bases.AddTemplate") };
            ToolTip.SetTip(addTemplate, LocalizationManager.T("Settings.Bases.AddTemplateTooltip"));
            addTemplate.Click += (_, _) =>
            {
                var folder = _viewModel.PickFolder(LocalizationManager.T("Settings.Bases.AddTemplateFolderDesc"));
                if (string.IsNullOrWhiteSpace(folder) || templatePaths.Contains(folder, StringComparer.OrdinalIgnoreCase))
                    return;
                templatePaths.Add(folder);
            };

            var editTemplate = new Button { Content = LocalizationManager.T("Settings.Bases.EditTemplate") };
            ToolTip.SetTip(editTemplate, LocalizationManager.T("Settings.Bases.EditTemplateTooltip"));
            editTemplate.Click += (_, _) =>
            {
                if (templateList.SelectedItem is not string current)
                    return;
                var folder = _viewModel.PickFolder(LocalizationManager.T("Settings.Bases.EditTemplateFolderDesc"));
                if (string.IsNullOrWhiteSpace(folder) || string.Equals(folder, current, StringComparison.OrdinalIgnoreCase))
                    return;
                if (templatePaths.Contains(folder, StringComparer.OrdinalIgnoreCase))
                    return;
                templatePaths[templatePaths.IndexOf(current)] = folder;
                templateList.SelectedItem = folder;
            };

            // Удаление каталога шаблонов — опасное действие: DangerButton (P2-1).
            var removeTemplate = new Button { Content = LocalizationManager.T("Common.Delete") };
            removeTemplate.Styled(ControlThemes.DangerButton);
            ToolTip.SetTip(removeTemplate, LocalizationManager.T("Settings.Bases.RemoveTemplateTooltip"));
            removeTemplate.Click += (_, _) =>
            {
                if (templateList.SelectedItem is string selected)
                    templatePaths.Remove(selected);
            };

            var loadTemplates = new Button { Content = LocalizationManager.T("Settings.Bases.LoadDefault") };
            ToolTip.SetTip(loadTemplates, LocalizationManager.T("Settings.Bases.LoadDefaultTooltip"));
            loadTemplates.Click += (_, _) =>
            {
                templatePaths.Clear();
                foreach (var path in _viewModel.DiscoverTemplateCatalogPaths())
                    templatePaths.Add(path);
            };

            templateButtons.Children.Add(addTemplate);
            templateButtons.Children.Add(editTemplate);
            templateButtons.Children.Add(removeTemplate);
            templateButtons.Children.Add(loadTemplates);
            foreach (var templateButton in templateButtons.Children.OfType<Button>())
                templateButton.Margin = new Thickness(0, 0, 8, 4);
            // У последней кнопки правого отступа нет, как в разметке WPF: в WrapPanel он
            // входит в измеряемую ширину и сдвигал бы перенос на восемь точек раньше.
            loadTemplates.Margin = new Thickness(0, 0, 0, 4);
            basesTemplatesPanel.Children.Add(templateButtons);

            // Дополнительные каталоги кеша 1С (issue #109): один путь в строке,
            // как в версии для Windows (SettingsWindow.xaml, GroupBox «CacheRoots»).
            var cacheRootsBox = new TextBox
            {
                Text = string.Join(Environment.NewLine, _viewModel.AdditionalCacheRoots),
                MinHeight = 60,
                MaxHeight = 140,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                Watermark = LocalizationManager.T("Settings.CacheRoots.Tooltip")
            };
            basesTemplatesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.CacheRoots")));
            basesTemplatesPanel.Children.Add(Hint(LocalizationManager.T("Settings.CacheRoots.Hint")));
            basesTemplatesPanel.Children.Add(cacheRootsBox);

            // Операции со списком баз целиком: выгрузка и загрузка JSON,
            // разовый импорт из ibases.v8i.
            basesListPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.IbaseList")));

            var timestampCheck = new CheckBox
            {
                Content = LocalizationManager.T("Settings.AddTimestamp"),
                IsChecked = _viewModel.AddTimestampToExportFileName,
                Margin = new Thickness(0, 4, 0, 0)
            };
            // Пояснение пункта вынесено под знак «?» рядом с флажком (как в WPF).
            var timestampCheckRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            timestampCheckRow.Children.Add(timestampCheck);
            timestampCheckRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.AddTimestampTooltip"),
                VerticalAlignment = VerticalAlignment.Center
            });

            var timestampBox = new AutoCompleteBox
            {
                MinWidth = 280,
                MinHeight = 38,
                ItemsSource = TimestampFormats,
                FilterMode = AutoCompleteFilterMode.Contains,
                Text = string.IsNullOrWhiteSpace(_viewModel.ExportTimestampFormat)
                    ? TimestampFormats[0]
                    : _viewModel.ExportTimestampFormat
            };
            // Вертикальная обрезка текста шаблона: у AutoCompleteBox нет своего
            // VerticalContentAlignment (в отличие от TextBox), поэтому центрируем
            // и чуть «дышим» внутреннему редактируемому TextBox, а высоту поля
            // (MinHeight=38) согласуем с Windows-версией (SettingsWindow.xaml).
            // Стиль добавляется локально, в Styles самого поля, чтобы не задеть
            // другие поля ввода окна.
            timestampBox.Styles.Add(new Style(x => x.OfType<AutoCompleteBox>().Descendant().OfType<TextBox>())
            {
                Setters =
                {
                    new Setter(TextBox.VerticalContentAlignmentProperty, VerticalAlignment.Center),
                    new Setter(TextBox.PaddingProperty, new Thickness(6, 4))
                }
            });

            var timestampPreview = new TextBlock { VerticalAlignment = VerticalAlignment.Center };

            string TimestampFormat() =>
                string.IsNullOrWhiteSpace(timestampBox.Text) ? TimestampFormats[0] : timestampBox.Text.Trim();

            void ApplyExportFileNameSettings() =>
                _viewModel.ApplyExportFileNameSettings(timestampCheck.IsChecked == true, TimestampFormat());

            // Предпросмотр собирается теми же двумя шаблонами, что и в версии
            // для Windows: один подставляет метку в имя файла, второй обрамляет
            // это словом «Пример».
            void UpdateTimestampPreview()
            {
                var format = timestampBox.Text?.Trim();
                if (string.IsNullOrWhiteSpace(format))
                {
                    timestampPreview.Text = LocalizationManager.T("Settings.TimestampSpecifyHint");
                    return;
                }

                try
                {
                    var name = string.Format(LocalizationManager.T("Settings.TimestampBasePrefix"),
                        DateTime.Now.ToString(format));
                    timestampPreview.Text = string.Format(LocalizationManager.T("Settings.TimestampExample"), name);
                }
                catch (FormatException)
                {
                    timestampPreview.Text = LocalizationManager.T("Settings.TimestampInvalid");
                }
            }

            // Кнопки идут столбцом во всю ширину, как в разметке WPF: семь кнопок
            // в строку не помещаются даже в широком окне, и последние две
            // (поиск потерянных баз, очистка истории) уходили за край окна.
            var listButtons = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };

            // Issue #175 (1.0.1.128): кнопки «Списка баз» — со значками, как в Windows
            // (SettingsWindow.xaml:2750 и далее). Геометрические ключи те же, что у
            // остальных кнопок Avalonia: IconExport/IconImport и т. д.
            var exportList = new Button
            {
                Content = IconTextContent("IconExport", "@TextPrimaryBrush", "Settings.Bases.ExportList")
            };
            ToolTip.SetTip(exportList, LocalizationManager.T("Settings.Bases.ExportListTooltip"));
            // Значения передаются выгрузке прямо из полей, а на диск попадают
            // только по ОК: иначе отмена выгрузки или закрытие окна крестиком
            // всё равно меняли бы настройку.
            exportList.Click += (_, _) =>
                _viewModel.ExportInfobases(timestampCheck.IsChecked == true, TimestampFormat());

            var importList = new Button
            {
                Content = IconTextContent("IconImport", "@WarningBrush", "Settings.Bases.ImportList")
            };
            ToolTip.SetTip(importList, LocalizationManager.T("Settings.Bases.ImportListTooltip"));
            importList.Click += (_, _) => _viewModel.ImportInfobases();

            // Выборочный экспорт: окно-чеклист баз (0.3.9.84).
            var exportSelected = new Button
            {
                Content = IconTextContent("IconExport", "@InfoBrush", "ExportSelect.Title")
            };
            ToolTip.SetTip(exportSelected, LocalizationManager.T("ExportSelect.ExportHint"));
            exportSelected.Click += (_, _) => _viewModel.ExportSelectedInfobasesCommand.Execute(null);

            // Добавляющий импорт: окно-чеклист, слияние по Id (0.3.9.84).
            var importMerge = new Button
            {
                Content = IconTextContent("IconImport", "@InfoBrush", "ExportSelect.ImportTitle")
            };
            ToolTip.SetTip(importMerge, LocalizationManager.T("ExportSelect.ImportHint"));
            importMerge.Click += (_, _) => _viewModel.ImportMergeInfobasesCommand.Execute(null);

            var importV8i = new Button
            {
                Content = IconTextContent("IconCloudDownload", "@InfoBrush", "Settings.Bases.ImportV8i")
            };
            ToolTip.SetTip(importV8i, LocalizationManager.T("Settings.Bases.ImportV8iTooltip"));
            importV8i.Click += (_, _) => _viewModel.ImportFromIbasesV8i();

            // Экспорт/импорт в произвольный файл *.v8i (issue #29) убран из настроек:
            // это дубль основного пути «Инструменты» → «Списки баз» (навигация 1.0.1.99).
            // Сами операции не удалены — они доступны в меню раздела.

            // Импорт баз и настроек платформы из программы StartManager (issue #163).
            var importStartManager = new Button
            {
                Content = IconTextContent("IconFolderOpen", "@PurpleAccentBrush", "Settings.Bases.ImportStartManager")
            };
            ToolTip.SetTip(importStartManager, LocalizationManager.T("Settings.Bases.ImportStartManagerTooltip"));
            importStartManager.Click += (_, _) => _viewModel.ImportFromStartManager();

            // Определение/обновление конфигураций всех баз (issue #236). Правки вносятся
            // прямо в объекты Infobase, поэтому после закрытия сохраняем список.
            var detectAll = new Button
            {
                Content = IconTextContent("IconSearch", "@PurpleAccentBrush", "Settings.Bases.DetectAllConfigs")
            };
            ToolTip.SetTip(detectAll, LocalizationManager.T("Settings.Bases.DetectAllConfigsTooltip"));
            detectAll.Click += (_, _) =>
            {
                var dialog = new DetectConfigurationsWindow(
                    _viewModel.Infobases.ToList(),
                    editBase: ib => _viewModel.EditInfobaseCommand.Execute(ib));
                dialog.ShowDialogSync(this);
                if (dialog.DataChanged)
                    _viewModel.PersistInfobasesAfterInlineEdit();
            };

            // Поиск потерянных и забытых баз 1С на дисках (issue #247). Новые базы
            // добавляются в коллекцию приложения, поэтому после закрытия сохраняем список.
            var findLostBases = new Button
            {
                Content = IconTextContent("IconFolderMultiple", "@InfoBrush", "Settings.Bases.FindLostBases")
            };
            ToolTip.SetTip(findLostBases, LocalizationManager.T("Settings.Bases.FindLostBasesTooltip"));
            findLostBases.Click += (_, _) =>
            {
                var dialog = new FindLostBasesWindow(
                    _viewModel.Infobases,
                    ib => _viewModel.AddFoundInfobase(ib));
                dialog.ShowDialogSync(this);
                if (dialog.DataChanged)
                    _viewModel.PersistInfobasesAfterInlineEdit();
            };

            // Очистка истории запусков выбранных баз (issue #246). Правки вносятся прямо
            // в объекты Infobase (очищается LaunchHistory), поэтому после закрытия сохраняем.
            var clearHistory = new Button
            {
                Content = IconTextContent("IconHistory", "@ErrorBrush", "Settings.Bases.ClearHistory")
            };
            ToolTip.SetTip(clearHistory, LocalizationManager.T("Settings.Bases.ClearHistoryTooltip"));
            clearHistory.Click += (_, _) =>
            {
                var dialog = new ClearHistoryWindow(_viewModel.Infobases.ToList());
                dialog.ShowDialogSync(this);
                if (dialog.DataChanged)
                    _viewModel.PersistInfobasesAfterInlineEdit();
            };

            listButtons.Children.Add(exportList);
            listButtons.Children.Add(exportSelected);
            listButtons.Children.Add(importList);
            listButtons.Children.Add(importMerge);
            listButtons.Children.Add(importV8i);
            listButtons.Children.Add(importStartManager);
            listButtons.Children.Add(detectAll);
            listButtons.Children.Add(findLostBases);
            listButtons.Children.Add(clearHistory);
            foreach (var listButton in listButtons.Children.OfType<Button>())
                listButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            basesListPanel.Children.Add(listButtons);

            // Глубина истории запусков одной базы (issue #246).
            var historyDepthRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 8, 0, 0)
            };
            historyDepthRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.Bases.HistoryDepth"),
                VerticalAlignment = VerticalAlignment.Center
            });
            // Пояснение пункта вынесено под знак «?» рядом с заголовком (как в WPF).
            historyDepthRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.Bases.HistoryDepthTooltip"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var historyDepthBox = new TextBox
            {
                Text = _viewModel.MaxLaunchHistoryPerBase.ToString(),
                MinWidth = 120,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernTextBox);
            historyDepthRow.Children.Add(historyDepthBox);
            basesListPanel.Children.Add(historyDepthRow);

            // Глобальное действие по двойному щелчку на базе (функция №28 StartManager).
            var dblClickRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 8, 0, 0)
            };
            dblClickRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.DblClickActionLabel"),
                VerticalAlignment = VerticalAlignment.Center
            });
            // Пояснение пункта вынесено под знак «?» рядом с заголовком (как в WPF).
            dblClickRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.DblClickActionTooltip"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var dblClickBox = new ComboBox
            {
                MinWidth = 200,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            dblClickBox.ItemsSource = new[]
            {
                LocalizationManager.T("Connection.DefaultLaunchEnterprise"),
                LocalizationManager.T("Connection.DefaultLaunchConfigurator"),
                LocalizationManager.T("Connection.DblClickNone"),
                // Issue #120 (v1.0.1.55): действие «Активировать окно» — переход к
                // открытому окну Предприятия/Конфигуратора (7OH, обсуждение issue).
                LocalizationManager.T("Connection.DblClickActivate")
            };
            dblClickBox.SelectedIndex = _viewModel.DefaultDoubleClickAction switch
            {
                Workspace1C.Models.DoubleClickAction.Configurator => 1,
                Workspace1C.Models.DoubleClickAction.None => 2,
                Workspace1C.Models.DoubleClickAction.ActivateWindow => 3,
                _ => 0
            };
            dblClickBox.SelectionChanged += (_, _) =>
            {
                _viewModel.SetDefaultDoubleClickAction(dblClickBox.SelectedIndex switch
                {
                    1 => Workspace1C.Models.DoubleClickAction.Configurator,
                    2 => Workspace1C.Models.DoubleClickAction.None,
                    3 => Workspace1C.Models.DoubleClickAction.ActivateWindow,
                    _ => Workspace1C.Models.DoubleClickAction.Enterprise
                });
            };
            dblClickRow.Children.Add(dblClickBox);
            basesListPanel.Children.Add(dblClickRow);

            // Подтверждение выполнения пользовательских действий (функция 7, 0.3.9.197).
            var confirmCustomActionsCheck = new CheckBox
            {
                Content = LocalizationManager.T("Settings.Bases.ConfirmCustomActions"),
                IsChecked = _viewModel.ConfirmCustomActions,
                Margin = new Thickness(0, 8, 0, 0)
            };
            basesListPanel.Children.Add(confirmCustomActionsCheck);

            basesListPanel.Children.Add(timestampCheckRow);

            // Как в Windows-разметке (SettingsWindow.xaml:1419): подпись сверху, поле —
            // на всю ширину, предпросмотр снизу. В горизонтальной панели рядом с подписью
            // и предпросмотром AutoCompleteBox не получал всю ширину, и строка формата
            // (yyyyMMdd_HHmmss) обрезалась.
            var timestampRow = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            // Заголовок и знак «?» с пояснением формата — в одну строку (как в WPF).
            var timestampFormatHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 4)
            };
            timestampFormatHeader.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.Bases.TimestampFormat")
            });
            timestampFormatHeader.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.Bases.TimestampFormatTooltip"),
                VerticalAlignment = VerticalAlignment.Center
            });
            timestampRow.Children.Add(timestampFormatHeader);
            timestampRow.Children.Add(timestampBox);
            timestampRow.Children.Add(timestampPreview);
            basesListPanel.Children.Add(timestampRow);

            timestampCheck.IsCheckedChanged += (_, _) => UpdateTimestampPreview();
            timestampBox.GetObservable(AutoCompleteBox.TextProperty)
                .Subscribe(new SettingsObserver<string?>(_ => UpdateTimestampPreview()));
            UpdateTimestampPreview();

            // Issue #175 (1.0.1.128): группы «Обслуживания» — карточки с видимой
            // рамкой, как в остальных вкладках (раньше были только заголовки).
            var maintenanceActionsContent = new StackPanel();
            maintenanceActionsContent.Children.Add(Hint(LocalizationManager.T("Settings.Bases.MaintenanceHint")));

            var maintenanceButtons = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8, Margin = new Thickness(0, 0, 0, 8) };

            // Удаление отсутствующих баз — опасное действие: DangerButton (P2-1).
            var removeMissing = new Button { Content = LocalizationManager.T("Settings.Bases.RemoveMissing") };
            removeMissing.Styled(ControlThemes.DangerButton);
            ToolTip.SetTip(removeMissing, LocalizationManager.T("Settings.Bases.RemoveMissingTooltip"));
            removeMissing.Click += (_, _) => _viewModel.RemoveMissingFileBases();

            var killProcesses = new Button { Content = LocalizationManager.T("Settings.Bases.KillProcesses") };
            ToolTip.SetTip(killProcesses, LocalizationManager.T("Settings.Bases.KillProcessesTooltip"));
            killProcesses.Click += (_, _) => _viewModel.KillOneCProcesses();

            maintenanceButtons.Children.Add(removeMissing);
            maintenanceButtons.Children.Add(killProcesses);
            foreach (var maintenanceButton in maintenanceButtons.Children.OfType<Button>())
                maintenanceButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            maintenanceActionsContent.Children.Add(maintenanceButtons);

            // Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96):
            // база файловая, свободно меньше порога — строка попадает в «Только проблемы».
            var freeSpaceWarningRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
            freeSpaceWarningRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.Bases.FreeSpaceWarningGb"),
                VerticalAlignment = VerticalAlignment.Center
            });
            freeSpaceWarningRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.Bases.FreeSpaceWarningGbTooltip"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var freeSpaceWarningBox = new TextBox
            {
                Text = _viewModel.MaintenanceFreeSpaceWarningGb.ToString(),
                MinWidth = 70,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center
            }.Styled(ControlThemes.ModernTextBox);
            freeSpaceWarningRow.Children.Add(freeSpaceWarningBox);
            var freeSpaceWarningUnit = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Bases.FreeSpaceWarningGbUnit"),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.65
            };
            freeSpaceWarningRow.Children.Add(freeSpaceWarningUnit);
            maintenanceActionsContent.Children.Add(freeSpaceWarningRow);

            // Общий тип СУБД по умолчанию (issue #106, v1.0.1.73): fallback для
            // профиля резервных копий СУБД. «Не задан» — тип не подставляется.
            var defaultDbmsContent = new StackPanel();
            defaultDbmsContent.Children.Add(Hint(LocalizationManager.T("Settings.DefaultDbms.Hint")));
            var dbmsSettingValues = new[]
            {
                string.Empty,
                Services.DbmsDefaults.PostgreSqlSetting,
                Services.DbmsDefaults.MsSqlSetting
            };
            var dbmsSettingLabels = new[]
            {
                LocalizationManager.T("Settings.DefaultDbms.NotSet"),
                LocalizationManager.T("Settings.DefaultDbms.PostgreSql"),
                LocalizationManager.T("Settings.DefaultDbms.MsSql")
            };
            var defaultDbmsBox = new ComboBox
            {
                ItemsSource = dbmsSettingLabels,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 8)
            };
            var selectedDbms = Array.FindIndex(dbmsSettingValues,
                v => string.Equals(v, Services.DbmsDefaults.NormalizeSetting(_viewModel.DefaultDbmsKind),
                    StringComparison.Ordinal));
            defaultDbmsBox.SelectedIndex = selectedDbms >= 0 ? selectedDbms : 0;
            defaultDbmsBox.SelectionChanged += (_, _) =>
            {
                if (defaultDbmsBox.SelectedIndex >= 0)
                    _viewModel.DefaultDbmsKind = dbmsSettingValues[defaultDbmsBox.SelectedIndex];
            };
            defaultDbmsContent.Children.Add(defaultDbmsBox);

            // Интеграция с проводником Windows (функция №12): на Linux недоступна,
            // поэтому показываем заблокированный пункт с пояснением.
            var explorerIntegrationHint = new TextBlock
            {
                Text = LocalizationManager.T("Settings.ExplorerIntegrationHint"),
                Margin = new Thickness(0, 8, 0, 4),
                TextWrapping = TextWrapping.Wrap
            };
            Themes.ThemeBrushes.Bind(explorerIntegrationHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            maintenanceActionsContent.Children.Add(explorerIntegrationHint);

            var explorerIntegrationCheck = new CheckBox
            {
                Content = LocalizationManager.T("Settings.ExplorerIntegrationEnable"),
                IsEnabled = false,
                IsChecked = false
            };
            // Пояснение пункта вынесено под знак «?» рядом с флажком (как в WPF).
            var explorerIntegrationRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 8)
            };
            explorerIntegrationRow.Children.Add(explorerIntegrationCheck);
            explorerIntegrationRow.Children.Add(new HelpLink
            {
                HelpText = LocalizationManager.T("Settings.ExplorerIntegrationEnableTooltip"),
                VerticalAlignment = VerticalAlignment.Center
            });
            maintenanceActionsContent.Children.Add(explorerIntegrationRow);
            // Карточка «Обслуживание»: кнопки обслуживания, порог свободного места
            // и недоступная в Linux интеграция с проводником.
            basesMaintenancePanel.Children.Add(SettingsGroup(
                LocalizationManager.T("Settings.Maintenance"), maintenanceActionsContent,
                new Thickness(10, 8), 10));
            // Карточка «СУБД по умолчанию» — после «Обслуживания», как в Windows.
            basesMaintenancePanel.Children.Add(SettingsGroup(
                LocalizationManager.T("Settings.DefaultDbms"), defaultDbmsContent,
                new Thickness(10, 8), 10));

            var dangerousOpsContent = new StackPanel();
            dangerousOpsContent.Children.Add(Hint(LocalizationManager.T("Settings.Bases.DangerousHint")));

            // Очистка списка баз — необратимое действие: DangerButton (P2-1).
            var clearAll = new Button
            {
                Content = LocalizationManager.T("Settings.Bases.ClearAll"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 8)
            };
            clearAll.Styled(ControlThemes.DangerButton);
            ToolTip.SetTip(clearAll, LocalizationManager.T("Settings.Bases.ClearAllTooltip"));
            clearAll.Click += (_, _) => _viewModel.ClearAllInfobases();
            dangerousOpsContent.Children.Add(clearAll);
            basesMaintenancePanel.Children.Add(SettingsGroup(
                LocalizationManager.T("Settings.DangerousOps"), dangerousOpsContent,
                new Thickness(10, 8), 0));

            // Вложенные горизонтальные подвкладки раздела «Базы», как в разметке
            // WPF (SettingsWindow.xaml): «Список баз», «Каталоги шаблонов» и
            // «Обслуживание». Секция ibases.v8i с 1.0.1.128 — отдельная вкладка.
            var basesTabs = new TabControl { Margin = new Thickness(0, 4, 0, 0) };
            basesTabs.Styled(ControlThemes.SettingsSubTabControl);
            basesTabs.Items.Add(SubTab("Settings.Bases.Subtab.List", "Settings.Bases.Subtab.ListTooltip", "IconDatabase", basesListPanel, nestedInInset: true));
            basesTabs.Items.Add(SubTab("Settings.Bases.Subtab.Templates", "Settings.Bases.Subtab.TemplatesTooltip", "IconFolder", basesTemplatesPanel, nestedInInset: true));
            basesTabs.Items.Add(SubTab("Settings.Bases.Subtab.Maintenance", "Settings.Bases.Subtab.MaintenanceTooltip", "IconWrench", basesMaintenancePanel, nestedInInset: true));
            _basesSubTabs = basesTabs;
            bases.Children.Add(basesTabs);

            // Issue #175 (1.0.1.128): ibases.v8i — отдельная вкладка, как в Windows
            // (раньше её содержимое лежало блоком внутри «Баз»). Ключи сохранения
            // настроек не менялись: те же контролы и те же поля формы.
            var ibasesPanel = new StackPanel { Spacing = 6 };
            var ibasesHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 2)
            };
            ibasesHeader.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.TabIbases"),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            ibasesHeader.Children.Add(new Controls.HelpLink
            {
                HelpText = LocalizationManager.T("Settings.Ibases.HelpTextLinux"),
                Margin = new Thickness(6, 0, 0, 0)
            });
            ibasesPanel.Children.Add(ibasesHeader);
            ibasesPanel.Children.Add(Hint(LocalizationManager.T("Settings.Ibases.Description")));

            ibasesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.Ibases.SyncMode")));
            var syncModes = new[]
            {
                (Mode: IbasesSyncMode.None, Text: LocalizationManager.T("Settings.Ibases.SyncModeDisabled")),
                (Mode: IbasesSyncMode.Import, Text: LocalizationManager.T("Settings.Ibases.SyncModeImport")),
                (Mode: IbasesSyncMode.Export, Text: LocalizationManager.T("Settings.Ibases.SyncModeExport")),
                (Mode: IbasesSyncMode.Both, Text: LocalizationManager.T("Settings.Ibases.SyncModeBoth"))
            };
            var syncModeBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            syncModeBox.ItemsSource = syncModes.Select(m => m.Text).ToList();
            syncModeBox.SelectedIndex = Array.FindIndex(syncModes, m => m.Mode == _viewModel.IbasesSyncMode);
            ibasesPanel.Children.Add(syncModeBox);

            ibasesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.Ibases.File")));
            // Строка пути на Grid: поле растягивается на доступную ширину, а кнопка
            // обзора закреплена справа — в отличие от горизонтального StackPanel
            // с фиксированной MinWidth это не вызывает обрезания по горизонтали.
            var fileGrid = new Grid();
            fileGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            fileGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            var fileBox = new TextBox { Text = _viewModel.IbasesSyncFilePath, HorizontalAlignment = HorizontalAlignment.Stretch }.Styled(ControlThemes.ModernTextBox);
            var browse = new Button { Content = "...", Margin = new Thickness(8, 0, 0, 0) };
            ToolTip.SetTip(browse, LocalizationManager.T("Settings.Ibases.BrowseTooltip"));
            browse.Click += (_, _) =>
            {
                var picked = _viewModel.PickFile(
                    LocalizationManager.T("Sync.ChooseIbasesFile"),
                    LocalizationManager.T("Sync.IbasesFilter"));
                if (!string.IsNullOrWhiteSpace(picked))
                    fileBox.Text = picked;
            };
            Grid.SetColumn(fileBox, 0);
            Grid.SetColumn(browse, 1);
            fileGrid.Children.Add(fileBox);
            fileGrid.Children.Add(browse);
            ibasesPanel.Children.Add(fileGrid);

            ibasesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.Ibases.SyncTrigger")));
            var triggers = new[]
            {
                (Trigger: IbasesSyncTrigger.OnStartup, Text: LocalizationManager.T("Settings.Ibases.TriggerStartup")),
                (Trigger: IbasesSyncTrigger.Interval, Text: LocalizationManager.T("Settings.Ibases.TriggerInterval")),
                (Trigger: IbasesSyncTrigger.Schedule, Text: LocalizationManager.T("Settings.Ibases.TriggerSchedule"))
            };
            var triggerBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            triggerBox.ItemsSource = triggers.Select(t => t.Text).ToList();
            triggerBox.SelectedIndex = Array.FindIndex(triggers, t => t.Trigger == _viewModel.IbasesSyncTrigger);
            ibasesPanel.Children.Add(triggerBox);

            var intervalRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            // Подписи держатся в переменных: версия для Windows гасит их вместе
            // с полями (SettingsWindow.Sync.cs, SyncIntervalLabel и SyncScheduleLabel),
            // иначе рядом с погашенным полем стоит подпись в полную яркость.
            var intervalLabel = new TextBlock { Text = LocalizationManager.T("Settings.Ibases.Interval"), VerticalAlignment = VerticalAlignment.Center };
            ThemeBrushes.Bind(intervalLabel, TextBlock.ForegroundProperty, "FormLabelBrush");
            intervalRow.Children.Add(intervalLabel);
            var intervalBox = new TextBox { Text = _viewModel.IbasesSyncIntervalMinutes.ToString(), MinWidth = 80 }.Styled(ControlThemes.ModernTextBox);
            intervalRow.Children.Add(intervalBox);
            var scheduleLabel = new TextBlock { Text = LocalizationManager.T("Settings.Ibases.ScheduleTime"), VerticalAlignment = VerticalAlignment.Center };
            ThemeBrushes.Bind(scheduleLabel, TextBlock.ForegroundProperty, "FormLabelBrush");
            intervalRow.Children.Add(scheduleLabel);
            var scheduleBox = new TextBox { Text = _viewModel.IbasesSyncScheduleTime, MinWidth = 80 }.Styled(ControlThemes.ModernTextBox);
            intervalRow.Children.Add(scheduleBox);
            ibasesPanel.Children.Add(intervalRow);
            // Issue #199: время можно задать списком через запятую — подсказка с примером.
            ibasesPanel.Children.Add(Hint(LocalizationManager.T("Settings.Ibases.ScheduleTimeHint")));

            // Строка состояния и ручные операции, как в разметке WPF
            // (SettingsWindow.xaml:1258-1281): сначала статус, затем загрузка
            // и выгрузка. Обработчики WPF под #if WINDOWS, но сами действия
            // в Linux-сборке есть, к ним и подключено.
            var syncStatus = Hint(string.Empty);
            syncStatus.Margin = new Thickness(0, 4, 0, 8);
            ibasesPanel.Children.Add(syncStatus);

            var syncButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var importButton = new Button { Content = LocalizationManager.T("Settings.Ibases.Import") };
            ToolTip.SetTip(importButton, LocalizationManager.T("Settings.Ibases.ImportTooltip"));
            importButton.Click += (_, _) => _viewModel.ImportFromIbasesFile(fileBox.Text);
            var exportButton = new Button { Content = LocalizationManager.T("Settings.Ibases.Export") };
            ToolTip.SetTip(exportButton, LocalizationManager.T("Settings.Ibases.ExportTooltip"));
            exportButton.Click += (_, _) => _viewModel.ExportToIbasesFile(fileBox.Text);
            syncButtons.Children.Add(importButton);
            syncButtons.Children.Add(exportButton);
            ibasesPanel.Children.Add(syncButtons);

            // «Сохранять после правки» (issue #269). Объявляем здесь, чтобы локальная функция
            // UpdateSyncControls могла управлять его доступностью (замыкание), а сам элемент
            // добавляем в bases ниже, рядом с блоком резервных копий.
            CheckBox? saveAfterEditCheck = null;

            // Доступность и статус пересчитываются на каждое изменение блока,
            // как это делает UpdateSyncControls в версии для Windows: при
            // отключённой синхронизации поля и кнопки гаснут, а не молча
            // ничего не делают.
            void UpdateSyncControls()
            {
                var mode = syncModeBox.SelectedIndex >= 0
                    ? syncModes[syncModeBox.SelectedIndex].Mode
                    : IbasesSyncMode.None;
                var enabled = mode != IbasesSyncMode.None;
                var trigger = triggerBox.SelectedIndex >= 0
                    ? triggers[triggerBox.SelectedIndex].Trigger
                    : IbasesSyncTrigger.OnStartup;

                fileBox.IsEnabled = enabled;
                browse.IsEnabled = enabled;
                triggerBox.IsEnabled = enabled;
                intervalBox.IsEnabled = enabled && trigger == IbasesSyncTrigger.Interval;
                intervalLabel.IsEnabled = intervalBox.IsEnabled;
                scheduleBox.IsEnabled = enabled && trigger == IbasesSyncTrigger.Schedule;
                scheduleLabel.IsEnabled = scheduleBox.IsEnabled;
                importButton.IsEnabled = enabled && mode is IbasesSyncMode.Import or IbasesSyncMode.Both;
                exportButton.IsEnabled = enabled && mode is IbasesSyncMode.Export or IbasesSyncMode.Both;
                // «Сохранять после правки» (issue #269): доступно только в режимах с сохранением.
                if (saveAfterEditCheck is not null)
                    saveAfterEditCheck.IsEnabled = enabled && mode is IbasesSyncMode.Export or IbasesSyncMode.Both;
                syncStatus.Text = BuildSyncStatus(mode, fileBox.Text, trigger, intervalBox.Text, scheduleBox.Text);
            }

            syncModeBox.SelectionChanged += (_, _) => UpdateSyncControls();
            triggerBox.SelectionChanged += (_, _) => UpdateSyncControls();
            fileBox.TextChanged += (_, _) => UpdateSyncControls();
            intervalBox.TextChanged += (_, _) => UpdateSyncControls();
            scheduleBox.TextChanged += (_, _) => UpdateSyncControls();
            UpdateSyncControls();

            // Подписи как в оригинале: флажок называет само действие, а строка
            // про имена копий идёт пояснением под числом хранимых копий.
            var backupCheck = new CheckBox
            {
                Content = LocalizationManager.T("Settings.BackupBeforeSync"),
                IsChecked = _viewModel.IbasesBackupEnabled
            };
            ibasesPanel.Children.Add(backupCheck);

            // «Сохранять после правки» (issue #269): записывать изменения в ibases.v8i сразу.
            saveAfterEditCheck = new CheckBox
            {
                Content = LocalizationManager.T("Settings.Ibases.SaveAfterEdit"),
                IsChecked = _viewModel.IbasesSaveAfterEdit,
                Margin = new Thickness(0, 6, 0, 0)
            };
            ToolTip.SetTip(saveAfterEditCheck, LocalizationManager.T("Settings.Ibases.SaveAfterEditTooltip"));
            ibasesPanel.Children.Add(saveAfterEditCheck);

            var keepRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var keepLabel = new TextBlock { Text = LocalizationManager.T("Settings.Ibases.BackupKeepCount"), VerticalAlignment = VerticalAlignment.Center };
            ThemeBrushes.Bind(keepLabel, TextBlock.ForegroundProperty, "FormLabelBrush");
            keepRow.Children.Add(keepLabel);
            var keepBox = new TextBox { Text = _viewModel.IbasesBackupKeepCount.ToString(), MinWidth = 80 }.Styled(ControlThemes.ModernTextBox);
            keepRow.Children.Add(keepBox);
            ibasesPanel.Children.Add(keepRow);
            ibasesPanel.Children.Add(Hint(LocalizationManager.T("Settings.Ibases.BackupNote")));

            var restoreButton = new Button
            {
                Content = LocalizationManager.T("Settings.Ibases.Restore"),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            ToolTip.SetTip(restoreButton, LocalizationManager.T("Settings.Ibases.RestoreTooltip"));
            restoreButton.Click += (_, _) => _viewModel.RestoreIbasesBackup(fileBox.Text);
            ibasesPanel.Children.Add(restoreButton);

            // Issue #175 (1.0.1.128): вкладка «ibases.v8i» идёт сразу после
            // «Платформ» и перед «Базами», как в Windows (SettingsWindow.xaml:2551).
            var tabIbases = MainTab("IconFileDocument", "Settings.TabIbases",
                SettingsScroll(ibasesPanel, SettingsScrollPadding, new Thickness(12, 12, 12, 0)));

            var tabBases = MainTab("IconDatabase", "Settings.TabBases",
                new ScrollViewer
                {
                    Content = bases,
                    // Горизонтальная прокрутка отключена (issue #71): окно не сужается
                    // меньше MinWidth, поэтому всё помещается по ширине; строки уже
                    // адаптивны (Grid со Star-колонкой).
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                });

            // ===== Резервное копирование профиля =====
            // Отступы поштучно, как в коде за разметкой (SettingsWindow.Profile.cs:61-130),
            // а не общим зазором панели.
            // Issue #174 (1.0.1.129): правый отступ больше прежних 12 DIP — поля
            // и галочки профиля не прилипают к краю и полосе прокрутки.
            var profile = new StackPanel
            {
                Margin = new Thickness(
                    UiMetrics.SettingsSideInset, UiMetrics.SettingsSideInset,
                    UiMetrics.SettingsContentTotalRightInset, 0)
            };

            var profileDescription = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Profile.Description"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ThemeBrushes.Bind(profileDescription, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            profile.Children.Add(profileDescription);
            var profileIncludes = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Profile.Includes"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            ThemeBrushes.Bind(profileIncludes, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            profile.Children.Add(profileIncludes);

            var profileDirGrid = new Grid();
            profileDirGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            profileDirGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            var profileDirBox = new TextBox
            {
                Text = _viewModel.ProfileBackupDirectory,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            profileDirBox.Styled(ControlThemes.ModernTextBox);
            var profileBrowse = new Button
            {
                Content = LocalizationManager.T("Settings.Profile.Browse"),
                Padding = new Thickness(12, 4),
                Margin = new Thickness(8, 0, 0, 0)
            };
            // Вторичный стиль темы (issue #46): кнопки резервного копирования профиля
            // раньше рисовались дефолтным стилем и не переключались с темой.
            profileBrowse.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(profileBrowse, LocalizationManager.T("Settings.Profile.BrowseTooltip"));
            profileBrowse.Click += (_, _) =>
            {
                var picked = _viewModel.PickFolder(LocalizationManager.T("Settings.Profile.Directory"));
                if (!string.IsNullOrWhiteSpace(picked))
                    profileDirBox.Text = picked;
            };
            Grid.SetColumn(profileDirBox, 0);
            Grid.SetColumn(profileBrowse, 1);
            profileDirGrid.Children.Add(profileDirBox);
            profileDirGrid.Children.Add(profileBrowse);

            // Каталог лежит в рамке с заголовком, отступом 8 и полем снизу 10.
            profile.Children.Add(Controls.GroupBoxPanel.Build(
                "Settings.Profile.Directory", profileDirGrid,
                margin: new Thickness(0, 0, 0, 10),
                padding: new Thickness(8)));

            var profileRestoreCheck = new CheckBox
            {
                Content = LocalizationManager.T("Settings.Profile.RestoreOnStartup"),
                IsChecked = _viewModel.ProfileRestoreOnStartup,
                Margin = new Thickness(0, 0, 0, 4)
            };
            profile.Children.Add(profileRestoreCheck);
            var profileRestoreHint = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Profile.RestoreOnStartupHint"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(24, 0, 0, 12)
            };
            ThemeBrushes.Bind(profileRestoreHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            profile.Children.Add(profileRestoreHint);

            var profileButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            var backupNow = new Button
            {
                Content = LocalizationManager.T("Settings.Profile.BackupNow"),
                Padding = new Thickness(12, 6)
            };
            backupNow.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(backupNow, LocalizationManager.T("Settings.Profile.BackupNowTooltip"));
            backupNow.Click += (_, _) =>
            {
                // Применяем выбранный каталог перед сохранением, чтобы профиль ушёл туда.
                _viewModel.ApplyProfileBackupSettings(profileDirBox.Text, profileRestoreCheck.IsChecked == true);
                _viewModel.BackupProfile();
            };
            var restoreNow = new Button
            {
                Content = LocalizationManager.T("Settings.Profile.RestoreNow"),
                Padding = new Thickness(12, 6)
            };
            restoreNow.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(restoreNow, LocalizationManager.T("Settings.Profile.RestoreNowTooltip"));
            restoreNow.Click += (_, _) =>
            {
                // Применяем выбранный каталог перед восстановлением.
                _viewModel.ApplyProfileBackupSettings(profileDirBox.Text, profileRestoreCheck.IsChecked == true);
                // При успехе данные уже перезагружены; окно закрываем, чтобы не затереть
                // восстановленные настройки старыми значениями из полей формы.
                if (_viewModel.RestoreProfile())
                {
                    DialogResult = true;
                    Close();
                }
            };
            profileButtons.Children.Add(backupNow);
            profileButtons.Children.Add(restoreNow);
            profile.Children.Add(profileButtons);

            // Значок вкладки из словаря автора, как в коде Windows-версии
            // (SettingsWindow.Profile.cs:37 берёт BackupRestore); прежде здесь
            // был самодельный контур.
            var tabProfile = MainTab("IconBackupRestore", "Settings.TabProfile",
                new ScrollViewer { Content = profile, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

            // ===== Учётные записи (issue #175, 1.0.1.128) =====
            // Отдельная вкладка, как в Windows: управление профилями (создание,
            // переименование, удаление, пароль) открывается тем же окном, что и
            // раньше. Ключи сохранения настроек не меняются.
            // Issue #174 (1.0.1.129): единый правый отступ вкладки «Учётные записи».
            var accountsPanel = new StackPanel
            {
                Margin = new Thickness(
                    UiMetrics.SettingsSideInset, UiMetrics.SettingsSideInset,
                    UiMetrics.SettingsContentTotalRightInset, 0)
            };
            accountsPanel.Children.Add(Hint(LocalizationManager.T("Profiles.Hint"), bottom: 10));
            manageProfilesButton.Margin = new Thickness(0);
            manageProfilesButton.HorizontalAlignment = HorizontalAlignment.Left;
            accountsPanel.Children.Add(manageProfilesButton);
            var tabAccounts = MainTab("IconAccountMultiple", "Settings.TabAccounts",
                new ScrollViewer
                {
                    Content = accountsPanel,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                });

            // ===== Клавиши =====
            // Spacing не задаётся: в Avalonia он складывается с полями соседей,
            // а поля строк взяты из разметки WPF и уже держат нужный шаг.
            var hotkeys = new StackPanel();
            var hotkeysTitle = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                // Нижний отступ строки заголовка из разметки
                // (SettingsWindow.xaml:945).
                Margin = new Thickness(0, 0, 0, 4)
            };
            hotkeysTitle.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.Hotkeys.Title"),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            hotkeysTitle.Children.Add(new Controls.HelpLink
            {
                HelpText = LocalizationManager.T("Settings.Hotkeys.HelpText"),
                Margin = new Thickness(6, 0, 0, 0)
            });
            hotkeys.Children.Add(hotkeysTitle);
            var hotkeysHint = Hint(LocalizationManager.T("Settings.Hotkeys.Description"));
            hotkeysHint.Margin = new Thickness(0, 0, 0, 8);
            hotkeys.Children.Add(hotkeysHint);
            // Комбинации цифр с модификаторами заняты закладками (issue #32).
            var reservedHint = Hint(LocalizationManager.T("Settings.Hotkeys.ReservedDigitsHint"));
            reservedHint.Margin = new Thickness(0, 0, 0, 8);
            hotkeys.Children.Add(reservedHint);

            // Поля назначения: HotkeyBox ловит сочетание с клавиатуры, Delete
            // снимает назначение, Escape отменяет ввод. Подписи и порядок строк
            // взяты из разметки WPF (SettingsWindow.xaml, вкладка «Клавиши»).
            var hotkeyEnterprise = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Enterprise"), _viewModel.HotkeyEnterprise);
            var hotkeyConfigurator = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Configurator"), _viewModel.HotkeyConfigurator);
            var hotkeyFavorite = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Favorites"), _viewModel.HotkeyFavorite);
            var hotkeyEdit = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Edit"), _viewModel.HotkeyEdit);
            var hotkeyDelete = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Delete"), _viewModel.HotkeyDelete);
            var hotkeyClearCache = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ClearCache"), _viewModel.HotkeyClearCache);
            var hotkeyAdd = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.AddBase"), _viewModel.HotkeyAdd);
            var hotkeyPin = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Pin"), _viewModel.HotkeyPin);
            var hotkeyShowAll = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ShowAll"), _viewModel.HotkeyShowAll);
            var hotkeyShowFavorites = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ShowFavorites"), _viewModel.HotkeyShowFavorites);
            var hotkeyShowRecent = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ShowRecent"), _viewModel.HotkeyShowRecent);
            // Отбор «Только запущенные» (issue #339).
            var hotkeyShowRunning = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ShowRunning"), _viewModel.HotkeyShowRunning);
            var hotkeyClearSearch = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ClearSearch"), _viewModel.HotkeyClearSearch);
            var hotkeyClearTags = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ClearTags"), _viewModel.HotkeyClearTags);
            var hotkeyRightPanelDetails = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.RightPanelDetails"), _viewModel.HotkeyRightPanelDetails);
            var hotkeyFindInList = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.FindInList"), _viewModel.HotkeyFindInList);
            // Командная палитра (Ctrl+K): быстрый поиск баз и команд интерфейса.
            var hotkeyCommandPalette = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.CommandPalette"), _viewModel.HotkeyCommandPalette);
            // Меню закладок (issue #356): настраиваемая горячая клавиша, по умолчанию Ctrl+B.
            var hotkeyBookmarksMenu = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.BookmarksMenu"), _viewModel.HotkeyBookmarksMenu);
            // Автообновление платформы 1С (функция 9, этап 0.3.9.214): Ctrl+F9.
            var hotkeyPlatformUpdate = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.PlatformUpdate"), _viewModel.HotkeyPlatformUpdate);
            var hotkeySwitchUser = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.SwitchUser"), _viewModel.HotkeySwitchUser);
            // Глобальная горячая клавиша «показать главное окно» (issue #82): работает
            // независимо от активного приложения — из трея, свёрнутого или находящегося
            // на заднем плане окна. По умолчанию Ctrl+Alt+W.
            var hotkeyShowWindow = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ShowWindow"),
                _viewModel.GlobalShowWindowHotkey, LocalizationManager.T("Settings.Hotkeys.ShowWindowHint"));
            // Блокировка сеансов ИБ (функция №20, Ctrl+Alt+L) и временная блокировка приложения (функция №19).
            var hotkeySessionLock = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.SessionLock"), _viewModel.HotkeySessionLock);
            var hotkeyLockApp = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.LockApp"), _viewModel.HotkeyLockApp);
            // Масштаб строк списка (issue #303): Ctrl++ / Ctrl+- / Ctrl+0.
            var hotkeyZoomIn = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ZoomIn"), _viewModel.HotkeyZoomIn);
            var hotkeyZoomOut = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ZoomOut"), _viewModel.HotkeyZoomOut);
            var hotkeyZoomReset = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ZoomReset"), _viewModel.HotkeyZoomReset);
            // Администрирование ИБ (Этап 6, функция №29 + консоль серверов).
            var hotkeyCheckIntegrity = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.CheckIntegrity"), _viewModel.HotkeyCheckIntegrity);
            var hotkeyServerConsole = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ServerConsole"), _viewModel.HotkeyServerConsole);
            // Инспектор процессов 1С (issue #134, доработка ArtyoZ): Ctrl+Alt+I.
            var hotkeyProcessInspector = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ProcessInspector"), _viewModel.HotkeyProcessInspector);
            // Управление службами (issue #11): Ctrl+Shift+S по умолчанию.
            var hotkeyServices = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Services"), _viewModel.HotkeyServices);
            // Меню служб (issue #11, пункт 6): Ctrl+Shift+Alt+S по умолчанию.
            var hotkeyServicesMenu = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.ServicesMenu"), _viewModel.HotkeyServicesMenu);
            // «Собрать диагностику» (issue #99, v1.0.1.23): по умолчанию пусто.
            var hotkeyCollectDiagnostics = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.CollectDiagnostics"), _viewModel.HotkeyCollectDiagnostics);
            // Сохранение копии экрана (функция №30 StartManager).
            var hotkeyScreenshot = HotkeyRow(hotkeys, LocalizationManager.T("Settings.Hotkeys.Screenshot"), _viewModel.ScreenshotHotkey);
            // У автора последняя строка идёт без нижнего поля, а весь блок строк
            // несёт низ 12 (SettingsWindow.xaml:957 и 1039). У нас строки лежат
            // в общей панели, поэтому поле снимается у последней и добирается
            // отступом следующего заголовка.
            if (hotkeys.Children.Count > 0 && hotkeys.Children[^1] is Control lastHotkeyRow)
                lastHotkeyRow.Margin = new Thickness(0, 0, 0, 12);

            // Порядок слотов Alt+1…Alt+9, как в разметке WPF (SettingsWindow.xaml:1030):
            // заголовок, пояснение, список слотов и кнопки перестановки справа.
            hotkeys.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.Hotkeys.FavoritesOrder"),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 4, 0, 6)
            });
            var favoritesHint = Hint(LocalizationManager.T("Settings.Hotkeys.FavoritesOrderHint"));
            favoritesHint.Margin = new Thickness(0, 0, 0, 8);
            favoritesHint.Opacity = 1;
            ThemeBrushes.Bind(favoritesHint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            hotkeys.Children.Add(favoritesHint);

            var favoriteSlots = new ObservableCollection<FavoriteSlotItem>(
                _viewModel.FavoriteHotkeyIds
                    .Select(key => new FavoriteSlotItem(key, _viewModel.FindByFavoriteKey(key)?.Name ?? key))
                    .ToList());
            void RenumberSlots()
            {
                for (var i = 0; i < favoriteSlots.Count; i++)
                    favoriteSlots[i].Number = i + 1;
            }
            RenumberSlots();

            var favoritesGrid = new Grid { MinHeight = 140, Margin = new Thickness(0, 0, 0, 12) };
            favoritesGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            favoritesGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            var favoritesList = new ListBox
            {
                ItemsSource = favoriteSlots,
                SelectionMode = SelectionMode.Single,
                MinHeight = 140,
                MaxHeight = 220,
                BorderThickness = new Thickness(1)
            };
            // Фон и рамка карточки, как в разметке (SettingsWindow.xaml:1052).
            ThemeBrushes.Bind(favoritesList, ListBox.BackgroundProperty, "CardBackgroundColorBrush");
            ThemeBrushes.Bind(favoritesList, ListBox.BorderBrushProperty, "BorderColorBrush");
            favoritesList.ItemTemplate = new FuncDataTemplate<FavoriteSlotItem>((item, _) =>
            {
                // Номер слота стоит в карточке цветом избранного, со скруглением 4
                // и отступом 6 на 2, а до имени 10 (SettingsWindow.xaml:1050).
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2) };
                var badgeText = new TextBlock
                {
                    FontWeight = FontWeight.Bold,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                };
                // Issue #61: тёмный текст на жёлтой плашке — кисть FavoriteTextBrush
                // (контраст к FavoriteColor по WCAG; раньше фиксированная константа #1C1917,
                // нечитаемая при тёмных пользовательских схемах).
                ThemeBrushes.Bind(badgeText, TextBlock.ForegroundProperty, "FavoriteTextBrush");
                badgeText.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(FavoriteSlotItem.Caption)));
                var badge = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 2),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = badgeText
                };
                ThemeBrushes.Bind(badge, Border.BackgroundProperty, "FavoriteBrush");
                row.Children.Add(badge);
                var name = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
                name.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(FavoriteSlotItem.Name)));
                row.Children.Add(name);
                return row;
            }, supportsRecycling: true);
            favoritesGrid.Children.Add(favoritesList);

            var favoriteButtons = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Spacing = 6,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            var slotUp = new Button
            {
                Content = IconHelper.MakeIcon("IconArrowUp", UiMetrics.IconToolbar),
                Padding = new Thickness(12, 8)
            };
            slotUp.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(slotUp, LocalizationManager.T("Settings.Hotkeys.MoveUpTooltip"));
            slotUp.Click += (_, _) =>
            {
                var idx = favoritesList.SelectedIndex;
                if (idx <= 0)
                    return;
                favoriteSlots.Move(idx, idx - 1);
                RenumberSlots();
                favoritesList.SelectedIndex = idx - 1;
            };
            var slotDown = new Button
            {
                Content = IconHelper.MakeIcon("IconArrowDown", UiMetrics.IconToolbar),
                Padding = new Thickness(12, 8)
            };
            slotDown.Styled(ControlThemes.SecondaryButton);
            ToolTip.SetTip(slotDown, LocalizationManager.T("Settings.Hotkeys.MoveDownTooltip"));
            slotDown.Click += (_, _) =>
            {
                var idx = favoritesList.SelectedIndex;
                if (idx < 0 || idx >= favoriteSlots.Count - 1)
                    return;
                favoriteSlots.Move(idx, idx + 1);
                RenumberSlots();
                favoritesList.SelectedIndex = idx + 1;
            };
            favoriteButtons.Children.Add(slotUp);
            favoriteButtons.Children.Add(slotDown);
            Grid.SetColumn(favoriteButtons, 1);
            favoritesGrid.Children.Add(favoriteButtons);
            hotkeys.Children.Add(favoritesGrid);

            // Отступы прокрутки из разметки (SettingsWindow.xaml:943);
            // боковые — 12, как в Windows (issue #174).
            var tabHotkeys = MainTab("IconKeyboardOutline", "Settings.TabHotkeys",
                SettingsScroll(hotkeys, SettingsScrollPadding, new Thickness(12, 12, 12, 0)));

            // ===== Меню «Утилиты» (issue #374): правка структуры меню =====
            var utilitiesMenu = BuildUtilitiesMenuTab();
            var tabUtilitiesMenu = MainTab("IconApps", "Settings.TabUtilitiesMenu",
                SettingsScroll(utilitiesMenu, SettingsScrollPadding, new Thickness(12, 12, 12, 0)));
            _utilitiesMenuTab = tabUtilitiesMenu;

            // ===== Логирование (issue #80 «Настройка логирования») =====
            // Список категорий с галочками и общий выключатель «CM_ON»; значения
            // читаются из trace.json и сохраняются туда же при «ОК».
            var tabLogging = MainTab("IconFileDocument", "Settings.TabLogging",
                SettingsScroll(BuildLoggingTab(), SettingsScrollPadding, new Thickness(12, 12, 12, 0)));

            // ===== О программе =====
            var about = BuildAboutTab();
            var tabAbout = MainTab("IconInformationOutline", "Settings.TabAbout",
                SettingsScroll(about, SettingsScrollPadding, new Thickness(12, 12, 12, 0)));

            // Порядок вкладок как в Windows (SettingsWindow.xaml:293 и далее,
            // плюс динамические вкладки профиля и учётных записей): настройки,
            // отображение, темы, цветовое оформление, клавиши, меню «Утилиты»,
            // платформы, ibases.v8i, базы, логирование, резервное копирование,
            // учётные записи, о программе. Issue #175 (1.0.1.128): добавлены
            // отдельные вкладки «ibases.v8i» и «Учётные записи».
            tabs.Items.Add(tabGeneral);
            tabs.Items.Add(tabDisplay);
            tabs.Items.Add(tabThemes);
            tabs.Items.Add(tabAppearance);
            tabs.Items.Add(tabHotkeys);
            tabs.Items.Add(tabUtilitiesMenu);
            tabs.Items.Add(tabPlatforms);
            tabs.Items.Add(tabIbases);
            tabs.Items.Add(tabBases);
            // Issue #175 (1.0.1.127): порядок как в Windows — «Логирование» идёт
            // перед «Резервным копированием» (раньше они были переставлены).
            tabs.Items.Add(tabLogging);
            tabs.Items.Add(tabProfile);
            tabs.Items.Add(tabAccounts);
            tabs.Items.Add(tabAbout);

            // Ссылки для навигации из поиска по настройкам (issue #201): порядок
            // совпадает с порядком добавления вкладок выше.
            _tabGeneral = tabGeneral;
            _tabDisplay = tabDisplay;
            _tabThemes = tabThemes;
            _tabAppearance = tabAppearance;
            _tabHotkeys = tabHotkeys;
            _tabUtilitiesMenu = tabUtilitiesMenu;
            _tabPlatforms = tabPlatforms;
            _tabIbases = tabIbases;
            _tabBases = tabBases;
            _tabLogging = tabLogging;
            _tabAbout = tabAbout;

            Grid.SetRow(tabs, 1);
            // Issue #175 (1.0.1.128): нижний отступ вкладок отделяет прокручиваемое
            // содержимое от кнопки «Синхронизация настроек» — края больше не
            // наезжают на её границу.
            tabs.Margin = new Thickness(0, 0, 0, 8);
            grid.Children.Add(tabs);

            // Подвал: верхний отступ 12 и зазор между кнопками 10
            // (SettingsWindow.xaml:1526-1527). Слева — вход в окно
            // «Синхронизация настроек» (п.9, 1.0.0.91).
            var footer = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            footer.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

            var syncButton = new Button
            {
                Content = LocalizationManager.T("SettingsSync.BottomButton"),
                VerticalAlignment = VerticalAlignment.Center,
                // Issue #175 (1.0.1.127): кнопка по содержимому у левого края,
                // как в Windows, а не растянутая на всю ширину подвала.
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 6)
            };
            syncButton.Styled(ControlThemes.DialogCancelButton);
            syncButton.Click += (_, _) =>
            {
                var syncWindow = new SettingsSyncWindow();
                syncWindow.ShowDialogSync(this);
            };

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 10
            };
            Grid.SetColumn(syncButton, 0);
            Grid.SetColumn(buttons, 1);
            // Подвал: единый контракт (issue #26) — «Сохранить» акцентная
            // DialogConfirmButton (заливка акцентом темы, значок и подпись —
            // контрастный TextOnAccentBrush), «Отмена» — вторичная DialogCancelButton.
            var okContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            okContent.Children.Add(IconHelper.MakeIcon("IconSave", UiMetrics.Scaled(16), "TextOnAccentBrush"));
            okContent.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Common.Save"),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            var ok = new Button
            {
                Content = okContent,
                // Числа из разметки (SettingsWindow.xaml:1527): у автора ширина
                // и высота жёсткие, а не минимум по содержимому.
                Width = 140,
                Height = 36,
                IsDefault = true,
                // Аудит UI P3a: кнопки подвала идут после содержимого вкладок.
                TabIndex = 900
            };
            ok.Styled(ControlThemes.DialogConfirmButton);
            ok.Click += (_, _) =>
            {
                // Проверка дублей идёт первой: иначе при конфликте окно
                // остаётся открытым, а часть настроек уже на диске.
                // Имена действий в сообщении о дубле берутся не из подписей вкладки:
                // там они с двоеточием на конце и в предложение не встают. Набор
                // ключей тот же, что в массиве assigned проверки WPF
                // (Views/SettingsWindow.xaml.cs): номер строки там сдвинется
                // при первом же обновлении от автора, имя переменной нет.
                var assignments = new (string Action, Controls.HotkeyBox Box)[]
                {
                    (LocalizationManager.T("Main.Enterprise"), hotkeyEnterprise),
                    (LocalizationManager.T("Main.SectionConfigurator"), hotkeyConfigurator),
                    (LocalizationManager.T("Main.Favorites"), hotkeyFavorite),
                    (LocalizationManager.T("Main.EditShort"), hotkeyEdit),
                    (LocalizationManager.T("Common.Delete"), hotkeyDelete),
                    (LocalizationManager.T("Main.ClearCache"), hotkeyClearCache),
                    (LocalizationManager.T("Main.AddBase"), hotkeyAdd),
                    (LocalizationManager.T("Main.Pin"), hotkeyPin),
                    (LocalizationManager.T("Main.AllBasesTooltip"), hotkeyShowAll),
                    (LocalizationManager.T("Main.FavoritesTooltip"), hotkeyShowFavorites),
                    (LocalizationManager.T("Main.RecentTooltip"), hotkeyShowRecent),
                    (LocalizationManager.T("Main.ClearSearch"), hotkeyClearSearch),
                    (LocalizationManager.T("Main.ClearTags"), hotkeyClearTags),
                    (LocalizationManager.T("Settings.Hotkeys.CommandPalette"), hotkeyCommandPalette),
                    // Меню закладок (issue #356): по умолчанию Ctrl+B; конфликт
                    // с другими сочетаниями проверяется наравне с ними.
                    (LocalizationManager.T("Settings.Hotkeys.BookmarksMenu"), hotkeyBookmarksMenu),
                    // Автообновление платформы 1С (функция 9, этап 0.3.9.214).
                    (LocalizationManager.T("Settings.Hotkeys.PlatformUpdate"), hotkeyPlatformUpdate),
                    // Панель информации (Ctrl+D, issue #172) участвует в проверке
                    // дублей, как и в Windows-версии (SettingsWindow.xaml.cs).
                    (LocalizationManager.T("Main.CollapseRightPanel"), hotkeyRightPanelDetails),
                    // Глобальная горячая клавиша «показать главное окно» (issue #82):
                    // конфликт с другими сочетаниями проверяется наравне с ними.
                    (LocalizationManager.T("Settings.Hotkeys.ShowWindow"), hotkeyShowWindow),
                    (LocalizationManager.T("SessionLock.Title"), hotkeySessionLock),
                    (LocalizationManager.T("AppLock.LockTitle"), hotkeyLockApp),
                    (LocalizationManager.T("Admin.CheckIntegrityTitle"), hotkeyCheckIntegrity),
                    (LocalizationManager.T("Admin.ServerConsoleTitle"), hotkeyServerConsole),
                    // Инспектор процессов 1С (issue #134, доработка ArtyoZ).
                    (LocalizationManager.T("ProcessInspector.Title"), hotkeyProcessInspector),
                    // Меню служб (issue #11, пункт 6): по умолчанию Ctrl+Shift+Alt+S;
                    // конфликт с другими сочетаниями проверяется наравне с ними.
                    (LocalizationManager.T("Settings.Hotkeys.ServicesMenu"), hotkeyServicesMenu),
                    (LocalizationManager.T("Settings.Screenshot.Title"), hotkeyScreenshot)
                };

                if (!ValidateHotkeys(assignments))
                    return;

                if (langBox.SelectedItem is LanguageInfo li &&
                    !string.Equals(li.Code, LocalizationManager.Instance.CurrentLanguage, StringComparison.Ordinal))
                {
                    _viewModel.ApplyLanguage(li.Code);
                }

                // Issue #236: сначала фиксируем предпросмотр темы (если пользователь выбрал
                // тему в галерее и нажал «Сохранить» без отдельной кнопки «Применить»),
                // чтобы ApplyColorScheme ниже не перезаписал её старой схемой.
                if (_viewModel.HasThemePreview)
                    _viewModel.CommitFullThemePreview();

                // Схема запоминается активной, иначе правка цветов держалась бы
                // только до перезапуска.
                _viewModel.ApplyColorScheme(editedScheme);

                _viewModel.ApplyPlatformSettings(paths, archBox.SelectedIndex switch
                {
                    1 => "X86",
                    2 => "Priority",
                    _ => "X64"
                });
                // Периодичность проверки обновлений (issue #116 v1.0.1.54): «значение +
                // единица» поля «Интервал» собираются в минуты (ComposeUpdateInterval);
                // пустое/некорректное значение — параметр не меняется (−1).
                var updateIntervalMinutes = int.TryParse(
                        updateIntervalValueBox.Text?.Trim(), out var intervalValue)
                    ? Models.AppSettings.ComposeUpdateInterval(
                        intervalValue,
                        updateIntervalUnitCombo.SelectedIndex >= 0
                            && updateIntervalUnitCombo.SelectedIndex <= (int)Models.UpdateCheckIntervalUnit.Days
                            ? (Models.UpdateCheckIntervalUnit)updateIntervalUnitCombo.SelectedIndex
                            : Models.UpdateCheckIntervalUnit.Minutes)
                    : -1;
                _viewModel.ApplyBehaviorSettings(
                    multipleInstancesCheck.IsChecked == true,
                    rememberLayoutCheck.IsChecked == true,
                    updateModeCombo.SelectedIndex >= 0
                        ? (AppUpdateMode)updateModeCombo.SelectedIndex
                        : AppUpdateMode.InstallOnStartup,
                    updateIntervalMinutes);

                // Сохраняем выбранный вариант сборки при обновлении (Auto / Full / Lite).
                try
                {
                    var selectedVariant = (updateVariantCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Auto";
                    var repo = AppServices.TryGetService<IInfobaseRepository>();
                    if (repo is not null)
                    {
                        var st = repo.LoadSettings();
                        st.PreferredUpdateVariant = selectedVariant;
                        repo.SaveSettings(st);
                    }
                }
                catch { }
                _viewModel.ApplyTraySettings(
                    trayIconCheck.IsChecked == true,
                    closeToTrayCheck.IsChecked == true,
                    escapeToTrayCheck.IsChecked == true,
                    notificationsCheck.IsChecked == true);
                // Уведомления о длительных операциях (issue #131): канал, отдельная
                // группа/подгруппа Telegram, порог и единица измерения.
                _viewModel.ApplyLongOperationNotificationSettings(
                    longOperationNotifyCheck.IsChecked == true,
                    longOperationChannelCombo.SelectedIndex == 1
                        ? Models.LongOperationNotificationChannels.Telegram
                        : Models.LongOperationNotificationChannels.System,
                    longOperationTargetBox.Text,
                    int.TryParse(longOperationThresholdBox.Text?.Trim(), out var longOperationThreshold)
                        ? longOperationThreshold
                        : _viewModel.LongOperationThresholdValue,
                    longOperationUnitCombo.SelectedIndex switch
                    {
                        1 => Models.LongOperationThresholdUnits.Minutes,
                        2 => Models.LongOperationThresholdUnits.Hours,
                        _ => Models.LongOperationThresholdUnits.Seconds
                    });
                // Тема приложения следует за режимом ОС (issue #108): применяется
                // сразу — наблюдатель подписывается/отписывается в сеттере свойства.
                _viewModel.ThemeFollowsOs = themeFollowsOsCheck.IsChecked == true;
                // Догоняющее выполнение пропущенных заданий (функция №7).
                _viewModel.ApplyScheduleSettings(catchUpCheck.IsChecked == true);
                _viewModel.ApplyTemplateCatalogPaths(templatePaths);
                // Дополнительные каталоги кеша 1С (issue #109): один путь в строке;
                // пустые строки и дубликаты отбрасываются в SetAdditionalCacheRoots.
                _viewModel.SetAdditionalCacheRoots((cacheRootsBox.Text ?? string.Empty)
                    .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries));
                ApplyExportFileNameSettings();

                _viewModel.AfterLaunchAction = afterLaunchBox.SelectedIndex switch
                {
                    0 => Models.AfterLaunchAction.None.ToSettingString(),
                    1 => Models.AfterLaunchAction.Minimize.ToSettingString(),
                    2 => Models.AfterLaunchAction.MinimizeToTray.ToSettingString(),
                    3 => Models.AfterLaunchAction.Close.ToSettingString(),
                    // Ничего не выбрано: значение остаётся прежним, как в WPF-версии.
                    _ => _viewModel.AfterLaunchAction
                };

                // Имя COM-коннектора 1С по шаблону версии платформы (issue #175).
                _viewModel.ComConnectorNameTemplate = comTemplateBox.Text?.Trim() ?? "";
                // Таймаут определения свойств конфигурации через COM (issue #174).
                if (int.TryParse(detectTimeoutBox.Text, out var detectTimeout))
                    _viewModel.ComDetectTimeoutMs = detectTimeout;
                // Быстрая TCP-проверка порта кластера перед COM (функция 12, 0.3.9.233).
                _viewModel.AvailabilityTcpPrecheckEnabled = precheckBox.IsChecked == true;

                // Учётные данные ИТС (issue #333): выбранная запись справочника или «Основная».
                ApplyItsAccountSelection();

                // Глубина истории запусков одной базы (issue #246).
                if (int.TryParse(historyDepthBox.Text, out var historyDepth))
                    _viewModel.MaxLaunchHistoryPerBase = historyDepth;

                // Подтверждение выполнения пользовательских действий (функция 7, 0.3.9.197).
                _viewModel.ConfirmCustomActions = confirmCustomActionsCheck.IsChecked == true;
                // Правка структуры меню «Утилиты» (issue #374).
                _viewModel.UtilitiesMenuEditingEnabled = _utilitiesMenuEditingCheck?.IsChecked == true;
                // Правка структуры меню трея (issue #62).
                _viewModel.TrayMenuEditingEnabled = _trayMenuEditingCheck?.IsChecked == true;
                // Правка структуры контекстного меню базы (issue #56).
                _viewModel.ContextMenuEditingEnabled = _contextMenuEditingCheck?.IsChecked == true;
                // Общая авторизация для всех ИБ (issue #57): раздельная по режимам запуска —
                // для «1С:Предприятия» и «Конфигуратора» свои учётные данные. Собираем из
                // подблоков вкладки «Настройки»; сеттеры VM обновляют статики лаунчера
                // и сохраняют настройки.
                _viewModel.CommonEnterpriseAuth = new InfobaseAuthSettings
                {
                    AuthenticationMode = entCommonAuthPromptRadio.IsChecked == true
                        ? AuthenticationMode.Prompt
                        : entCommonAuthOsRadio.IsChecked == true
                            ? AuthenticationMode.Windows
                            : AuthenticationMode.Credentials,
                    User = entCommonAuthUserBox.Text ?? string.Empty,
                    Password = entCommonAuthPasswordBox.Password ?? string.Empty
                };
                _viewModel.CommonConfiguratorAuth = new InfobaseAuthSettings
                {
                    AuthenticationMode = cfgCommonAuthPromptRadio.IsChecked == true
                        ? AuthenticationMode.Prompt
                        : cfgCommonAuthOsRadio.IsChecked == true
                            ? AuthenticationMode.Windows
                            : AuthenticationMode.Credentials,
                    User = cfgCommonAuthUserBox.Text ?? string.Empty,
                    Password = cfgCommonAuthPasswordBox.Password ?? string.Empty
                };

                // Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96).
                if (int.TryParse(freeSpaceWarningBox.Text, out var freeSpaceWarningGb))
                    _viewModel.MaintenanceFreeSpaceWarningGb = Math.Max(0, freeSpaceWarningGb);

                // Issue #199: время синхронизации по расписанию — список времён через запятую.
                // Невалидное значение не сохраняем (показываем предупреждение) и оставляем прежнее.
                var syncTrigger = triggerBox.SelectedIndex >= 0
                    ? triggers[triggerBox.SelectedIndex].Trigger
                    : IbasesSyncTrigger.OnStartup;
                var scheduleTimeText = scheduleBox.Text?.Trim() ?? string.Empty;
                if (syncTrigger == IbasesSyncTrigger.Schedule && !ScheduleTimeList.IsValid(scheduleTimeText))
                {
                    _viewModel.ShowWarning(LocalizationManager.T("Settings.Ibases.ScheduleTimeInvalid"));
                    scheduleTimeText = _viewModel.IbasesSyncScheduleTime;
                }

                _viewModel.ApplyIbasesSyncSettings(
                    syncModeBox.SelectedIndex >= 0 ? syncModes[syncModeBox.SelectedIndex].Mode : IbasesSyncMode.None,
                    fileBox.Text?.Trim() ?? string.Empty,
                    syncTrigger,
                    int.TryParse(intervalBox.Text, out var interval) && interval > 0 ? interval : 30,
                    scheduleTimeText,
                    backupCheck.IsChecked == true,
                    int.TryParse(keepBox.Text, out var keep) && keep > 0 ? keep : 5,
                    saveAfterEditCheck?.IsChecked == true);

                _viewModel.ApplyProfileBackupSettings(profileDirBox.Text, profileRestoreCheck.IsChecked == true);

                // Список слотов в окне это снимок, снятый при его построении.
                // Пока окно живёт, состав избранного могли изменить импорт,
                // автосинхронизация или само главное окно, если окно настроек
                // открыто немодально из трея. Поэтому снимок не пишется целиком,
                // а накладывается на текущее состояние: сохраняется заданный
                // пользователем порядок тех слотов, что ещё есть, а появившиеся
                // за это время дописываются в конец и не теряются.
                var currentSlots = _viewModel.FavoriteHotkeyIds;
                var orderedSlots = favoriteSlots
                    .Select(slot => slot.Key)
                    .Where(currentSlots.Contains)
                    .Concat(currentSlots.Where(key => favoriteSlots.All(slot => slot.Key != key)))
                    .ToList();
                _viewModel.SetFavoriteHotkeyOrder(orderedSlots);

                // Глобальная горячая клавиша «показать главное окно» (issue #82): ставим
                // сочетание до ApplyHotkeys — он завершается сохранением настроек на диск,
                // а главное окно перерегистрирует X11-захват по PropertyChanged
                // (без перезапуска), как и в Windows-версии.
                _viewModel.GlobalShowWindowHotkey = hotkeyShowWindow.Value?.Trim() ?? "";

                _viewModel.ApplyHotkeys(
                    hotkeyEnterprise.Value, hotkeyConfigurator.Value, hotkeyEdit.Value, hotkeyAdd.Value,
                    hotkeyFavorite.Value, hotkeyPin.Value, hotkeyDelete.Value, hotkeyClearCache.Value,
                    hotkeyShowAll.Value, hotkeyShowFavorites.Value, hotkeyShowRecent.Value,
                    hotkeyClearSearch.Value, hotkeyClearTags.Value, hotkeyRightPanelDetails.Value,
                    hotkeySwitchUser.Value, hotkeyFindInList.Value, hotkeySessionLock.Value, hotkeyLockApp.Value,
                    hotkeyCheckIntegrity.Value, hotkeyServerConsole.Value,
                    processInspector: hotkeyProcessInspector.Value,
                    hotkeyServices: hotkeyServices.Value,
                    servicesMenu: hotkeyServicesMenu.Value,
                    zoomIn: hotkeyZoomIn.Value,
                    zoomOut: hotkeyZoomOut.Value,
                    zoomReset: hotkeyZoomReset.Value,
                    commandPalette: hotkeyCommandPalette.Value,
                    platformUpdate: hotkeyPlatformUpdate.Value,
                    showRunning: hotkeyShowRunning.Value,
                    bookmarksMenu: hotkeyBookmarksMenu.Value,
                    collectDiagnostics: hotkeyCollectDiagnostics.Value);

                // Копия экрана (функция №30) и автозапуск при старте ОС (функция №31, Этап 8).
                _viewModel.ScreenshotHotkey = hotkeyScreenshot.Value ?? "";
                _viewModel.ScreenshotSaveDirectory = screenshotDirBox.Text?.Trim() ?? "";
                _viewModel.ApplyAutoStart(autoStartCheck.IsChecked == true);
                // Issue #198: «Сворачивать после запуска» (старт в трей/панель задач).
                _viewModel.ApplyMinimizeOnStartup(minimizeOnStartupCheck.IsChecked == true);

                // Настройки отображения применяются и сохраняются одним вызовом.
                // Видимость колонок читается из тех же элементов списка, где
                // задаётся и порядок: флажок каждой строки и есть её видимость.
                bool VisibleOf(string key) => orderItems.FirstOrDefault(o => o.Key == key)?.Visible ?? true;

                _viewModel.ApplyDisplaySettings(
                    favoritesCheck.IsChecked == true,
                    pinnedCheck.IsChecked == true,
                    tagsCheck.IsChecked == true,
                    tagPanelCheck.IsChecked == true,
                    VisibleOf("Version"),
                    VisibleOf("Configuration"),
                    VisibleOf("ConfigurationVersion"),
                    VisibleOf("LaunchMode"),
                    VisibleOf("ServerBase"),
                    VisibleOf("LastLaunch"),
                    VisibleOf("Size"),
                    VisibleOf("Modified"),
                    // Видимость колонки «Действия» (issue #158): раньше она не
                    // передавалась и колонку нельзя было ни скрыть, ни показать.
                    VisibleOf("Actions"),
                    rightPanelCheck.IsChecked == true,
                    sessionPanelCheck.IsChecked == true,
                    groupByGroupCheck.IsChecked == true,
                    emptyGroupsCheck.IsChecked == true,
                    orderItems.Select(o => o.Key).ToList(),
                    // Видимость колонки «Последняя копия» (issue #311): та же
                    // ошибка, что с «Действиями», — флажок читался, но значение
                    // не передавалось, и колонка оставалась видимой всегда.
                    VisibleOf("LastBackup"),
                    // «Действия только при наведении» (issue #128).
                    actionsHoverOnlyCheck.IsChecked == true,
                    // Линии сетки списка баз (issue #130).
                    showHorizontalGridLinesCheck.IsChecked == true,
                    showVerticalGridLinesCheck.IsChecked == true);
                _viewModel.ApplyShowBaseIcons(baseIconsCheck.IsChecked == true);
                _viewModel.ApplyStickyGroupHeaders(stickyGroupHeadersCheck.IsChecked == true);
                _viewModel.ApplyShowFavoriteSlotColumn(VisibleOf("FavoriteSlot"));
                _viewModel.ApplyConfigurationIconRules(configIconRules);

                // «Дополнение заголовка программы» (issue #28).
                _viewModel.ApplyTitleSuffixSettings(
                    titleSuffixEnabledCheck.IsChecked == true,
                    titleSuffixTemplateBox.Text ?? string.Empty);

                // «Только избранные» это режим списка, а не отдельный фильтр:
                // снятие флажка возвращает список к показу всех баз, но режим
                // «недавние» не трогает, иначе флажок отменял бы чужой выбор.
                if (favoritesOnlyCheck.IsChecked == true)
                    _viewModel.IsListModeFavorites = true;
                else if (_viewModel.IsListModeFavorites)
                    _viewModel.IsListModeAll = true;

                // Системный заголовок окна (issue #159): настройка сохраняется и применяется
                // к главному окну сразу, без перезапуска; кэш модальных окон сбрасывается,
                // чтобы и новые диалоги взяли свежее значение.
                _viewModel.UseSystemTitleBar = systemTitleBarCheck.IsChecked == true;
                _viewModel.ApplySystemTitleBar(systemTitleBarCheck.IsChecked == true);

                _viewModel.ApplyStatusBarSettings(
                    statusPathCheck.IsChecked == true,
                    statusArchCheck.IsChecked == true,
                    statusLaunchModeCheck.IsChecked == true,
                    statusPortCheck.IsChecked == true,
                    statusVersionCheck.IsChecked == true,
                    statusClientTypeCheck.IsChecked == true,
                    statusConnectionTypeCheck.IsChecked == true,
                    statusUserCheck.IsChecked == true,
                    statusIdCheck.IsChecked == true);

                _viewModel.SaveElementFonts(editedFonts);

                // Issue #146: галочка правки структуры меню «Утилиты» применена —
                // главное окно сразу перестраивает панель команд и меню.
                UtilitiesMenuEvents.RaiseLayoutChanged();

                // Issue #236: предпросмотр темы уже зафиксирован выше до ApplyColorScheme.

                // Сохраняем настройки вкладки «Логирование» в trace.json (issue #80):
                // общий выключатель «CM_ON» и галочки направлений/диагностики.
                // Значения применяются сразу — конфиг перечитывается без перезапуска.
                SaveLoggingSettingsAvalonia();

                DialogResult = true;
                Close();
            };
            // Отмена — вторичная DialogCancelButton: фон карточки, контур и текст
            // темы (единый контракт issue #26), жёсткого красного больше нет.
            var cancelContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            cancelContent.Children.Add(IconHelper.MakeIcon("IconClose", UiMetrics.Scaled(16), "SecondaryButtonTextBrush"));
            cancelContent.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Common.Cancel"),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            var cancel = new Button
            {
                Content = cancelContent,
                Width = 140,
                Height = 36,
                IsCancel = true,
                // Аудит UI P3a: «Отмена» — последняя в порядке табуляции.
                TabIndex = 1000
            };
            cancel.Styled(ControlThemes.DialogCancelButton);
            // Отмена закрывает окно так же, как крестик: DialogResult остаётся
            // ложным, и вызывающая сторона ничего не применяет. Предпросмотр темы
            // отменяется — возвращается прежняя тема без сохранения (issue #378).
            cancel.Click += (_, _) =>
            {
                _viewModel.RevertFullThemePreview();
                // Issue #145: слайдеры долей цвета применяются сразу, поэтому
                // «Отмена» возвращает исходные значения (в settings.json они не попали).
                _viewModel.GroupColorTintPercent = _originalGroupColorTintPercent;
                _viewModel.GroupColorHoverTintPercent = _originalGroupColorHoverTintPercent;
                Close();
            };

            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            footer.Children.Add(syncButton);
            footer.Children.Add(buttons);
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);

            return grid;
        }

        private static IBrush ParseBrush(string value)
        {
            try { return new SolidColorBrush(Color.Parse(value)); }
            catch (Exception) { return Brushes.Transparent; }
        }



        private static Border NewNavItem(TextBlock text) => new()
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 4),
            Margin = new Thickness(0, 0, 0, 4),
            Child = text
        };



        /// <summary>Чёрный или белый — цвет с максимальным контрастом к заданному.</summary>
        private static Color ContrastColor(Color c)
        {
            var lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
            return lum > 0.5 ? Colors.Black : Colors.White;
        }

        private static void PaintSolid(Border b, string hex) => b.Background = ParseBrush(hex);

        private static void PaintBorder(Border b, string bg, string bd)
        {
            b.Background = ParseBrush(bg);
            b.BorderBrush = ParseBrush(bd);
        }

        private static void PaintText(TextBlock t, string hex) => t.Foreground = ParseBrush(hex);

        private static void PaintTextBrush(TextBlock t, IBrush brush) => t.Foreground = brush;

        private static void PaintTextBox(TextBox t, string bg, string bd, string fg)
        {
            t.Background = ParseBrush(bg);
            t.BorderBrush = ParseBrush(bd);
            t.Foreground = ParseBrush(fg);
        }

        /// <summary>Запрашивает имя схемы отдельным окном ввода.</summary>
        private string? AskName(string title, string initial)
        {
            var dialog = new NameInputWindow(title, LocalizationManager.T("NameInput.Prompt"),
                LocalizationManager.T("Common.Ok"), initial);
            if (!dialog.ShowDialogSync(this))
                return null;

            var name = dialog.Result?.Trim();
            return string.IsNullOrEmpty(name) ? null : name;
        }

        /// <summary>
        /// Красит кнопку с учётом наведения и нажатия. Своим свойством Background
        /// этого не добиться: тема Fluent задаёт состояния вложенным стилем
        /// на части шаблона и перекрывает значение кнопки.
        /// </summary>
        private static void PaintButtonStates(Button button, IBrush normal, object hover, object pressed)
        {
            button.Background = normal;
            foreach (var (state, brush) in new[] { (":pointerover", hover), (":pressed", pressed) })
            {
                var style = new Style(x => x.OfType<Button>().Class(state)
                    .Template().OfType<ContentPresenter>());
                style.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, brush));
                button.Styles.Add(style);
            }
        }


        /// <summary>
        /// Единый правый отступ содержимого вкладок настроек (issue #174, 1.0.1.129):
        /// <see cref="UiMetrics.SettingsContentRightPadding"/> = базовый запас под
        /// скроллбар плюс боковое поле. Все прокрутки вкладок используют одно и то
        /// же значение, поэтому правые края галочек и полей совпадают.
        /// </summary>
        private static Thickness SettingsScrollPadding =>
            new(0, 0, UiMetrics.SettingsContentRightPadding, 0);

        /// <summary>
        /// Прокручиваемое содержимое вкладки настроек: единый правый отступ,
        /// отключённая горизонтальная прокрутка и оверлейный вертикальный скроллбар.
        /// </summary>
        /// <remarks>
        /// Отступ задаётся <see cref="Border"/> ВНУТРИ прокрутки, а не
        /// <see cref="ScrollViewer.Padding"/>. Причина — issue #174 (1.0.1.133):
        /// в Avalonia 11 <c>ScrollContentPresenter.MeasureOverride</c> меряет
        /// содержимое полной шириной области прокрутки (Padding не вычитается),
        /// а <c>ArrangeOverride</c> укладывает его уже с вычтенным Padding. Из-за
        /// расхождения «измерено шире, уложено уже» любой растянутый ребёнок —
        /// переключатель с переносимой подписью — просит DesiredSize больше
        /// доступной ширины. Вертикальный StackPanel укладывает такого ребёнка
        /// его собственной шириной (<c>Math.Max(finalSize.Width, DesiredSize.Width)</c>),
        /// и дорожка переключателя уезжает за правый край ровно на правый Padding
        /// (на скриншоте — 48 DIP). <see cref="Border"/> вычитает Padding и при
        /// измерении, и при укладке, поэтому измеренная и уложенная ширины
        /// совпадают и дорожка не может выйти за границу контента.
        /// </remarks>
        private static ScrollViewer SettingsScroll(Control content, Thickness padding,
            Thickness? margin = null)
        {
            return new ScrollViewer
            {
                Content = new Border { Child = content, Padding = padding },
                Margin = margin ?? default,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                // Issue #174 (1.0.1.130): горизонтальная прокрутка выключена.
                // Пока она была Auto, содержимое мерилось бесконечной шириной,
                // TextWrapping у длинных подписей не срабатывал, и подпись
                // выносила дорожку переключателя за правый край окна.
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                // Issue #174 (1.0.1.132): вертикальная полоса — оверлей
                // (AllowAutoHide), поэтому её появление не отнимает ширину
                // у контента: правый отступ уже включает ScrollBarWidth.
                AllowAutoHide = true
            };
        }

        /// <summary>
        /// Вложенная вкладка раздела настроек: значок и подпись в заголовке,
        /// содержимое в своей прокрутке. Повторяет заголовки подвкладок WPF.
        /// </summary>
        /// <param name="nestedInInset">
        /// Подвкладка лежит внутри контейнера, который уже даёт внешнее боковое поле
        /// (<see cref="UiMetrics.SettingsSideInset"/>). Тогда слева padding не нужен,
        /// а справа достаточно <see cref="UiMetrics.SettingsContentRightPadding"/>:
        /// суммарный правый край остаётся тем же, что у обычных вкладок.
        /// </param>
        private static TabItem SubTab(string titleKey, string tooltipKey, string iconKey,
            Control content, bool nestedInInset = false)
        {
            // Кегль и насыщенность подписи задаёт тема SettingsSubTabItem,
            // как стиль разметки (SettingsWindow.xaml:227).
            // Issue #174 (1.0.1.129): правый отступ подвкладок приведён к единому
            // значению вкладок (раньше был 4 DIP — галочки «прыгали» к краю).
            // Issue #174 (1.0.1.133): отступ задаётся Border внутри прокрутки
            // (SettingsScroll), иначе измерение шире укладки и дорожка
            // переключателя уезжает за правый край на величину Padding.
            var tab = new TabItem
            {
                Content = SettingsScroll(
                    content,
                    nestedInInset
                        ? new Thickness(0, 4, UiMetrics.SettingsContentRightPadding, 4)
                        : new Thickness(UiMetrics.SettingsSideInset, 4,
                            UiMetrics.SettingsContentTotalRightInset, 4))
            };
            tab.Styled(ControlThemes.SettingsSubTabItem);
            // Кегль подписи масштабируется компактным режимом: с полным кеглем
            // пять вкладок не влезают в ряд, а перенос строки у UniformGrid
            // невозможен. Местное значение старше темы, поэтому ставится здесь.
            tab.FontSize = UiMetrics.ScaledFont(12);

            var icon = IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(UiMetrics.IconControl), out var path);
            path.Bind(Avalonia.Controls.Shapes.Shape.FillProperty,
                new Avalonia.Data.Binding(nameof(TabItem.Foreground)) { Source = tab });

            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children =
                {
                    icon,
                    new TextBlock
                    {
                        Text = LocalizationManager.T(titleKey),
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };
            ToolTip.SetTip(header, LocalizationManager.T(tooltipKey));
            tab.Header = header;
            return tab;
        }

        /// <summary>
        /// Карточка группы настроек по шаблону GroupBox из тем автора
        /// (DarkTheme.xaml:821): шапка с заголовком и тело под ней, общая рамка
        /// и скругление 6.
        /// </summary>
        private static Control SettingsGroup(string header, Control content, Thickness padding, double bottom)
        {
            var title = new TextBlock { Text = header, FontWeight = FontWeight.SemiBold };
            ThemeBrushes.Bind(title, TextBlock.ForegroundProperty, "TextPrimaryBrush");

            var headerBorder = new Border
            {
                Child = title,
                Padding = new Thickness(8, 4),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8)
            };
            ThemeBrushes.Bind(headerBorder, Border.BackgroundProperty, "CardBackgroundColorBrush");
            ThemeBrushes.Bind(headerBorder, Border.BorderBrushProperty, "BorderColorBrush");

            var bodyBorder = new Border
            {
                Child = content,
                Padding = padding,
                BorderThickness = new Thickness(1, 0, 1, 1),
                CornerRadius = new CornerRadius(0, 0, 6, 6)
            };
            ThemeBrushes.Bind(bodyBorder, Border.BackgroundProperty, "CardBackgroundColorBrush");
            ThemeBrushes.Bind(bodyBorder, Border.BorderBrushProperty, "BorderColorBrush");
            // Цвет текста содержимого задаёт сама карточка, как TextElement.Foreground
            // в шаблоне (DarkTheme.xaml:843): иначе подписи внутри достаются
            // от штатной темы и не следуют за цветовой схемой.
            ThemeBrushes.Bind(bodyBorder, Avalonia.Controls.Documents.TextElement.ForegroundProperty, "TextPrimaryBrush");

            var grid = new Grid { Margin = new Thickness(0, 0, 0, bottom) };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));
            Grid.SetRow(bodyBorder, 1);
            grid.Children.Add(headerBorder);
            grid.Children.Add(bodyBorder);
            return grid;
        }

        /// <summary>
        /// Содержимое кнопки из разметки: цветной значок 16 и подпись рядом,
        /// зазор 6 (SettingsWindow.xaml:394 и далее).
        /// </summary>
        private static Control IconTextContent(string iconKey, string iconColor, string textKey)
        {
            var icon = IconHelper.MakeIcon(iconKey, 16, Themes.ThemeBrushes.FromSpec(iconColor));
            icon.Margin = new Thickness(0, 0, 6, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    icon,
                    new TextBlock
                    {
                        Text = LocalizationManager.T(textKey),
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };
        }


        /// <summary>Заголовок группы настроек на вкладке.</summary>
        private static TextBlock GroupTitle(string text) => new()
        {
            Text = text,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 12, 0, 2)
        };


        /// <summary>
        /// Подпись и ссылка под ней. Ссылка открывается системным обработчиком:
        /// в версии для Windows это делает OnAboutLink_Click, которого
        /// в Linux-сборке нет.
        /// </summary>
        private StackPanel LinkBlock(string caption, string url)
        {
            var block = new StackPanel();
            var captionBlock = new TextBlock
            {
                Text = caption,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            };
            ThemeBrushes.Bind(captionBlock, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            block.Children.Add(captionBlock);

            var link = new TextBlock
            {
                Text = url,
                TextDecorations = TextDecorations.Underline,
                Cursor = new Cursor(StandardCursorType.Hand),
                TextWrapping = TextWrapping.Wrap,
                // По умолчанию TextBlock растягивается на всю ширину строки,
                // и тогда Bounds шире нарисованного текста. Проверка попадания
                // ниже считает по Bounds, поэтому ширина прижимается к тексту.
                HorizontalAlignment = HorizontalAlignment.Left
            };
            ThemeBrushes.Bind(link, TextBlock.ForegroundProperty, "AccentBrush");
            link.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton != MouseButton.Left)
                    return;
                // Отпускание вне текста щелчком не считается: Avalonia
                // захватывает указатель при нажатии, и без этой проверки
                // ссылка срабатывала после перетаскивания далеко в сторону.
                // В версии для Windows этого нет: там MouseLeftButtonUp
                // без захвата, и отпускание вне элемента до ссылки не доходит.
                var point = e.GetPosition(link);
                if (point.X < 0 || point.Y < 0
                    || point.X > link.Bounds.Width || point.Y > link.Bounds.Height)
                    return;
                if (!Services.OneCLauncher.OpenUrl(url))
                    ShowAboutMessage(LocalizationManager.T("Settings.About.LinkOpenFailed"));
            };
            block.Children.Add(link);
            return block;
        }

        /// <summary>
        /// Пояснение под заголовком: кегль 12 и вторичный цвет темы, как
        /// в разметке (SettingsWindow.xaml:495 и далее). Нижний отступ там
        /// разный по местам, поэтому задаётся вызывающим кодом.
        /// </summary>
        private static TextBlock Hint(string text, double bottom = 4)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, bottom)
            };
            Themes.ThemeBrushes.Bind(block, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            return block;
        }

        /// <summary>
        /// Собирает вкладку «Темы» (0.3.12.62): галерея карточек встроенных тем (палитра,
        /// кнопки окна в стиле темы, иконки её набора) и тонкая настройка — переопределение
        /// набора иконок и стиля кнопок окна. Выбор применяется мгновенно и сохраняется в
        /// AppSettings; редактор палитры и предпросмотр показывают схему выбранной темы.
        /// Блок отделён от вкладки «Цветовое оформление», которая редактирует только цвета.
        /// </summary>
        private TabItem BuildThemesTab(Action<ColorScheme> setEditedScheme, Action? refreshEditedScheme)
        {
            // Режим «предпросмотр → Применить/Отмена» (issue #378): запоминаем тему
            // до входа в галерею, чтобы «Отмена» вернула её без сохранения.
            _viewModel.BeginThemePreview();

            var themesPanel = new StackPanel { Spacing = 6 };
            themesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.FullTheme")));

            var gallery = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            var iconCombo = new ComboBox { MinWidth = 240, Margin = new Thickness(10, 0, 0, 6) };
            var buttonCombo = new ComboBox { MinWidth = 240, Margin = new Thickness(10, 0, 0, 0) };
            var suppressOverrides = false;

            // Кнопки «Предпросмотр»/«Применить»/«Отмена» под галереей (issue #378):
            // активны, пока есть тема в предпросмотре (не закоммичена и не отменена).
            var previewButton = new Button
            {
                Content = LocalizationManager.T("Settings.ThemePreview.Preview"),
                Padding = new Thickness(12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                IsEnabled = false
            };
            var applyButton = new Button
            {
                Content = LocalizationManager.T("Settings.Themes.ApplyWithoutClose"),
                Padding = new Thickness(12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                IsEnabled = false
            };
            var cancelButton = new Button
            {
                Content = LocalizationManager.T("Settings.Themes.RevertPreview"),
                Padding = new Thickness(12, 6),
                IsEnabled = false
            };
            void UpdatePreviewButtons()
            {
                previewButton.IsEnabled = _viewModel.HasThemePreview;
                applyButton.IsEnabled = _viewModel.HasThemePreview;
                cancelButton.IsEnabled = _viewModel.HasThemePreview;
            }
            previewButton.Click += (_, _) =>
            {
                var theme = ThemeManager.CurrentFullTheme;
                if (theme is null)
                    return;
                var win = new ThemePreviewWindow(_viewModel, theme);
                win.ShowDialogSync(this);
                // После закрытия окна предпросмотра галерея и кнопки отражают результат.
                RefreshGallery();
                RefreshOverrides();
                UpdatePreviewButtons();
            };
            applyButton.Click += (_, _) =>
            {
                _viewModel.CommitFullThemePreview();
                RefreshGallery();
                RefreshOverrides();
                UpdatePreviewButtons();
            };
            cancelButton.Click += (_, _) =>
            {
                _viewModel.RevertFullThemePreview();
                setEditedScheme(_viewModel.ActiveColorScheme.Clone());
                refreshEditedScheme?.Invoke();
                RefreshGallery();
                RefreshOverrides();
                UpdatePreviewButtons();
            };

            void RefreshOverrides()
            {
                var theme = ThemeManager.CurrentFullTheme ?? ThemeFeatureMap.Resolve(null);
                var byTheme = LocalizationManager.T("Settings.ByTheme");
                suppressOverrides = true;
                try
                {
                    FillOverrideCombo(iconCombo,
                        $"{byTheme} ({LocalizationManager.T(ThemeFeatureMap.IconSetDisplayKey(theme.Icons))})",
                        ThemeFeatureMap.SelectableIconSets.Select(set => (ThemeFeatureMap.IconSetId(set),
                            LocalizationManager.T(ThemeFeatureMap.IconSetDisplayKey(set)))),
                        ThemeManager.IconSetOverride is { } iconSet ? ThemeFeatureMap.IconSetId(iconSet) : string.Empty);
                    FillOverrideCombo(buttonCombo,
                        $"{byTheme} ({LocalizationManager.T(ThemeFeatureMap.ButtonStyleNameKey(theme.ButtonStyle))})",
                        ThemeFeatureMap.SelectableButtonStyles.Select(style => (ThemeFeatureMap.ButtonStyleId(style),
                            LocalizationManager.T(ThemeFeatureMap.ButtonStyleNameKey(style)))),
                        ThemeManager.WindowButtonStyleOverride is { } buttonStyle
                            ? ThemeFeatureMap.ButtonStyleId(buttonStyle)
                            : string.Empty);
                }
                finally
                {
                    suppressOverrides = false;
                }
            }

            void RefreshGallery()
            {
                gallery.Children.Clear();
                var currentId = ThemeManager.CurrentFullTheme?.Id ?? ThemeCatalog.BuiltIn[0].Id;
                foreach (var theme in ThemeCatalog.BuiltIn)
                {
                    var selected = string.Equals(theme.Id, currentId, StringComparison.OrdinalIgnoreCase);
                    var card = BuildThemeCard(theme, selected);
                    var themeId = theme.Id;
                    card.Tapped += (_, _) =>
                    {
                        // Сбрасываем ручные переопределения в «По теме», чтобы выбор
                        // полноценной темы сразу применял её иконки и стиль кнопок окна.
                        if (ThemeManager.IconSetOverride is not null || ThemeManager.WindowButtonStyleOverride is not null)
                            _viewModel.ApplyThemeOverrides(string.Empty, string.Empty);
                        // Предпросмотр темы: применяем без сохранения (issue #378).
                        _viewModel.PreviewFullTheme(themeId);
                        // Issue #236: берём палитру из предпросматриваемой темы (а не из
                        // ещё не обновлённого _settings.ActiveColorScheme), иначе «Сохранить»
                        // перезапишет выбранную тему старой палитрой.
                        setEditedScheme((ThemeManager.CurrentFullTheme?.Scheme ?? _viewModel.ActiveColorScheme).Clone());
                        refreshEditedScheme?.Invoke();
                        RefreshGallery();
                        RefreshOverrides();
                        UpdatePreviewButtons();
                    };
                    gallery.Children.Add(card);
                }
            }

            void OnOverrideChanged()
            {
                if (suppressOverrides)
                    return;
                var iconSet = (iconCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
                var buttonStyle = (buttonCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
                _viewModel.ApplyThemeOverrides(iconSet, buttonStyle);
            }

            iconCombo.SelectionChanged += (_, _) => OnOverrideChanged();
            buttonCombo.SelectionChanged += (_, _) => OnOverrideChanged();
            RefreshGallery();
            RefreshOverrides();

            themesPanel.Children.Add(gallery);
            // Кнопки «Применить»/«Отмена» под галереей (issue #378): выбор темы по клику
            // не сохраняется сразу; «Применить» фиксирует предпросмотр, «Отмена» возвращает
            // прежнюю тему без сохранения.
            var previewButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8),
                Children = { previewButton, applyButton, cancelButton }
            };
            themesPanel.Children.Add(previewButtons);
            // Пояснение к полноценной теме (issue #376): тема задаёт цвета, модель кнопок
            // управления окном и набор иконок целиком. На WPF тот же текст — под галереей.
            themesPanel.Children.Add(Hint(LocalizationManager.T("Settings.Themes.SimplifiedHint"), bottom: 12));

            // Тонкая настройка темы: набор иконок и стиль кнопок окна независимо от темы.
            themesPanel.Children.Add(GroupTitle(LocalizationManager.T("Settings.ThemeCustomize")));
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,Auto"),
                RowDefinitions = new RowDefinitions("Auto,Auto"),
                Margin = new Thickness(0, 4, 0, 6)
            };
            var iconLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.IconSetOverride"),
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 170
            };
            var buttonLabel = new TextBlock
            {
                Text = LocalizationManager.T("Settings.WindowButtonStyleOverride"),
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 170
            };
            Grid.SetRow(iconLabel, 0);
            Grid.SetColumn(iconCombo, 1);
            Grid.SetRow(buttonLabel, 1);
            Grid.SetRow(buttonCombo, 1);
            Grid.SetColumn(buttonCombo, 1);
            grid.Children.Add(iconLabel);
            grid.Children.Add(iconCombo);
            grid.Children.Add(buttonLabel);
            grid.Children.Add(buttonCombo);
            themesPanel.Children.Add(grid);
            themesPanel.Children.Add(Hint(LocalizationManager.T("Settings.ThemeCustomize.Description"), bottom: 12));

            return MainTab("IconTheme", "Settings.TabThemes",
                SettingsScroll(themesPanel, SettingsScrollPadding, new Thickness(12, 12, 12, 0)));
        }

        /// <summary>Заполняет список переопределения: «По теме (…)» и варианты; выбирает текущий.</summary>
        private static void FillOverrideCombo(ComboBox combo, string byThemeText,
            IEnumerable<(string Id, string Name)> options, string currentId)
        {
            var items = new List<ComboBoxItem> { new() { Content = byThemeText, Tag = string.Empty } };
            items.AddRange(options.Select(o => new ComboBoxItem { Content = o.Name, Tag = o.Id }));
            combo.ItemsSource = items;
            combo.SelectedItem = items.FirstOrDefault(i => (string?)i.Tag == currentId) ?? items[0];
        }

        /// <summary>
        /// Геометрия иконки или глифа в заданном наборе — для предпросмотра чужой темы.
        /// Базовые ключи приложения переопределены активным набором, поэтому вариант
        /// Fluent берётся прямо из словаря Themes/Icons.axaml.
        /// </summary>
        internal static Geometry? PreviewGeometry(string key, IconSet set, bool back = false)
        {
            if (Application.Current is not { } app)
                return null;
            if (set != IconSet.Fluent)
            {
                var setKey = ThemeFeatureMap.IconKeyForSet(back ? ThemeFeatureMap.BackLayerKey(key) : key, set);
                if (app.TryGetResource(setKey, null, out var res) && res is Geometry g)
                    return g;
                if (back)
                    return null;
            }
            else if (back)
            {
                return null;
            }
            foreach (var provider in app.Resources.MergedDictionaries)
            {
                if (provider is Avalonia.Markup.Xaml.Styling.ResourceInclude include &&
                    include.Source is not null &&
                    include.Source.ToString().EndsWith("Themes/Icons.axaml", StringComparison.OrdinalIgnoreCase) &&
                    include.Loaded is IResourceDictionary dict &&
                    dict.TryGetValue(key, out var value) && value is Geometry baseGeometry)
                    return baseGeometry;
            }
            return null;
        }

        internal static IBrush HexBrush(string hex)
            => Color.TryParse(hex, out var color) ? new SolidColorBrush(color) : Brushes.Transparent;

        /// <summary>Карточка темы в галерее (палитра, кнопки окна, иконки набора, имя).</summary>
        private static Border BuildThemeCard(ThemeDefinition theme, bool selected)
        {
            var colors = ThemeFeatureMap.PreviewColors(theme);
            var accent = HexBrush(colors.Accent);
            var text = HexBrush(colors.Text);
            var name = LocalizationManager.T(ThemeFeatureMap.ThemeNameKey(theme.Id));

            var macOs = theme.ButtonStyle == WindowButtonStyle.MacOS;
            var windowButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = macOs ? HorizontalAlignment.Left : HorizontalAlignment.Right
            };
            foreach (var glyph in macOs
                         ? new[] { "GlyphWindowClose", "GlyphWindowMinimize", "GlyphWindowMaximize" }
                         : new[] { "GlyphWindowMinimize", "GlyphWindowMaximize", "GlyphWindowClose" })
                windowButtons.Children.Add(BuildMiniWindowButton(theme, glyph, colors));

            var titleBar = new Border
            {
                Background = HexBrush(colors.Card),
                BorderBrush = HexBrush(colors.Border),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(6, 6, 0, 0),
                Padding = new Thickness(6, 4),
                Child = windowButtons
            };

            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 8, 0, 6) };
            foreach (var hex in new[] { colors.Accent, colors.Card, colors.Text })
            {
                swatches.Children.Add(new Border
                {
                    Width = 22,
                    Height = 10,
                    CornerRadius = new CornerRadius(3),
                    Background = HexBrush(hex),
                    BorderBrush = HexBrush(colors.Border),
                    BorderThickness = new Thickness(1)
                });
            }

            var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var key in ThemeFeatureMap.PreviewIconKeys)
                icons.Children.Add(BuildMiniIcon(key, theme.Icons, text));

            var caption = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            if (selected)
            {
                var check = BuildMiniIcon("IconCheck", IconSet.Fluent, accent);
                check.Width = check.Height = 14;
                caption.Children.Add(check);
            }
            caption.Children.Add(new TextBlock
            {
                Text = name,
                Foreground = text,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });

            var body = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            body.Children.Add(swatches);
            body.Children.Add(icons);
            body.Children.Add(caption);
            var content = new StackPanel();
            content.Children.Add(titleBar);
            content.Children.Add(body);

            var card = new Border
            {
                Width = 168,
                Margin = new Thickness(0, 0, 10, 10),
                CornerRadius = new CornerRadius(8),
                Background = HexBrush(colors.Background),
                BorderBrush = selected ? accent : HexBrush(colors.Border),
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = content
            };
            ToolTip.SetTip(card, name);
            return card;
        }

        /// <summary>Мини-кнопка управления окном в стиле темы (для карточки галереи).</summary>
        internal static Control BuildMiniWindowButton(ThemeDefinition theme, string glyphKey,
            ThemeFeatureMap.ThemePreviewColors colors)
        {
            var close = glyphKey == "GlyphWindowClose";
            if (theme.ButtonStyle == WindowButtonStyle.MacOS)
            {
                var traffic = close ? "#FF5F57" : glyphKey == "GlyphWindowMinimize" ? "#FEBC2E" : "#28C840";
                return new Avalonia.Controls.Shapes.Ellipse
                {
                    Width = 11,
                    Height = 11,
                    Margin = new Thickness(0, 0, 5, 0),
                    Fill = HexBrush(traffic)
                };
            }

            var metrics = ThemeFeatureMap.ButtonMetrics(theme.ButtonStyle);
            IBrush background;
            IBrush glyphBrush = HexBrush(colors.Text);
            if (theme.ButtonStyle == WindowButtonStyle.WindowsXp)
            {
                // Классические кнопки XP: синие объёмные, «закрыть» — красная.
                background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse(close ? "#E87A5D" : "#5A8EF0"), 0),
                        new GradientStop(Color.Parse(close ? "#C2361A" : "#1F55C9"), 1)
                    }
                };
                glyphBrush = Brushes.White;
            }
            else if (close)
            {
                background = HexBrush(metrics.CloseHoverHex);
                glyphBrush = Brushes.White;
            }
            else if (theme.ButtonStyle is WindowButtonStyle.Material or WindowButtonStyle.Glass)
            {
                background = HexBrush(metrics.HoverHex);
            }
            else
            {
                background = Brushes.Transparent;
            }

            var size = theme.ButtonStyle is WindowButtonStyle.Classic or WindowButtonStyle.WindowsXp ? 14.0 : 15.0;
            var radius = theme.ButtonStyle switch
            {
                WindowButtonStyle.Classic => 0,
                WindowButtonStyle.WindowsXp => 3,
                WindowButtonStyle.Minimal => 3,
                _ => size / 2
            };
            return new Border
            {
                Width = size,
                Height = size,
                Margin = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(radius),
                Background = background,
                BorderBrush = theme.ButtonStyle == WindowButtonStyle.WindowsXp ? Brushes.White : null,
                BorderThickness = new Thickness(theme.ButtonStyle == WindowButtonStyle.WindowsXp ? 1 : 0),
                Child = new Avalonia.Controls.Shapes.Path
                {
                    Width = 7,
                    Height = 7,
                    Stretch = Stretch.Uniform,
                    Stroke = glyphBrush,
                    StrokeThickness = 1.3,
                    StrokeLineCap = PenLineCap.Round,
                    Data = PreviewGeometry(glyphKey, theme.Icons),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        /// <summary>Мини-иконка набора темы: фоновый слой (Glass), основной и «блик» (Windows XP).</summary>
        internal static Viewbox BuildMiniIcon(string key, IconSet set, IBrush fill)
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            if (PreviewGeometry(key, set, back: true) is { } back)
                canvas.Children.Add(new Avalonia.Controls.Shapes.Path
                {
                    Data = back,
                    Fill = fill,
                    Opacity = ThemeFeatureMap.BackLayerOpacity
                });
            var front = PreviewGeometry(key, set);
            canvas.Children.Add(new Avalonia.Controls.Shapes.Path { Data = front, Fill = fill });
            if (ThemeFeatureMap.IconGloss(set) is { } gloss && front is not null)
            {
                canvas.Children.Add(new Avalonia.Controls.Shapes.Path
                {
                    Data = front,
                    Fill = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.Parse(gloss.Top), 0),
                            new GradientStop(Color.Parse(gloss.Bottom), gloss.Stop)
                        }
                    }
                });
            }
            return new Viewbox { Width = 18, Height = 18, Child = canvas };
        }

        /// <summary>
        /// Вкладка окна: значок 18 и подпись, содержимое как есть.
        /// Значок красится подписью, как в разметке (SettingsWindow.xaml:296).
        /// </summary>
        private static TabItem MainTab(string iconKey, string titleKey, Control content,
            bool groupHeader = false)
        {
            var tab = new TabItem { Content = content };
            // Аудит UI P1-1: заголовок группы «Настройки» — нейтральный, без плашки.
            tab.Styled(groupHeader
                ? ControlThemes.SettingsGroupTabItem
                : ControlThemes.SettingsTabItem);
            // Ширина, кегль и значок вкладки уменьшаются в компактном режиме.
            // Issue #175 (1.0.1.128): ширина увеличена с 235 до 260 DIP и задан
            // MinWidth, чтобы заголовок «Резервное копирование» (и другие длинные
            // подписи) не обрезался. Паддинг заголовка не даёт тексту липнуть
            // к правой границе вкладки.
            tab.Width = UiMetrics.Scaled(260);
            tab.MinWidth = UiMetrics.Scaled(240);
            tab.Padding = new Thickness(12, 10);
            tab.FontSize = UiMetrics.ScaledFont(13);

            var icon = IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(UiMetrics.IconToolbar), out var path);
            path.Bind(Avalonia.Controls.Shapes.Shape.FillProperty,
                new Avalonia.Data.Binding(nameof(TabItem.Foreground)) { Source = tab });
            icon.Margin = new Thickness(0, 0, 8, 0);

            tab.Header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    icon,
                    new TextBlock { Text = LocalizationManager.T(titleKey), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(0, 0, 4, 0) }
                }
            };
            return tab;
        }

        /// <summary>
        /// Переключатель настройки: подпись слева, дорожка справа. В разметке
        /// это ToggleButton со стилем SettingsToggle, а не флажок.
        /// </summary>
        private static ToggleButton SettingsSwitch(string textKey, bool value,
            string? iconKey = null, string? iconColor = null, string? helpTextKey = null)
        {
            var caption = new TextBlock
            {
                Text = LocalizationManager.T(textKey),
                VerticalAlignment = VerticalAlignment.Center,
                // Issue #174 (1.0.1.132): подпись растягивается по звёздной колонке
                // и может сжиматься до нуля — только так длинный текст переносится
                // по словам при любой ширине окна, не выталкивая дорожку за край.
                // 1.0.1.133: обрезка многоточием явно выключена — подпись именно
                // переносится, а не усекается; инвариант закреплён тестом.
                HorizontalAlignment = HorizontalAlignment.Stretch,
                MinWidth = 0,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.None
            };

            // Значок слева от подписи и его цвет заданы в разметке числом
            // у каждого переключателя (SettingsWindow.xaml:500 и далее).
            Control content;
            if (iconKey is null && helpTextKey is null)
            {
                content = caption;
            }
            else
            {
                // Issue #102: Grid (Auto,*,Auto) вместо горизонтального StackPanel —
                // StackPanel отдаёт подписи бесконечную ширину, из-за чего перенос
                // (TextWrapping.Wrap) не срабатывает и длинный текст обрезается.
                var grid = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
                };
                // Issue #174 (1.0.1.132): звёздная колонка подписи не должна
                // раздуваться содержимым — MinWidth=0 разрешает сжатие до нуля.
                grid.ColumnDefinitions[1].MinWidth = 0;
                var captionColumn = 0;
                if (iconKey is not null)
                {
                    var icon = IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(16),
                        Themes.ThemeBrushes.FromSpec(iconColor ?? "@TextSecondaryBrush"));
                    icon.Margin = new Thickness(0, 0, 8, 0);
                    icon.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(icon, 0);
                    grid.Children.Add(icon);
                    captionColumn = 1;
                }
                Grid.SetColumn(caption, captionColumn);
                grid.Children.Add(caption);
                // Пояснение пункта выносим под знак «?» рядом с подписью (как в WPF).
                if (helpTextKey is not null)
                {
                    var help = new HelpLink
                    {
                        HelpText = LocalizationManager.T(helpTextKey),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(6, 0, 0, 0)
                    };
                    Grid.SetColumn(help, captionColumn + 1);
                    grid.Children.Add(help);
                }
                content = grid;
            }

            var toggle = new ToggleButton
            {
                Content = content,
                IsChecked = value,
                // Issue #174 (1.0.1.132): строка переключателя занимает всю ширину
                // контейнера, а содержимое растягивается по звёздной колонке.
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinWidth = 0
            };
            toggle.Styled(ControlThemes.SettingsToggle);
            return toggle;
        }

        private static ToggleButton DisplayCheck(string textKey, bool value,
            string? iconKey = null, string? iconColor = null)
        {
            var toggle = SettingsSwitch(textKey, value, iconKey, iconColor);
            // Нижнее поле у всех переключателей раздела одинаковое
            // (SettingsWindow.xaml:498 и далее).
            toggle.Margin = new Thickness(0, 0, 0, 6);
            return toggle;
        }

        /// <summary>
        /// Подписывает радиокнопку полноценной темы (Задача 3): при её выборе вызывается
        /// <paramref name="onTheme"/> с идентификатором темы. Повторная отрисовка гасится
        /// проверкой <c>IsChecked</c> (событие срабатывает и при снятии отметки).
        /// </summary>
        private static void ThemeChanged(RadioButton button, string themeId, Action<string> onTheme)
        {
            button.IsCheckedChanged += (_, _) =>
            {
                if (button.IsChecked != true)
                    return;
                onTheme(themeId);
            };
        }

        /// <summary>Радиокнопка с TwoWay-привязкой к свойству ViewModel (режим сессии).</summary>
        private RadioButton Radio(string groupName, string path, string content)
        {
            var r = new RadioButton { Content = content, GroupName = groupName, Margin = new Thickness(0, 0, 12, 0) };
            r.Bind(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Avalonia.Data.Binding(path) { Mode = Avalonia.Data.BindingMode.TwoWay });
            return r;
        }


        /// <summary>
        /// Содержимое вкладки «Меню „Утилиты“» (issue #374): чекбокс правки структуры
        /// и кнопка «Настроить структуру…» (открывает редактор компоновки).
        /// </summary>
        private Control BuildUtilitiesMenuTab()
        {
            var panel = new StackPanel { Spacing = 6 };

            // Общее описание вкладки (issue #56): здесь настраиваются и меню «Утилиты»,
            // и контекстное меню базы.
            panel.Children.Add(Hint(LocalizationManager.T("Settings.UtilitiesMenu.Hint"), bottom: 10));

            // Меню «Утилиты» (issue #374; компоновка — issue #152).
            panel.Children.Add(GroupSectionHeader("Settings.UtilitiesMenu.GroupTitle"));
            _utilitiesMenuEditingCheck = SettingsSwitch(
                "Settings.MenuEditing.Enabled", _viewModel.UtilitiesMenuEditingEnabled,
                "IconApps", "@InfoBrush", "Settings.UtilitiesMenu.EditingEnabledTooltip");
            var utilitiesEditButton = MenuEditButton(
                "IconTune", "Settings.UtilitiesMenu.EditButton", OpenUtilitiesMenuEditor);
            panel.Children.Add(MenuSettingsRow(
                _utilitiesMenuEditingCheck, utilitiesEditButton,
                "Settings.UtilitiesMenu.EditingEnabledTooltip"));

            // Группа «Мои программы» (issue #91; компоновка — issue #152).
            panel.Children.Add(GroupSectionHeader("Launch.CustomPrograms.Header"));
            // Issue #158: ключа IconCog нет в наборах иконок (резолвер откатывался на
            // «папку») — используем существующую шестерёнку IconSettings.
            var customProgramsButton = MenuEditButton(
                "IconSettings", "Launch.CustomPrograms.SettingsButton", OpenCustomProgramsEditor);
            panel.Children.Add(MenuSettingsRow(
                null, customProgramsButton, "Launch.CustomPrograms.SettingsHint"));

            // Контекстное меню базы (issue #56; компоновка — issue #152).
            panel.Children.Add(GroupSectionHeader("Settings.ContextMenu.GroupTitle"));
            _contextMenuEditingCheck = SettingsSwitch(
                "Settings.MenuEditing.Enabled", _viewModel.ContextMenuEditingEnabled,
                "IconApps", "@PurpleAccentBrush", "Settings.ContextMenu.EditingEnabledTooltip");
            var contextEditButton = MenuEditButton(
                "IconApps", "Settings.ContextMenu.EditButton", OpenContextMenuEditor);
            panel.Children.Add(MenuSettingsRow(
                _contextMenuEditingCheck, contextEditButton, "Settings.ContextMenu.Hint"));

            // Меню трея (issue #62; компоновка — issue #152).
            panel.Children.Add(GroupSectionHeader("Settings.TrayMenu.GroupTitle"));
            _trayMenuEditingCheck = SettingsSwitch(
                "Settings.MenuEditing.Enabled", _viewModel.TrayMenuEditingEnabled,
                "IconTrayFull", "@InfoBrush", "Settings.TrayMenu.EditingEnabledTooltip");
            var trayEditButton = MenuEditButton(
                "IconTrayFull", "Settings.TrayMenu.EditButton", OpenTrayMenuEditor);
            panel.Children.Add(MenuSettingsRow(
                _trayMenuEditingCheck, trayEditButton, "Settings.TrayMenu.Hint"));

            return panel;
        }

        /// <summary>
        /// Кнопка «Настроить структуру…» для строки настроек меню (issue #152).
        /// </summary>
        private static Button MenuEditButton(string iconKey, string textKey, Action onClick)
        {
            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        IconHelper.MakeIcon(iconKey, 16, "TextPrimaryBrush"),
                        new TextBlock
                        {
                            Text = LocalizationManager.T(textKey),
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                },
                Padding = new Thickness(12, 7),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            button.Styled(ControlThemes.ModernButton);
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>
        /// Строка настроек меню (issue #152): переключатель (если есть) отдельной
        /// строкой во всю ширину, под ним — кнопка правки слева и длинное описание
        /// справа.
        /// </summary>
        /// <remarks>
        /// Issue #174 (1.0.1.129): раньше галочка-переключатель лежала в колонке
        /// фиксированной ширины 210 DIP, поэтому её дорожка оказывалась в середине
        /// строки, а в остальных вкладках — у правого края. Из-за этого галочки
        /// «прыгали». Теперь переключатель растягивается на всю ширину: шаблон
        /// <c>SettingsToggle</c> (Grid «*,Auto») ставит дорожку ровно на правый край,
        /// как во всех остальных группах.
        /// </remarks>
        private static Control MenuSettingsRow(Control? check, Control button, string hintKey)
        {
            var panel = new StackPanel { Spacing = 6 };
            if (check is not null)
            {
                // Полная ширина строки — дорожка переключателя у правого края.
                check.HorizontalAlignment = HorizontalAlignment.Stretch;
                panel.Children.Add(check);
            }

            // Вторая строка: кнопка правки слева, длинное описание справа.
            // Колонки «Auto,*» — единый шаблон строки с правым краем по содержимому.
            var hint = new TextBlock
            {
                Text = LocalizationManager.T(hintKey),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                Margin = new Thickness(16, 0, 0, 0)
            };
            ThemeBrushes.Bind(hint, TextBlock.ForegroundProperty, "TextSecondaryBrush");

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Children = { button, hint }
            };
            Grid.SetColumn(button, 0);
            Grid.SetColumn(hint, 1);
            panel.Children.Add(row);
            return panel;
        }

        /// <summary>Заголовок раздела вкладки «Правка меню». Issue #61: вместо фиксированного
        /// серого используется единая кисть FormLabelBrush — читаем в обеих темах.</summary>
        private static TextBlock GroupSectionHeader(string textKey)
        {
            var header = new TextBlock
            {
                Text = LocalizationManager.T(textKey),
                Margin = new Thickness(0, 8, 0, 0),
                FontWeight = FontWeight.SemiBold
            };
            ThemeBrushes.Bind(header, TextBlock.ForegroundProperty, "FormLabelBrush");
            return header;
        }

        /// <summary>Открывает редактор структуры меню «Утилиты» (issue #374).
        /// Issue #159: тот же вход, что и по ПКМ на кнопке раздела —
        /// <see cref="UtilitiesMenuEditorWindow.ShowEditor"/>; ошибка не глушится,
        /// а логируется и показывается пользователю.</summary>
        private void OpenUtilitiesMenuEditor()
            => UtilitiesMenuEditorWindow.ShowEditor(this);

        /// <summary>
        /// Открывает редактор группы «Мои программы» (issue #91): список своих программ под
        /// кнопками запуска, иконки из файла и переключатель «списком / иконками».
        /// После закрытия режим отображения применяется и панель перечитывает список.
        /// </summary>
        private void OpenCustomProgramsEditor()
        {
            try
            {
                // Issue #158 (1.0.1.123): окно открывается через общий guard —
                // повторный клик активирует уже открытый редактор, а не создаёт второй.
                var win = CustomProgramsWindow.ShowEditor(this, _viewModel.CustomProgramsViewMode);
                _viewModel.CustomProgramsViewMode = win.ViewMode;
                _viewModel.ReloadCustomPrograms();
            }
            catch
            {
                // Не критично: редактор не открылся — настройка останется прежней.
            }
        }

        /// <summary>Открывает редактор структуры контекстного меню базы (issue #56).</summary>
        private void OpenContextMenuEditor()
        {
            try
            {
                var store = AppServices.TryGetService<IContextMenuLayoutStore>();
                var win = new ContextMenuEditorWindow(store);
                win.ShowDialogSync(this);
            }
            catch
            {
                // Не критично: редактор не открылся — настройка останется прежней.
            }
        }

        /// <summary>Открывает редактор структуры меню трея (issue #62).</summary>
        private void OpenTrayMenuEditor()
        {
            try
            {
                var store = AppServices.TryGetService<ITrayMenuLayoutStore>();
                var win = new TrayMenuEditorWindow(store);
                win.ShowDialogSync(this);
            }
            catch
            {
                // Не критично: редактор не открылся — настройка останется прежней.
            }
        }

        private Control BuildAboutTab()
        {
            // Отступы между элементами заданы поштучно, как в разметке
            // (SettingsWindow.xaml:1487-1519), а не общим зазором панели.
            var panel = new StackPanel();

            // Номер версии без суффикса «+<sha>» из InformationalVersion.
            var infoVersion = VersionInfo.Display();
            // Название берётся из ключа локализации, как в разметке
            // (SettingsWindow.xaml:1489): из атрибута сборки оно не переводится
            // и при английском языке осталось бы русским.
            var title = LocalizationManager.T("App.Title");

            // Название и справка по приложению в одной строке, как в разметке WPF
            // (SettingsWindow.xaml:1488-1494).
            var titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 0, 0, 8)
            };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(titleBlock, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            titleRow.Children.Add(titleBlock);
            titleRow.Children.Add(new Controls.HelpLink
            {
                // Свой текст без строки про версию: в общем ключе она вписана
                // строкой и отстала (0.3.5.1 против 0.3.5.10), а живая версия
                // печатается здесь же строкой ниже. Windows-сторона это
                // расхождение подтвердила у себя.
                HelpText = LocalizationManager.T("Settings.About.HelpTextLinux"),
                VerticalAlignment = VerticalAlignment.Center
            });
            panel.Children.Add(titleRow);

            // Версия и кнопка ручной проверки обновлений в одной строке, как в
            // разметке WPF (SettingsWindow.xaml:1725-1738). Раньше кнопки здесь
            // не было (issue #228) — проверка была доступна только при запуске.
            var versionRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4)
            };
            versionRow.Children.Add(new TextBlock
            {
                Text = string.Format(LocalizationManager.T("Settings.About.Version"), infoVersion),
                FontSize = ThemeManager.FontSizeBody,
                VerticalAlignment = VerticalAlignment.Center
            });
            var checkCaption = new TextBlock
            {
                Text = LocalizationManager.T("Settings.About.CheckForUpdates"),
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12
            };
            var checkIcon = IconHelper.MakeIcon("IconRefresh", UiMetrics.IconControl,
                Themes.ThemeBrushes.Get("InfoBrush", "#0EA5E9"));
            checkIcon.VerticalAlignment = VerticalAlignment.Center;
            checkIcon.Margin = new Thickness(0, 0, 5, 0);
            var checkButton = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children = { checkIcon, checkCaption }
                },
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(6, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            checkButton.Styled(ControlThemes.SecondaryButton);
            checkButton.Click += async (_, _) =>
            {
                try
                {
                    var updateService = AppServices.GetRequiredService<UpdateService>();
                    await updateService.CheckForUpdatesManualAsync();
                }
                catch
                {
                    // Внутренние ошибки уже показаны в UpdateService; здесь только страхуемся.
                }
            };
            versionRow.Children.Add(checkButton);
            panel.Children.Add(versionRow);

            var authorBlock = new TextBlock
            {
                Text = LocalizationManager.T("Settings.About.Author"),
                FontSize = ThemeManager.FontSizeBody,
                Margin = new Thickness(0, 0, 0, 16)
            };
            ThemeBrushes.Bind(authorBlock, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            panel.Children.Add(authorBlock);

            // Подписи и ссылки на публикацию и репозиторий, как в разметке WPF
            // (SettingsWindow.xaml:1497-1510). В версии для Windows их открывает
            // обработчик под #if WINDOWS, здесь используется системный xdg-open.
            var infostart = LinkBlock(LocalizationManager.T("Settings.About.Infostart"),
                "https://infostart.ru/1c/articles/2825056/");
            infostart.Margin = new Thickness(0, 0, 0, 12);
            panel.Children.Add(infostart);
            var github = LinkBlock(LocalizationManager.T("Settings.About.GitHub"),
                "https://github.com/sivatorov/Workspace1C");
            github.Margin = new Thickness(0, 0, 0, 12);
            panel.Children.Add(github);
            panel.Children.Add(LinkBlock(LocalizationManager.T("Settings.About.Telegram"),
                "https://t.me/Workspace1C"));

            // Лицензия (пункт 3 плана ПРО): карточка всегда видна и расположена
            // строго ВЫШЕ кнопок техинформации/диагностики — как в WPF-версии
            // (SettingsWindow.xaml:3051-3121). Строки заполняет
            // RefreshAboutLicenseUi, пустые скрываются, «Купить ПРО» видна
            // только в бесплатной редакции.
            panel.Children.Add(BuildAboutLicenseBlock());

            // Макет вкладки перестроен (issue #99): текст и кнопки — в левой колонке
            // (кнопки и так в столбец), кликабельная спонсорская картинка — справа
            // и крупнее. Содержимое помещается без прокрутки на типовых размерах окна.
            var aboutRoot = new Grid();
            aboutRoot.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            aboutRoot.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            panel.Margin = new Thickness(0, 0, 16, 0);
            aboutRoot.Children.Add(panel);

            // Спонсорская картинка, встроенная в ресурсы сборки (см. donat.png в
            // csproj). По клику открывается в полном размере.
            if (TryLoadDonatImage() is { } donat)
            {
                var donatImage = new Image
                {
                    Source = donat,
                    MaxWidth = 380,
                    MaxHeight = 520,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 4, 0, 0),
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                donatImage.Tapped += async (_, _) => await ShowDonatImageFullAsync(this);
                Grid.SetColumn(donatImage, 1);
                aboutRoot.Children.Add(donatImage);
            }

            panel.Children.Add(new TextBlock
            {
                Text = LocalizationManager.T("Settings.About.AvaloniaText"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(0, 16, 0, 0)
            });

            panel.Children.Add(new TextBlock
            {
                // Разрядность печатается как x64 или x86: булево значение
                // выводилось словом True и не переводилось. Каталог данных
                // берётся у той же службы, что и остальное приложение, иначе
                // на нестандартном XDG_CONFIG_HOME он расходится с настоящим.
                Text = string.Format(LocalizationManager.T("Settings.About.RuntimeInfo"),
                           Environment.OSVersion,
                           Environment.Is64BitOperatingSystem ? "x64" : "x86") + "\n" +
                       string.Format(LocalizationManager.T("Settings.About.DataDir"),
                           Services.PlatformPaths.AppDataDirectory),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Opacity = 0.7,
                Margin = new Thickness(0, 8, 0, 0)
            });

            // Кнопка копирования по разметке (SettingsWindow.xaml:1511-1518):
            // вторичная кнопка, отступ сверху 24, значок копирования 16 синим
            // с зазором 6 до подписи.
            // Issue #102: Grid (Auto,*) вместо горизонтального StackPanel — подпись
            // занимает колонку «*» и переносится (Wrap), а не обрезается.
            var copyCaption = new TextBlock
            {
                Text = LocalizationManager.T("Settings.About.CopyTechInfo"),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            var copyIcon = IconHelper.MakeIcon("IconCopy", 16, Themes.ThemeBrushes.Get("InfoBrush", "#0EA5E9"));
            copyIcon.VerticalAlignment = VerticalAlignment.Center;
            copyIcon.Margin = new Thickness(0, 0, 6, 0);
            var copyContent = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*")
            };
            Grid.SetColumn(copyIcon, 0);
            Grid.SetColumn(copyCaption, 1);
            copyContent.Children.Add(copyIcon);
            copyContent.Children.Add(copyCaption);
            var copyButton = new Button
            {
                Content = copyContent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 24, 0, 0),
                Padding = new Thickness(16, 8)
            };
            copyButton.Styled(ControlThemes.SecondaryButton);
            copyButton.Click += async (_, _) =>
            {
                try
                {
                    var text = TechnicalInfoService.Collect();
                    if (this.Clipboard is { } cb)
                        await cb.SetTextAsync(text);
                    ShowAboutMessage(LocalizationManager.T("Settings.About.TechInfoCopied"));
                }
                catch (Exception ex)
                {
                    // У автора это окно ошибки с текстом исключения
                    // (SettingsWindow.Platforms.cs:361), а не сообщение.
                    ShowAboutError(LocalizationManager.T("Settings.About.TechInfoCopyFailed")
                        + "\n" + ex.Message);
                }
            };
            panel.Children.Add(copyButton);

            // Сбор диагностики в ZIP (v100120): журналы приложения + трассировка
            // модальных окон + trace.json + systeminfo.txt; путь копируется в буфер
            // обмена, чтобы приложить архив к обращению в поддержку.
            var diagCaption = new TextBlock
            {
                Text = LocalizationManager.T("Settings.About.CreateDiagnostics"),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            var diagIcon = IconHelper.MakeIcon("IconPackageVariant", 16, Themes.ThemeBrushes.Get("SuccessBrush", "#16A34A"));
            diagIcon.VerticalAlignment = VerticalAlignment.Center;
            diagIcon.Margin = new Thickness(0, 0, 6, 0);
            var diagContent = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*")
            };
            Grid.SetColumn(diagIcon, 0);
            Grid.SetColumn(diagCaption, 1);
            diagContent.Children.Add(diagIcon);
            diagContent.Children.Add(diagCaption);
            var diagButton = new Button
            {
                Content = diagContent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(16, 8)
            };
            diagButton.Styled(ControlThemes.SecondaryButton);
            diagButton.Click += async (_, _) =>
            {
                try
                {
                    var result = await Services.DiagnosticsBundleService.CreateBundleAsync();
                    if (this.Clipboard is { } cb)
                        await cb.SetTextAsync(result.ZipPath);
                    ShowAboutMessage(string.Format(
                        LocalizationManager.T("Settings.About.DiagnosticsDone"), result.ZipPath));
                }
                catch (Exception ex)
                {
                    ShowAboutError(LocalizationManager.T("Settings.About.DiagnosticsFailed")
                        + "\n" + ex.Message);
                }
            };
            panel.Children.Add(diagButton);

            return aboutRoot;
        }

        // ===================== Блок «Лицензия» вкладки «О программе» =====================

        /// <summary>
        /// Строит карточку лицензии на вкладке «О программе» — аналог WPF-блока
        /// (SettingsWindow.xaml:3051-3121): заголовок со значком, метка ПРО,
        /// редакция, владелец, данные ключа, код компьютера, статус, напоминание
        /// о сборке без модулей ПРО и кнопки «Лицензия…»/«Купить ПРО».
        /// Контролы сохраняются в полях класса для <see cref="RefreshAboutLicenseUi"/>.
        /// </summary>
        private Control BuildAboutLicenseBlock()
        {
            var card = new Border
            {
                Margin = new Thickness(0, 16, 0, 0),
                Padding = new Thickness(12, 10),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1)
            };
            ThemeBrushes.Bind(card, Border.BackgroundProperty, "CardBackgroundBrush");
            ThemeBrushes.Bind(card, Border.BorderBrushProperty, "BorderBrushColor");

            var body = new StackPanel();

            // Заголовок: значок ключа + «Лицензия» + метка ПРО (★).
            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 6)
            };
            var headerIcon = IconHelper.MakeIcon("IconAccountKey", 16, "AccentBrush");
            headerIcon.VerticalAlignment = VerticalAlignment.Center;
            headerIcon.Margin = new Thickness(0, 0, 6, 0);
            headerRow.Children.Add(headerIcon);

            var headerText = new TextBlock
            {
                Text = LocalizationManager.T("Settings.About.LicenseHeader"),
                FontSize = ThemeManager.FontSizeSubtitle,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(headerText, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            headerRow.Children.Add(headerText);

            // Метка ПРО видна только при действительном ключе.
            var proMark = new TextBlock
            {
                Text = LicenseSummary.ProMark,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };
            ThemeBrushes.Bind(proMark, TextBlock.ForegroundProperty, "AccentBrush");
            headerRow.Children.Add(proMark);
            body.Children.Add(headerRow);

            // Редакция — основная строка блока.
            var editionText = new TextBlock
            {
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            ThemeBrushes.Bind(editionText, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            body.Children.Add(editionText);

            // Владелец и данные ключа — только при действительном ключе.
            var ownerText = OptionalAboutLicenseText("TextPrimaryBrush", new Thickness(0, 2, 0, 0));
            body.Children.Add(ownerText);
            var keyInfoText = OptionalAboutLicenseText("TextSecondaryBrush", new Thickness(0, 2, 0, 0));
            body.Children.Add(keyInfoText);

            // Код компьютера: подпись из Settings.About.LicenseMachineCode, сам код —
            // моноширинным шрифтом, как в окне «Лицензия» (LicenseWindow.Avalonia.cs:52).
            var machineRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            var machineLabel = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            ThemeBrushes.Bind(machineLabel, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            var machineCode = new TextBlock
            {
                FontFamily = new FontFamily("monospace"),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 0)
            };
            ThemeBrushes.Bind(machineCode, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            machineRow.Children.Add(machineLabel);
            machineRow.Children.Add(machineCode);
            body.Children.Add(machineRow);

            // Ошибка ключа (повреждён, чужая машина, не та версия) — предупреждение.
            var statusText = OptionalAboutLicenseText("WarningBrush", new Thickness(0, 2, 0, 0));
            body.Children.Add(statusText);

            // Напоминание для сборки без модулей ПРО.
            var communityText = OptionalAboutLicenseText("TextSecondaryBrush", new Thickness(0, 6, 0, 0));
            body.Children.Add(communityText);

            // Кнопки блока: «Лицензия…» и «Купить ПРО» (последняя — только в бесплатной).
            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0)
            };
            var licenseButton = new Button
            {
                Padding = new Thickness(16, 8),
                Margin = new Thickness(0, 0, 8, 0),
                Content = AboutLicenseButtonContent("Pro.MenuItem", "IconAccountKey", "InfoBrush")
            };
            licenseButton.Styled(ControlThemes.SecondaryButton);
            licenseButton.Click += (_, _) =>
            {
                try
                {
                    // После закрытия обновляем блок: ключ могли активировать или удалить.
                    new LicenseWindow().ShowDialogSync(this);
                }
                catch
                {
                    // Окно не открылось — блок лицензии остаётся в прежнем состоянии.
                }
                RefreshAboutLicenseUi();
            };
            buttons.Children.Add(licenseButton);

            var buyProButton = new Button
            {
                Padding = new Thickness(16, 8),
                Margin = new Thickness(0, 0, 8, 0),
                Content = AboutLicenseButtonContent("Settings.About.BuyPro", "IconTag", "SuccessBrush")
            };
            buyProButton.Styled(ControlThemes.SecondaryButton);
            buyProButton.Click += (_, _) =>
            {
                try
                {
                    // Пользователь мог перейти к активации ключа — обновляем блок.
                    new HowToBuyWindow().ShowDialogSync(this);
                }
                catch
                {
                    // Окно не открылось — блок лицензии остаётся в прежнем состоянии.
                }
                RefreshAboutLicenseUi();
            };
            buttons.Children.Add(buyProButton);

            // Ссылка на инструкцию «Как купить ПРО…» (1.0.1.119, T6).
            var howToBuyButton = new Button
            {
                Padding = new Thickness(16, 8),
                Content = AboutLicenseButtonContent("Pro.HowToBuy.MenuItem", "IconInfo", "InfoBrush")
            };
            howToBuyButton.Styled(ControlThemes.SecondaryButton);
            howToBuyButton.Click += (_, _) =>
            {
                try
                {
                    new HowToBuyWindow().ShowDialogSync(this);
                }
                catch
                {
                    // Окно не открылось — блок лицензии остаётся в прежнем состоянии.
                }
                RefreshAboutLicenseUi();
            };
            buttons.Children.Add(howToBuyButton);
            body.Children.Add(buttons);

            card.Child = body;

            _aboutLicenseProMark = proMark;
            _aboutLicenseEditionText = editionText;
            _aboutLicenseOwnerText = ownerText;
            _aboutLicenseKeyInfoText = keyInfoText;
            _aboutLicenseMachineCodeLabel = machineLabel;
            _aboutLicenseMachineCodeText = machineCode;
            _aboutLicenseStatusText = statusText;
            _aboutLicenseCommunityText = communityText;
            _aboutBuyProButton = buyProButton;
            return card;
        }

        /// <summary>
        /// Строка блока лицензии, которая показывается только при непустом тексте
        /// (без пустых отступов). Кисть — ресурс темы, чтобы цвет следовал схеме.
        /// </summary>
        private static TextBlock OptionalAboutLicenseText(string brushKey, Thickness margin)
        {
            var text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = margin,
                IsVisible = false
            };
            ThemeBrushes.Bind(text, TextBlock.ForegroundProperty, brushKey);
            return text;
        }

        /// <summary>Содержимое кнопки блока лицензии: значок и подпись из локализации.</summary>
        private static Control AboutLicenseButtonContent(string labelKey, string iconKey, string brushKey)
        {
            var icon = IconHelper.MakeIcon(iconKey, UiMetrics.IconControl, brushKey);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 5, 0);
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    icon,
                    new TextBlock
                    {
                        Text = LocalizationManager.T(labelKey),
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };
        }

        /// <summary>
        /// Первичное заполнение блока лицензии и подписка на смену редакции.
        /// Отписка — при закрытии окна: статическое событие <see cref="EditionService.Changed"/>
        /// не должно удерживать окно в памяти.
        /// </summary>
        private void InitializeAboutLicense()
        {
            RefreshAboutLicenseUi();
            EditionService.Changed += OnEditionServiceChanged;
            Closed += OnSettingsWindowClosedForLicense;
        }

        /// <summary>Отписывается от статического события лицензии при закрытии окна.</summary>
        private void OnSettingsWindowClosedForLicense(object? sender, EventArgs e)
        {
            EditionService.Changed -= OnEditionServiceChanged;
            Closed -= OnSettingsWindowClosedForLicense;
        }

        /// <summary>
        /// Ключ активировали/удалили — обновляет блок. Событие может прийти из
        /// фонового потока, поэтому изменение контролов выполняется в UI-потоке.
        /// </summary>
        private void OnEditionServiceChanged(object? sender, EventArgs e)
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                RefreshAboutLicenseUi();
            else
                Avalonia.Threading.Dispatcher.UIThread.Post(RefreshAboutLicenseUi);
        }

        /// <summary>
        /// Заполняет блок лицензии текущей сводкой (<see cref="LicenseSummary.Current"/>):
        /// редакция, владелец, ключ, код компьютера, ошибка ключа и напоминание
        /// о сборке без модулей ПРО. Пустые строки скрываются, «Купить ПРО» видна
        /// только в бесплатной редакции. Повреждённый ключ не роняет окно —
        /// показывается безопасный текст ошибки.
        /// </summary>
        private void RefreshAboutLicenseUi()
        {
            // Окно ещё не построено (или контролы уже освобождены) — обновлять нечего.
            if (_aboutLicenseEditionText is null)
                return;

            LicenseSummary? summary = null;
            string? errorText = null;
            try
            {
                summary = LicenseSummary.Current();
            }
            catch (Exception ex)
            {
                // Например, повреждённый ключ или недоступный идентификатор ОС:
                // окно настроек должно открыться в любом случае.
                errorText = LocalizationManager.T("Common.Error") + ": " + ex.Message;
            }

            var isPro = summary?.IsPro == true;
            if (_aboutLicenseProMark is not null)
                _aboutLicenseProMark.IsVisible = isPro;
            _aboutLicenseEditionText.Text = summary?.EditionText
                ?? LocalizationManager.T("Pro.EditionFree");

            SetOptionalAboutLicenseText(_aboutLicenseOwnerText, summary?.OwnerText);
            SetOptionalAboutLicenseText(_aboutLicenseKeyInfoText, summary?.KeyInfoText);

            // Подпись «Код компьютера:» берём из локализации, сам код — моноширинный.
            var machineCodeFormat = LocalizationManager.T("Settings.About.LicenseMachineCode");
            var placeholderIndex = machineCodeFormat.IndexOf("{0}", StringComparison.Ordinal);
            if (_aboutLicenseMachineCodeLabel is not null)
            {
                _aboutLicenseMachineCodeLabel.Text = placeholderIndex >= 0
                    ? machineCodeFormat[..placeholderIndex]
                    : machineCodeFormat + " ";
            }
            if (_aboutLicenseMachineCodeText is not null)
            {
                _aboutLicenseMachineCodeText.Text = string.IsNullOrWhiteSpace(summary?.MachineCodeText)
                    ? LocalizationManager.T("Pro.MachineCodeUnavailable")
                    : summary!.MachineCodeText;
            }

            SetOptionalAboutLicenseText(_aboutLicenseStatusText, errorText ?? summary?.StatusText);

            var isCommunityBuild = summary?.IsCommunityBuild ?? !EditionService.HasProModules;
            SetOptionalAboutLicenseText(
                _aboutLicenseCommunityText,
                isCommunityBuild ? LocalizationManager.T("Pro.CommunityBuild") : string.Empty);

            // «Купить ПРО» нужна только в бесплатной редакции.
            if (_aboutBuyProButton is not null)
                _aboutBuyProButton.IsVisible = !isPro;
        }

        /// <summary>
        /// Показывает строку блока лицензии, если текст непустой, иначе скрывает её
        /// (без пустых отступов в блоке).
        /// </summary>
        private static void SetOptionalAboutLicenseText(TextBlock? target, string? text)
        {
            if (target is null)
                return;
            if (string.IsNullOrWhiteSpace(text))
            {
                target.Text = string.Empty;
                target.IsVisible = false;
                return;
            }
            target.Text = text;
            target.IsVisible = true;
        }

        /// <summary>Окно ошибки вкладки «О программе» с текстом исключения.</summary>
        private void ShowAboutError(string message)
        {
            var win = new MaterialMessageWindowAvalonia(message, LocalizationManager.T("Common.Error"), MaterialMessageKind.Error)
            {
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            _ = win.ShowDialog(this);
        }

        /// <summary>
        /// Загружает спонсорскую картинку «О программе» (donat.png) из встроенных
        /// ресурсов сборки, либо null, если ресурс отсутствует или не декодируется.
        /// </summary>
        private static Bitmap? TryLoadDonatImage()
        {
            try
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("donat.png");
                if (stream is not null)
                    return new Bitmap(stream);
            }
            catch
            {
                // Ресурс отсутствует или не декодируется — изображение просто не показывается.
            }
            return null;
        }

        /// <summary>
        /// Открывает спонсорскую картинку «О программе» (donat.png) в полном размере
        /// в отдельном окне с прокруткой, если картинка больше окна.
        /// </summary>
        private async Task ShowDonatImageFullAsync(Window owner)
        {
            if (TryLoadDonatImage() is not { } bmp) return;

            var scroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new Image { Source = bmp, Stretch = Stretch.None }
            };

            var win = new Window
            {
                Title = "donat.png",
                Background = Brushes.Black,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = scroll,
                // Окно ограничено ~1000 px; при большем размере картинки появляется прокрутка.
                Width = Math.Min(bmp.PixelSize.Width, 1000),
                Height = Math.Min(bmp.PixelSize.Height, 1000)
            };

            // Issue #179 (1.0.1.141): окно собрано кодом напрямую — подключаем
            // фон/заголовок из темы до показа общим помощником.
            AvaloniaWindowCaptionTheme.Attach(win, systemFrameEnabled: true);

            await win.ShowDialog(owner);
        }

        /// <summary>
        /// Показывает информационное окно поверх текущего окна настроек.
        /// </summary>
        private void ShowAboutMessage(string message)
        {
            var win = new MaterialMessageWindowAvalonia(message, LocalizationManager.T("Common.Information"), MaterialMessageKind.Info)
            {
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            _ = win.ShowDialog(this);
        }


    }
}
#endif