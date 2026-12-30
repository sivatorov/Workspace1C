#if LINUX
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Окно «Управление службами» (issue #11, Avalonia/Linux): список выбранных служб
    /// (services.json), команды через <c>systemctl</c>, подменю «Все сервисы»,
    /// «Обновить» и «Настроить» (чеклист). Системного диалога на Linux нет — кнопка
    /// скрыта (CanOpenSystemDialog == false); пауза/восстановление не поддерживаются
    /// (кнопки неактивны). Вся логика — в чистой ViewModel
    /// <see cref="ServicesWindowViewModel"/> (платформа — Linux).
    /// </summary>
    public sealed class ServicesWindow : ModalWindowBase
    {
        protected override bool SupportsMaximizeButton => true;

        private readonly ServicesWindowViewModel _vm;
        private readonly TreeView _servicesList;

        public ServicesWindow()
        {
            Title = LocalizationManager.T("Services.Title");
            Width = 900;
            Height = 600;
            MinWidth = 760;
            MinHeight = 400;
            FontSize = 13;
            CanResize = true;
            // Окно модальное (issue #11, 7OH 17.10) — в панели задач не показывается.
            ShowInTaskbar = false;

            var services = AppServices.GetRequiredService<IServiceControllerService>();
            var store = AppServices.GetRequiredService<IServicesStore>();
            var dialogs = AppServices.GetRequiredService<IDialogService>();
            var repository = AppServices.GetRequiredService<IInfobaseRepository>();
            var settings = repository.LoadSettings();

            // Состояние сворачивания групп служб запоминается между сеансами (issue #11,
            // пункт 4): при открытии восстанавливается из AppSettings.CollapsedServiceGroups,
            // при изменении — сохраняется туда же (как CollapsedGroups у списка баз).
            // null — состояние ещё не сохранялось (первый запуск): все группы свёрнуты (C1).
            _vm = new ServicesWindowViewModel(
                services,
                store,
                dialogs,
                action => Dispatcher.UIThread.Post(action),
                ServicePlatform.Linux,
                settings.ServiceGroupsStateInitialized
                    ? settings.CollapsedServiceGroups
                    : null,
                collapsed =>
                {
                    var s = repository.LoadSettings();
                    s.CollapsedServiceGroups = collapsed.ToList();
                    s.ServiceGroupsStateInitialized = true;
                    repository.SaveSettings(s);
                });

            DataContext = _vm;
            _vm.ServicesPickerProvider = ShowServicesPicker;

            // Редактирование групп (issue #11, итерация 2; окно — Задача 3): провайдер
            // открывает модальное окно группы и возвращает готовую группу или null.
            _vm.GroupEditorProvider = ShowGroupEditor;

            // Редактирование зависимостей службы (issue #221).
            _vm.ServiceDependenciesEditorProvider = ShowServiceDependenciesEditor;
            _vm.ServicePropertiesEditorProvider = ShowServicePropertiesEditor;

            // «Перенести в группу» (issue #11, 1.0.0.14): диалог выбора группы.
            _vm.GroupPickerProvider = ShowGroupPicker;

            // ---- Первая строка: «Настроить» и «Системный диалог» (скрыт на Linux). ----
            var configureButton = BuildActionButton(
                LocalizationManager.T("Services.Configure"), "IconSettings", () => _vm.ConfigureCommand.Execute(null), "@TextSecondaryBrush");
            configureButton.IsEnabled = _vm.IsPlatformAvailable;
            var systemDialogButton = BuildActionButton(
                LocalizationManager.T("Services.SystemDialog"), "🗔", () => _vm.OpenSystemDialogCommand.Execute(null), "@InfoBrush");
            systemDialogButton.IsVisible = _vm.CanOpenSystemDialog;
            // «Выдать права» (issue #11): на Linux выдача прав не поддерживается — скрыта.
            var grantRightsButton = BuildActionButton(
                LocalizationManager.T("Services.GrantRights"), "IconShield", () => _vm.GrantRightsCommand.Execute(null), "@PurpleAccentBrush");
            grantRightsButton.IsVisible = _vm.CanGrantRights;

            var topButtons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 10),
                Children = { configureButton, systemDialogButton, grantRightsButton }
            };

            // ---- Заголовок списка «Службы». ----
            var listTitle = new TextBlock
            {
                Text = LocalizationManager.T("Services.ListTitle"),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };

            // ---- Строка кнопок над списком (issue #11, итерация 2 — группы служб). ----
            // Порядок задаёт пользователь (issue #11, 7OH 17.10): «Переместить выше / ниже»
            // работает для строк обоих типов (службы и группы).
            // «Свернуть все»/«Развернуть все» (issue #11; замечание 7OH: глифы ⏷/⏶ не
            // совпадали с главным окном): те же векторные иконки, что в панели главного
            // окна (MainWindow.Avalonia.Columns.cs — "IconExpandAllBox"/"IconCollapseAllBox"),
            // с разделителем после них (перед «Переместить выше/ниже»).
            var expandAllButton = BuildToolbarIconButton("IconExpandAllBox",
                LocalizationManager.T("Services.ExpandAll"),
                () => _vm.ExpandAllCommand.Execute(null));
            expandAllButton.Bind(Button.IsEnabledProperty, new Binding("CanExpandAllGroups"));
            var collapseAllButton = BuildToolbarIconButton("IconCollapseAllBox",
                LocalizationManager.T("Services.CollapseAll"),
                () => _vm.CollapseAllCommand.Execute(null));
            collapseAllButton.Bind(Button.IsEnabledProperty, new Binding("CanExpandAllGroups"));

            var moveUpButton = BuildIconButton("IconArrowUp", LocalizationManager.T("Services.MoveUp"),
                () => _vm.MoveUpCommand.Execute(null), "@InfoBrush");
            moveUpButton.Bind(Button.IsEnabledProperty, new Binding("CanMoveUp"));
            var moveDownButton = BuildIconButton("IconArrowDown", LocalizationManager.T("Services.MoveDown"),
                () => _vm.MoveDownCommand.Execute(null), "@InfoBrush");
            moveDownButton.Bind(Button.IsEnabledProperty, new Binding("CanMoveDown"));
            // Группы служб: «Добавить/Изменить/Удалить группу». Кнопки неактивны, пока окно
            // не установит GroupEditorProvider (окно редактирования группы — Задача 3).
            var addGroupButton = BuildIconButton("IconPackage", LocalizationManager.T("Services.GroupAddHint"),
                () => _vm.AddGroupCommand.Execute(null), "@PurpleAccentBrush");
            addGroupButton.Bind(Button.IsEnabledProperty, new Binding("CanAddGroup"));
            var editGroupButton = BuildIconButton("IconEdit", LocalizationManager.T("Services.EditHint"),
                () => _vm.EditSelectedCommand.Execute(null), "@PurpleAccentBrush");
            editGroupButton.Bind(Button.IsEnabledProperty, new Binding("CanEditSelected"));
            // «Перенести в группу» (issue #11, 1.0.0.14): рядом с кнопкой правки.
            var moveToGroupButton = BuildIconButton("IconSwap", LocalizationManager.T("Services.MoveToGroupHint"),
                () => _vm.MoveToGroupCommand.Execute(null), "@InfoBrush");
            moveToGroupButton.Bind(Button.IsEnabledProperty, new Binding("CanMoveToGroup"));
            var deleteGroupButton = BuildIconButton("IconDelete", LocalizationManager.T("Services.GroupDeleteHint"),
                () => _vm.DeleteGroupCommand.Execute(null), "@ErrorBrush");
            deleteGroupButton.Bind(Button.IsEnabledProperty, new Binding("CanDeleteGroup"));
            var refreshButton = BuildIconButton("IconRefresh", LocalizationManager.T("Services.Refresh"),
                () => _vm.RefreshCommand.Execute(null), "@InfoBrush");
            // Команды — только цветные иконки, без подписей (замечание 7OH 18.10);
            // подписи — подсказками, в контекстном меню подписи остаются.
            // «Восстановить» — треугольник с палочкой справа (ServiceCommandGlyphs.
            // ContinueGlyph): палочку дорисовать к текущему глифу «Запустить».
            var startButton = BuildCommandIconButton(ServiceCommandGlyphs.StartGlyph,
                LocalizationManager.T("Services.Start"),
                () => _vm.StartCommand.Execute(null), ServiceCommandGlyphs.ColorHex(ServiceAction.Start));
            startButton.Bind(Button.IsEnabledProperty, new Binding("CanStart"));
            var stopButton = BuildCommandIconButton(ServiceCommandGlyphs.StopGlyph,
                LocalizationManager.T("Services.Stop"),
                () => _vm.StopCommand.Execute(null), ServiceCommandGlyphs.ColorHex(ServiceAction.Stop));
            stopButton.Bind(Button.IsEnabledProperty, new Binding("CanStop"));
            var pauseButton = BuildCommandIconButton(ServiceCommandGlyphs.PauseGlyph,
                LocalizationManager.T("Services.Pause"),
                () => _vm.PauseCommand.Execute(null), ServiceCommandGlyphs.ColorHex(ServiceAction.Pause));
            pauseButton.Bind(Button.IsEnabledProperty, new Binding("CanPause"));
            var continueButton = BuildCommandIconButton(ServiceCommandGlyphs.ContinueGlyph,
                LocalizationManager.T("Services.Continue"),
                () => _vm.ContinueCommand.Execute(null), ServiceCommandGlyphs.ColorHex(ServiceAction.Continue));
            continueButton.Bind(Button.IsEnabledProperty, new Binding("CanContinue"));
            var restartButton = BuildCommandIconButton(ServiceCommandGlyphs.RestartGlyph,
                LocalizationManager.T("Services.Restart"),
                () => _vm.RestartCommand.Execute(null), ServiceCommandGlyphs.ColorHex(ServiceAction.Restart));
            restartButton.Bind(Button.IsEnabledProperty, new Binding("CanRestart"));

            // Подменю «Все сервисы» (Запустить / Остановить / Перезапустить) со стилями
            // скина и цветными иконками — как контекстное меню основного окна (issue #11).
            Button? allServicesButton = null;
            allServicesButton = BuildActionButton(LocalizationManager.T("Services.AllServices"),
                "IconChevronDown",
                () =>
                {
                    var menu = new ContextMenu().Styled(ControlThemes.ModernContextMenu);
                    AddRowMenuCommand(menu, "Services.StartAll", _vm.StartAllCommand, "▶", "#16A34A");
                    AddRowMenuCommand(menu, "Services.StopAll", _vm.StopAllCommand, "■", "#DC2626");
                    menu.Items.Add(new Separator());
                    AddRowMenuCommand(menu, "Services.RestartAll", _vm.RestartAllCommand, "⟲", "@InfoBrush");
                    menu.Open(allServicesButton!);
                });

            var actionsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 6),
                Children =
                {
                    expandAllButton,
                    collapseAllButton,
                    Divider(),
                    moveUpButton,
                    moveDownButton,
                    Divider(),
                    addGroupButton,
                    editGroupButton,
                    moveToGroupButton,
                    deleteGroupButton,
                    Divider(),
                    refreshButton,
                    Divider(),
                    startButton,
                    stopButton,
                    Divider(),
                    pauseButton,
                    continueButton,
                    Divider(),
                    restartButton,
                    Divider(),
                    allServicesButton
                }
            };

            // ---- Подсказка при пустом списке. ----
            var emptyHint = new TextBlock
            {
                Text = LocalizationManager.T("Services.Empty"),
                FontSize = 12,
                Opacity = 0.65,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
                [!IsVisibleProperty] = new Binding("!HasRows")
            };

            // ---- Заголовки колонок таблицы служб (issue #221):
            //      1) Служба, 2) К-во зависимостей, 3) Статус, 4) Временное отключение. ----
            var headerGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                    new ColumnDefinition(new GridLength(140, GridUnitType.Pixel)),
                    new ColumnDefinition(new GridLength(130, GridUnitType.Pixel)),
                    new ColumnDefinition(new GridLength(160, GridUnitType.Pixel))
                }
            };
            var colService = new TextBlock { Text = LocalizationManager.T("Services.Column.Service"), FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var colDeps = new TextBlock { Text = LocalizationManager.T("Services.Column.Dependencies"), FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var colStatus = new TextBlock { Text = LocalizationManager.T("Services.Column.Status"), FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            var colTempDisable = new TextBlock { Text = LocalizationManager.T("Services.Column.TempDisable"), FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(colService, 0);
            Grid.SetColumn(colDeps, 1);
            Grid.SetColumn(colStatus, 2);
            Grid.SetColumn(colTempDisable, 3);
            headerGrid.Children.Add(colService);
            headerGrid.Children.Add(colDeps);
            headerGrid.Children.Add(colStatus);
            headerGrid.Children.Add(colTempDisable);

            var tableHeader = new Border
            {
                Padding = new Thickness(32, 6, 8, 6),
                BorderThickness = new Thickness(1, 1, 1, 0),
                Child = headerGrid
            };
            ThemeBrushes.Bind(tableHeader, Border.BackgroundProperty, "ItemHoverBrush");
            ThemeBrushes.Bind(tableHeader, Border.BorderBrushProperty, "BorderBrush");

            // ---- Список служб — иерархическая таблица (issue #11, #221): службы вне групп —
            //      корневые строки, группы — папки со службами внутри, как в основном окне. ----
            _servicesList = new TreeView();
            // Папка-группа (дети — службы группы) и строка-служба — по типу элемента.
            _servicesList.DataTemplates.Add(
                new FuncTreeDataTemplate<ServiceGroupRow>(
                    (row, _) => row is null ? new Panel() : BuildRow(row),
                    o => o is null ? System.Array.Empty<ServiceInfoRow>() : o.Children));
            _servicesList.DataTemplates.Add(
                new FuncDataTemplate<ServiceInfoRow>((row, _) => row is null ? new Panel() : BuildRow(row)));
            _servicesList.Styles.Add(new Style(x => x.OfType<TreeViewItem>())
            {
                Setters =
                {
                    new Setter(TreeViewItem.MinHeightProperty, 26d),
                    new Setter(TreeViewItem.PaddingProperty, new Thickness(8, 2)),
                    new Setter(TreeViewItem.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                    // Раскрытие папок-групп связано с VM (команды «Свернуть/Развернуть все»).
                    new Setter(TreeViewItem.IsExpandedProperty, new Binding("IsExpanded", BindingMode.TwoWay))
                }
            });
            _servicesList.Bind(ItemsControl.ItemsSourceProperty, new Binding("Rows"));
            _servicesList.Bind(TreeView.SelectedItemProperty, new Binding("SelectedRow", BindingMode.TwoWay));

            // Issue #241: при добавлении/удалении/группировке служб сразу обновляем меню трея,
            // чтобы новые службы появлялись в трее мгновенно, даже до закрытия окна служб.
            _vm.Rows.CollectionChanged += (_, _) =>
            {
                if (Avalonia.Application.Current?.ApplicationLifetime
                    is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                    && desktop.MainWindow is MainWindow main)
                {
                    main.RefreshTrayMenuAfterSettings();
                }
            };

            // ---- Статус-строка окна. ----
            var statusText = new TextBlock
            {
                FontSize = 12,
                Opacity = 0.65,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            statusText.Bind(TextBlock.TextProperty, new Binding("StatusText"));

            // ---- Компоновка (порядок: верх — элементы, низ — статус, остаток — список). ----
            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            DockPanel.SetDock(topButtons, Dock.Top);
            DockPanel.SetDock(listTitle, Dock.Top);
            DockPanel.SetDock(actionsRow, Dock.Top);
            DockPanel.SetDock(emptyHint, Dock.Top);
            DockPanel.SetDock(tableHeader, Dock.Top);
            DockPanel.SetDock(statusText, Dock.Bottom);
            root.Children.Add(topButtons);
            root.Children.Add(listTitle);
            root.Children.Add(actionsRow);
            root.Children.Add(emptyHint);
            root.Children.Add(tableHeader);
            root.Children.Add(statusText);
            root.Children.Add(_servicesList);
            Content = root;

            Opened += async (_, _) => await _vm.LoadAsync();
        }

        /// <summary>Показывает окно модально (синхронно, issue #11).</summary>
        public bool ShowSync(Window? owner = null) => ShowDialogSync(owner);

        /// <summary>«Настроить»: модальный чеклист всех служб; null — отмена.</summary>
        private IReadOnlyList<string>? ShowServicesPicker()
        {
            var window = new ServicesPickerWindow();
            if (!window.ShowSync(this))
                return null;
            return window.SelectedServices;
        }

        /// <summary>
        /// «Добавить/Изменить группу» (issue #11, итерация 2; окно — Задача 3): модальное
        /// окно редактирования группы с уже отфильтрованным списком доступных служб;
        /// null — отмена пользователем. Входной список строится VM
        /// (<see cref="ServicesWindowViewModel.AvailableServicesForGroup"/>), окно лишь
        /// показывает его в «Все службы».
        /// </summary>
        private ServiceGroup? ShowGroupEditor(ServiceGroup? editingGroup, IReadOnlyList<string> availableServices)
        {
            var window = new ServiceGroupEditWindow(editingGroup, availableServices);
            if (!window.ShowSync(this))
                return null;
            return window.Result;
        }

        private (IReadOnlyList<string> Dependencies, string? Alias)? ShowServicePropertiesEditor(
            string serviceName,
            string displayName,
            string? currentAlias,
            IReadOnlyList<string> currentDependencies,
            IReadOnlyList<string> allServices,
            IReadOnlyDictionary<string, List<string>> allDependencies)
        {
            var window = new ServiceDependenciesEditWindow(
                serviceName, displayName, currentDependencies, allServices, allDependencies, currentAlias);
            if (!window.ShowSync(this) || window.Result is null)
                return null;
            return (window.Result, window.Alias);
        }

        /// <summary>«Зависимости…» (issue #221): модальный редактор зависимостей службы.</summary>
        private IReadOnlyList<string>? ShowServiceDependenciesEditor(
            string serviceName,
            string displayName,
            IReadOnlyList<string> currentDependencies,
            IReadOnlyList<string> allServices,
            IReadOnlyDictionary<string, List<string>> allDependencies)
        {
            var window = new ServiceDependenciesEditWindow(
                serviceName, displayName, currentDependencies, allServices, allDependencies);
            if (!window.ShowSync(this))
                return null;
            return window.Result;
        }

        /// <summary>
        /// «Перенести в группу» (issue #11, 1.0.0.14): диалог выбора места для службы.
        /// null — отмена; «» (пусто) — «Без группы»; иначе — имя группы.
        /// </summary>
        private string? ShowGroupPicker(string serviceName)
        {
            var window = new ServiceGroupPickerWindow(
                serviceName, _vm.GetGroupNames(), _vm.CurrentGroupOf(serviceName));
            if (!window.ShowSync(this))
                return null;
            return window.SelectedGroupName;
        }

        // ===================== Построители =====================

        /// <summary>Кнопка действия: значок (цветной, issue #11) + подпись.</summary>
        private static Button BuildActionButton(string text, string icon, Action onClick, string? iconColorHex = null)
        {
            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        BuildIconOrGlyph(icon, UiMetrics.IconControl, iconColorHex),
                        new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                Padding = new Thickness(12, 5)
            };
            button.Styled(ControlThemes.ModernButton);
            ThemeBrushes.Bind(button, Button.BackgroundProperty, "ItemHoverBrush");
            // Issue #241: ModernButton задаёт белый текст для акцентной заливки;
            // при светлом фоне ItemHoverBrush текст/значок берут TextPrimaryBrush.
            ThemeBrushes.Bind(button, Button.ForegroundProperty, "TextPrimaryBrush");
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>
        /// Содержимое кнопки: ключ <c>Icon*</c> — векторная иконка набора темы (P1a),
        /// иначе — текстовый глиф для обратной совместимости с остальными кнопками окна.
        /// </summary>
        private static Control BuildIconOrGlyph(string icon, double size, string? colorHex)
        {
            if (icon.StartsWith("Icon", StringComparison.Ordinal))
                return colorHex is null
                    ? IconHelper.MakeIcon(icon, size, "TextPrimaryBrush")
                    : IconHelper.MakeIcon(icon, size, Themes.ThemeBrushes.FromSpec(colorHex));
            return new TextBlock
            {
                Text = icon,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = colorHex is null ? null : Themes.ThemeBrushes.FromSpec(colorHex)
            };
        }

        /// <summary>
        /// Узкая кнопка-иконка с подсказкой. Ключ <c>Icon*</c> даёт векторную иконку
        /// активного набора, иначе — текстовый глиф (обратная совместимость).
        /// </summary>
        private static Button BuildIconButton(string icon, string tooltip, Action onClick, string? iconColorHex = null)
        {
            var button = new Button
            {
                Content = BuildIconOrGlyph(icon, UiMetrics.IconControl, iconColorHex),
                Padding = new Thickness(8, 5)
            };
            ToolTip.SetTip(button, tooltip);
            button.Styled(ControlThemes.ModernButton);
            ThemeBrushes.Bind(button, Button.BackgroundProperty, "ItemHoverBrush");
            // Issue #241: ModernButton задаёт белый текст для акцентной заливки;
            // при светлом фоне ItemHoverBrush текст/значок берут TextPrimaryBrush.
            ThemeBrushes.Bind(button, Button.ForegroundProperty, "TextPrimaryBrush");
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>
        /// Кнопка команды службы: только цветная иконка, без подписи (замечание 7OH
        /// 18.10: «выключить надписи у кнопок управления состоянием на панели»);
        /// подпись — подсказкой. По ширине чуть больше кнопки «Добавить группу»
        /// (Padding 13,5 и MinWidth 44 против 8,5 у обычной кнопки-иконки).
        /// </summary>
        private static Button BuildCommandIconButton(string icon, string tooltip, Action onClick, string iconColorHex)
        {
            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = icon,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.Parse(iconColorHex))
                },
                Padding = new Thickness(13, 5),
                MinWidth = 44
            };
            ToolTip.SetTip(button, tooltip);
            button.Styled(ControlThemes.ModernButton);
            ThemeBrushes.Bind(button, Button.BackgroundProperty, "ItemHoverBrush");
            // Issue #241: ModernButton задаёт белый текст для акцентной заливки;
            // при светлом фоне ItemHoverBrush текст/значок берут TextPrimaryBrush.
            ThemeBrushes.Bind(button, Button.ForegroundProperty, "TextPrimaryBrush");
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>
        /// Кнопка-иконка с векторной иконкой из темы для «Свернуть все»/«Развернуть все»
        /// (issue #11, замечание 7OH: глифы ⏷/⏶ не совпадали с главным окном). Использует
        /// те же ключи иконок, что панель главного окна (MainWindow.Avalonia.Columns.cs,
        /// HeaderIconButton), размер 18 и кисть TextSecondaryBrush — как там.
        /// </summary>
        private static Button BuildToolbarIconButton(string iconKey, string tooltip, Action onClick)
        {
            var button = new Button
            {
                Content = IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(UiMetrics.IconToolbar), "TextSecondaryBrush"),
                Padding = new Thickness(8, 5)
            };
            ToolTip.SetTip(button, tooltip);
            button.Styled(ControlThemes.ModernButton);
            ThemeBrushes.Bind(button, Button.BackgroundProperty, "ItemHoverBrush");
            // Issue #241: ModernButton задаёт белый текст для акцентной заливки;
            // при светлом фоне ItemHoverBrush текст/значок берут TextPrimaryBrush.
            ThemeBrushes.Bind(button, Button.ForegroundProperty, "TextPrimaryBrush");
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>Вертикальный разделитель в строке кнопок.</summary>
        private static Border Divider() => new()
        {
            Width = 1,
            Height = 18,
            Margin = new Thickness(0, 0, 6, 0)
        };

        /// <summary>
        /// Строка списка (служба или группа, issue #11, итерация 2): кружок статуса
        /// (обновляется при смене StatusColorHex) + иконка-индикатор группы (только для
        /// групп) + отображаемое имя + статус; контекстное меню — по типу строки.
        /// </summary>
        private Control BuildRow(ServiceListRow row)
        {
            var dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            void ApplyStatusColor()
            {
                try
                {
                    dot.Fill = new SolidColorBrush(Color.Parse(row.StatusColorHex));
                }
                catch
                {
                    // Аудит UI v100114: вместо фиксированного серого — вторичный текст темы
                    // (в светлой схеме выглядит так же, в тёмной читается).
                    dot.Fill = Themes.ThemeBrushes.Get("TextSecondaryBrush", "#64748B");
                }
            }

            ApplyStatusColor();
            row.PropertyChanged += OnRowPropertyChanged;

            void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(ServiceListRow.StatusColorHex))
                    ApplyStatusColor();
            }

            // Иконка-индикатор группы (видна только для строк-групп).
            var groupIcon = IconHelper.MakeIcon("IconPackage", UiMetrics.IconControl,
                Themes.ThemeBrushes.Get("PurpleAccentBrush", "#7C3AED"));
            groupIcon.Margin = new Thickness(0, 0, 6, 0);
            groupIcon.IsVisible = row.IsGroup;

            var name = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            name.Bind(TextBlock.TextProperty, new Binding(nameof(ServiceListRow.DisplayName)));

            var nameCell = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(new GridLength(1, GridUnitType.Star))
                }
            };
            Grid.SetColumn(dot, 0);
            Grid.SetColumn(groupIcon, 1);
            Grid.SetColumn(name, 2);
            nameCell.Children.Add(dot);
            nameCell.Children.Add(groupIcon);
            nameCell.Children.Add(name);

            // Колонка «К-во зависимостей» (issue #221): число или «—» для службы; пусто для группы.
            var depsCount = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = 12,
                Opacity = 0.7
            };
            depsCount.Bind(TextBlock.TextProperty, new Binding(nameof(ServiceListRow.DependenciesCountText)));
            if (!string.IsNullOrEmpty(row.DependenciesTooltip))
                ToolTip.SetTip(depsCount, row.DependenciesTooltip);

            var status = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12,
                Opacity = 0.65,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            status.Bind(TextBlock.TextProperty, new Binding(nameof(ServiceListRow.StatusText)));

            // Галочка «Временно отключить» (issue #37): центрирована в 4-й колонке.
            var temporarilyDisabledCheck = new CheckBox
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(temporarilyDisabledCheck, LocalizationManager.T("Services.TemporarilyDisable"));
            temporarilyDisabledCheck.Bind(
                CheckBox.IsCheckedProperty,
                new Binding(nameof(ServiceListRow.IsTemporarilyDisabled), BindingMode.TwoWay));

            // 4-колоночная строка таблицы (issue #221): Служба | К-во зависимостей | Статус | Временное отключение.
            var grid = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = row.IsGroup ? new Thickness(0, 0, 0, 2) : new Thickness(0),
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                    new ColumnDefinition(new GridLength(140, GridUnitType.Pixel)),
                    new ColumnDefinition(new GridLength(130, GridUnitType.Pixel)),
                    new ColumnDefinition(new GridLength(160, GridUnitType.Pixel))
                }
            };
            Grid.SetColumn(nameCell, 0);
            Grid.SetColumn(depsCount, 1);
            Grid.SetColumn(status, 2);
            Grid.SetColumn(temporarilyDisabledCheck, 3);
            grid.Children.Add(nameCell);
            grid.Children.Add(depsCount);
            grid.Children.Add(status);
            grid.Children.Add(temporarilyDisabledCheck);

            // Правый клик по строке выбирает её (команды действуют на SelectedRow).
            grid.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(grid).Properties.IsRightButtonPressed)
                {
                    _servicesList.SelectedItem = row;
                    _vm.SelectedRow = row;
                }
            };

            // Контекстное меню строки: для службы — команды службы; для группы — команды
            // группы + «Изменить/Удалить группу» + перемещение (issue #11, итерация 2).
            // Пункты с цветными иконками и стиль скина — как контекстное меню основного
            // окна (1.0.0.14; issue #11, замечание 7OH 18.10).
            var menu = new ContextMenu().Styled(ControlThemes.ModernContextMenu);
            if (row.IsGroup)
            {
                AddRowMenuCommand(menu, "Services.Start", _vm.StartGroupCommand, "▶", "@SuccessBrush");
                AddRowMenuCommand(menu, "Services.Stop", _vm.StopGroupCommand, "■", "@ErrorBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.Pause", _vm.PauseGroupCommand, "❚❚", "@WarningBrush");
                AddRowMenuCommand(menu, "Services.Continue", _vm.ContinueGroupCommand, ServiceCommandGlyphs.ContinueGlyph, "@InfoBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.Restart", _vm.RestartGroupCommand, "⟲", "@InfoBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.EditGroup", _vm.EditGroupCommand, "IconEdit", "@PurpleAccentBrush");
                AddRowMenuCommand(menu, "Services.DeleteGroup", _vm.DeleteGroupCommand, "IconDelete", "@ErrorBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.MoveUp", _vm.MoveUpCommand, "IconArrowUp", "@InfoBrush");
                AddRowMenuCommand(menu, "Services.MoveDown", _vm.MoveDownCommand, "IconArrowDown", "@InfoBrush");
            }
            else
            {
                AddRowMenuCommand(menu, "Services.Start", _vm.StartCommand, "▶", "@SuccessBrush");
                AddRowMenuCommand(menu, "Services.Stop", _vm.StopCommand, "■", "@ErrorBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.Pause", _vm.PauseCommand, "❚❚", "@WarningBrush");
                AddRowMenuCommand(menu, "Services.Continue", _vm.ContinueCommand, ServiceCommandGlyphs.ContinueGlyph, "@InfoBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.Restart", _vm.RestartCommand, "⟲", "@InfoBrush");
                menu.Items.Add(new Separator());
                // «Зависимости…» (issue #221) и «Перенести в группу» (issue #11): только для службы.
                AddRowMenuCommand(menu, "Services.Dependencies.MenuItem", _vm.EditServiceDependenciesCommand, "IconEdit", "@PurpleAccentBrush");
                AddRowMenuCommand(menu, "Services.MoveToGroup", _vm.MoveToGroupCommand, "IconSwap", "@InfoBrush");
                menu.Items.Add(new Separator());
                AddRowMenuCommand(menu, "Services.MoveUp", _vm.MoveUpCommand, "IconArrowUp", "@InfoBrush");
                AddRowMenuCommand(menu, "Services.MoveDown", _vm.MoveDownCommand, "IconArrowDown", "@InfoBrush");
            }
            grid.ContextMenu = menu;

            return grid;
        }

        private static void AddRowMenuCommand(
            ContextMenu menu, string textKey, System.Windows.Input.ICommand command,
            string? icon = null, string? colorHex = null)
        {
            // Пункт добавляется с командой VM (не биндингом): контекстное меню лежит вне
            // визуального дерева, команда уже резолвлена в конструкторе строки. Иконка —
            // цветной глиф, как в контекстном меню основного окна (issue #11, 1.0.0.14).
            // Стиль скина ModernMenuItem — чтобы меню выглядело «родно» (issue #11, 7OH 18.10).
            var item = new MenuItem { Header = LocalizationManager.T(textKey), Command = command }
                .Styled(ControlThemes.ModernMenuItem);
            if (icon is not null)
            {
                // P1b аудита UI: ключ Icon* — векторная иконка активного набора,
                // иначе — цветной глиф (команды служб пока остаются глифами).
                item.Icon = BuildIconOrGlyph(icon, UiMetrics.IconControl, colorHex);
            }
            menu.Items.Add(item);
        }
    }
}
#endif