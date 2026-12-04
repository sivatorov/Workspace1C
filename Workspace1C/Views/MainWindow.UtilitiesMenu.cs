#if WINDOWS
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C;

/// <summary>
/// WPF-построитель меню «Утилиты» (issue #374): динамическое построение ContextMenu
/// по каталогу <see cref="UtilitiesMenuCatalog"/> + компоновке <see cref="UtilitiesMenuLayout"/>,
/// полученной из <see cref="UtilitiesMenuResolver.Resolve"/>. Заменяет статическое
/// XAML-меню в <c>MainWindow.xaml</c> (обратная совместимость: при выключенной правке
/// структуры меню компоновка — стандартная, и меню выглядит ровно как раньше).
/// </summary>
public partial class MainWindow
{
    /// <summary>
    /// Последнее открытое меню раздела верхней панели (навигация 1.0.1.99): при открытии
    /// следующего меню раздела предыдущее принудительно закрывается, чтобы на экране не
    /// висели одновременно два меню («Серверы», «Обслуживание», «Инструменты», «Ещё»).
    /// Ссылка обнуляется по событию <see cref="System.Windows.Controls.ContextMenu.Closed"/>.
    /// </summary>
    private ContextMenu? _openSectionMenu;

    /// <summary>
    /// Строит меню «Утилиты» верхней панели по каталогу+компоновке (issue #374).
    /// Issue #146: отображается сохранённая компоновка из
    /// <c>utilities_menu_layout.json</c>, если она есть (независимо от флага правки);
    /// без файла — стандартная. Новые пункты программы (признак «новинка»), не
    /// размещённые в компоновке, автоматически попадают в подменю «Новинки программы»
    /// в конце меню.
    /// </summary>
    private ContextMenu BuildUtilitiesMenu(string? sectionGroupId = null)
    {
        var menu = new ContextMenu
        {
            Style = TryFindResource("ModernContextMenu") as Style,
            DataContext = DataContext,
        };
        if (_viewModel is null)
            return menu;

        var store = AppServices.TryGetService<IUtilitiesMenuLayoutStore>();
        var settings = new AppSettings();
        settings.UtilitiesMenuEditingEnabled = _viewModel.UtilitiesMenuEditingEnabled;
        // «Новинки программы» (issue #4): группа автоматически добавляется в компоновку
        // (даже если её нет в файле), в неё попадают пункты, отсутствующие в файле.
        // Видимость группы зафиксирована — скрытие в редакторе не влияет на отображение.
        var fullLayout = UtilitiesMenuResolver.ResolveForDisplay(settings, store);
        if (fullLayout is null)
            return menu;

        // Навигация 1.0.1.99: кнопка раздела открывает только свой раздел.
        // Issue #146: кнопка «Утилиты» без идентификатора раздела открывает группу
        // «Утилиты» (куда миграция перенесла пользовательское меню); если такой группы
        // нет — полную компоновку (пользовательское плоское меню). Скрытый раздел
        // не открывается (ExtractSection → null).
        if (sectionGroupId is null
            && fullLayout.Root.Any(n => n is not null
                && string.Equals(n.Kind, "group", StringComparison.Ordinal)
                && string.Equals(n.GroupId, UtilitiesMenuCatalog.GroupUtilities, StringComparison.Ordinal)))
        {
            sectionGroupId = UtilitiesMenuCatalog.GroupUtilities;
        }

        UtilitiesMenuLayout? layout = fullLayout;
        if (sectionGroupId is not null
            && !UtilitiesSectionMenuPlanner.IsUtilitiesSection(sectionGroupId))
        {
            // Issue #146: стандартный раздел открывается по GroupId, пользовательская
            // группа верхнего уровня — по стабильному NodeId.
            layout = UtilitiesMenuLayouts.ExtractSection(fullLayout, sectionGroupId)
                     ?? UtilitiesMenuLayouts.ExtractSectionByNodeId(fullLayout, sectionGroupId);
            if (layout is null)
                return menu;
            if (string.Equals(sectionGroupId, UtilitiesMenuCatalog.GroupMore, StringComparison.Ordinal)
                || string.Equals(sectionGroupId, UtilitiesMenuCatalog.GroupUtilities, StringComparison.Ordinal))
            {
                var newItems = fullLayout.Root.FirstOrDefault(n =>
                    string.Equals(n.Kind, "group", StringComparison.Ordinal)
                    && string.Equals(n.GroupId, UtilitiesMenuCatalog.GroupNewItems, StringComparison.Ordinal));
                if (newItems is not null)
                    layout.Root.Add(newItems);
            }
        }

        AppendNodes(menu.Items, layout.Root);

        // Issue #198: обе стартовые опции («Автозапуск при старте ОС» и «Сворачивать
        // после запуска») доступны прямо из меню «Утилиты» — не только в окне «Настройки».
        // Показываем их только в самом меню «Утилиты», не засоряя разделы
        // «Серверы»/«Обслуживание»/«Инструменты».
        if (sectionGroupId is null
            || string.Equals(sectionGroupId, UtilitiesMenuCatalog.GroupUtilities, StringComparison.Ordinal))
        {
            AppendStartupOptionsItems(menu.Items);
        }

        // issue #146 (1.0.1.103): сноска «* — доступно в версии PRO» убрана.
        // Она не объясняла, к какому пункту относится, и путала пользователей;
        // закрытые функции по-прежнему показывают подсказку о редакции PRO.
        return menu;
    }

    /// <summary>
    /// Issue #198: добавляет в меню «Утилиты» два переключаемых пункта стартовых опций —
    /// «Автозапуск при старте ОС» и «Сворачивать после запуска». Перед построением
    /// автозапуск сверяется с фактическим состоянием системы (реестр), чтобы галочка
    /// отражала реальность. Переключение применяется сразу и сохраняется
    /// (<c>ApplyAutoStart</c> / <c>ApplyMinimizeOnStartup</c>).
    /// </summary>
    private void AppendStartupOptionsItems(ItemCollection target)
    {
        if (_viewModel is null || target is null)
            return;

        // Галочка автозапуска — по фактическому состоянию системы, а не только по настройке.
        _viewModel.SyncAutoStartState();

        var options = StartupOptionsMenu.Build(
            _viewModel.AutoStartEnabled, _viewModel.MinimizeOnStartup);
        if (options.Count == 0)
            return;

        target.Add(new Separator());
        foreach (var option in options)
        {
            var item = new MenuItem
            {
                Style = TryFindResource("ModernMenuItem") as Style,
                Header = option.Text,
                IsCheckable = true,
                IsChecked = option.IsChecked,
                // Меню не закрывается при переключении — можно сразу задать обе опции.
                StaysOpenOnClick = true,
            };
            var id = option.Id;
            item.Click += (_, _) =>
            {
                if (id == StartupOptionsMenu.AutoStartId)
                    _viewModel.ApplyAutoStart(item.IsChecked);
                else if (id == StartupOptionsMenu.MinimizeOnStartupId)
                    _viewModel.ApplyMinimizeOnStartup(item.IsChecked);
            };
            target.Add(item);
        }
    }

    /// <summary>Рекурсивно добавляет узлы компоновки в целевой список пунктов меню.</summary>
    /// <param name="isTopLevel">true — узлы корня (группы видны на основной панели);
    /// false — вложенные группы (issue #146: всегда с подписью).</param>
    private void AppendNodes(ItemCollection target, List<UtilitiesMenuNode> nodes, bool isTopLevel = true)
    {
        if (nodes is null || target is null)
            return;
        foreach (var node in nodes)
        {
            if (node is null || !node.Visible)
                continue;
            if (node.SeparatorBefore && target.Count > 0)
                target.Add(new Separator());
            if (string.Equals(node.Kind, "separator", StringComparison.Ordinal))
            {
                // Узел-разделитель (issue #374): отдельный элемент дерева компоновки.
                if (target.Count > 0)
                    target.Add(new Separator());
                continue;
            }
            if (string.Equals(node.Kind, "placeholder", StringComparison.Ordinal))
            {
                // Публичная сборка: 2.x-функция физически отсутствует. Показываем
                // недоступный пункт «только в официальной сборке» без External-экшена.
                var placeholder = CreatePlaceholderItem(node);
                if (placeholder is not null)
                    target.Add(placeholder);
                continue;
            }
            if (string.Equals(node.Kind, "group", StringComparison.Ordinal))
            {
                var title = GroupTitle(node);
                // issue #146: режим «Иконка» / «С надписью» — единый расчёт для WPF
                // и Avalonia (UtilitiesMenuGroupPresentation). Для вложенных групп
                // подпись показывается всегда, даже если в layout сохранён Icon.
                var presentation = UtilitiesMenuGroupPresentation.Build(node, title, isTopLevel);
                var icon = GroupIcon(node);
                var sub = new MenuItem
                {
                    Style = TryFindResource("ModernMenuItem") as Style,
                    ToolTip = presentation.ToolTip,
                };
                if (presentation.ShowLabel)
                {
                    sub.Header = title;
                    sub.Icon = icon;
                }
                else
                {
                    // Только иконка с подсказкой: заголовком служит сама иконка.
                    sub.Header = icon;
                }
                AppendNodes(sub.Items, node.Children, isTopLevel: false);
                target.Add(sub);
            }
            else
            {
                var item = CreateItem(node);
                if (item is not null)
                    target.Add(item);
            }
        }
    }

    /// <summary>Заголовок группы: пользовательский или локализованный стандартный.</summary>
    private string GroupTitle(UtilitiesMenuNode node)
    {
        if (!string.IsNullOrWhiteSpace(node.CustomTitle))
            return node.CustomTitle!;
        var key = UtilitiesMenuCatalog.GroupTitleKey(node.GroupId ?? string.Empty);
        return string.IsNullOrEmpty(key) ? string.Empty : LocalizationManager.T(key);
    }

    /// <summary>Иконка группы: внешний файл → пользовательская → стандартная каталога.</summary>
    private object? GroupIcon(UtilitiesMenuNode node)
    {
        if (!string.IsNullOrWhiteSpace(node.ExternalIconPath))
            return CreateExternalIcon(node.ExternalIconPath!);
        // issue #146: иконка группы берётся из сохранённого узла (IconKey/IconColor);
        // при отсутствии — стандартная иконка группы или детерминированная «папка».
        // Особый PackIcon-путь для «Новинок программы» убран: все группы (включая
        // NewBox) рисуются одной геометрией Icon* через ResolveGroupIconKeyWpf, поэтому
        // правка группы, дерево, поле выбора и реальное меню показывают одну иконку.
        var iconKey = UtilitiesMenuCatalog.ResolveGroupIconKeyWpf(node.GroupId, node.IconKey);
        var color = !string.IsNullOrWhiteSpace(node.IconColor)
            ? node.IconColor!
            : UtilitiesMenuCatalog.ResolveGroupIconColor(node.GroupId ?? string.Empty, ActiveScheme, IsDarkTheme);
        if (string.IsNullOrWhiteSpace(color))
            color = "#6B7280";
        return CreateMenuIcon(iconKey, color);
    }

    /// <summary>Создаёт пункт меню по узлу-ссылке на пункт каталога (null — неизвестный пункт).</summary>
    private MenuItem? CreateItem(UtilitiesMenuNode node)
    {
        var catalogItem = UtilitiesMenuCatalog.Find(node.ItemId);
        if (catalogItem is null)
            return null;
        // Пункты только для Avalonia/Linux в WPF-меню не показываются.
        if (catalogItem.LinuxOnly)
            return null;

        var item = new MenuItem
        {
            Header = catalogItem.DisplayText(),
            Style = TryFindResource("ModernMenuItem") as Style,
        };
        // Новые 2.x-пункты без ключа: подсказка «требуется ключ» (Pro.RequiredFormat).
        var toolTip = catalogItem.DisplayToolTip();
        if (!string.IsNullOrWhiteSpace(toolTip))
            item.ToolTip = toolTip;
        item.Icon = ItemIcon(node, catalogItem);
        var hotkey = HotkeyFor(catalogItem.HotkeyKey);
        if (!string.IsNullOrWhiteSpace(hotkey))
            item.InputGestureText = hotkey!;
        ApplyCommand(item, catalogItem);
        return item;
    }

    /// <summary>
    /// Пункт-заглушка публичной сборки: новая 2.x-функция отсутствует физически.
    /// Пункт недоступен, показывает «только в официальной сборке» и НЕ вызывает
    /// несуществующий External-экшен (issue #119, T5).
    /// </summary>
    private MenuItem? CreatePlaceholderItem(UtilitiesMenuNode node)
    {
        if (!Enum.TryParse<Services.Licensing.ProFeature>(node.ItemId, out var feature))
            return null;
        var title = LocalizationManager.T(Services.Licensing.ProFeatures.TitleKey(feature));
        return new MenuItem
        {
            Header = title + " — " + LocalizationManager.T("Pro.FeatureStatus.OfficialBuildOnly"),
            // Ключ здесь не поможет: кода функции в публичной сборке нет. Подсказка
            // «требуется ключ» вводила в заблуждение уже лицензированных пользователей.
            ToolTip = string.Format(LocalizationManager.T("Pro.OfficialBuildOnlyFormat"), title),
            IsEnabled = false,
            Style = TryFindResource("ModernMenuItem") as Style,
        };
    }

    /// <summary>Иконка пункта: внешний файл → пользовательская → из каталога.</summary>
    private object? ItemIcon(UtilitiesMenuNode node, UtilitiesMenuItem catalogItem)
    {
        if (!string.IsNullOrWhiteSpace(node.ExternalIconPath))
            return CreateExternalIcon(node.ExternalIconPath!);
        // issue #146: неизвестный пользовательский ключ не должен «терять» иконку —
        // падаем на иконку каталога (тот же детерминированный fallback, что в редакторе).
        var iconKey = node.IconKey;
        if (string.IsNullOrWhiteSpace(iconKey)
            || string.IsNullOrWhiteSpace(UtilitiesMenuCatalog.WpfIconGeometryKey(iconKey)))
        {
            iconKey = catalogItem.WpfIconKind;
        }
        var color = !string.IsNullOrWhiteSpace(node.IconColor)
            ? node.IconColor!
            : UtilitiesMenuCatalog.ResolveItemIconColor(catalogItem, ActiveScheme, IsDarkTheme);
        return CreateMenuIcon(iconKey, color);
    }

    /// <summary>
    /// Иконка меню 16×16 по ключу (PackIcon-имя каталога или уже ключ геометрии <c>Icon*</c>).
    /// Геометрия резолвится через <see cref="Converters.IconKeyToGeometryConverter.ResolveGeometry"/>
    /// с учётом активного набора иконок (Задача 5): для Outline — контурный вариант, при его
    /// отсутствии — Fluent-геометрия. Цвет — из активной схемы (см. ParseMenuIconColor).
    /// </summary>
    private Path? CreateMenuIcon(string iconKey, string colorHex)
    {
        if (string.IsNullOrWhiteSpace(iconKey))
            return null;
        var geometryKey = UtilitiesMenuCatalog.WpfIconGeometryKey(iconKey);
        if (string.IsNullOrWhiteSpace(geometryKey))
            return null;
        var geometry = Converters.IconKeyToGeometryConverter.ResolveGeometry(geometryKey);
        if (geometry is null || geometry.IsEmpty())
            return null;
        return new Path
        {
            Data = geometry,
            Fill = ParseMenuIconColor(colorHex),
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>Изображение из внешнего файла (иконка «извне», назначается в редакторе структуры).</summary>
    private object? CreateExternalIcon(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            var uri = new Uri("file:///" + path.Replace("\\", "/"));
            var source = new BitmapImage(uri);
            return new Image { Source = source, Width = 16, Height = 16 };
        }
        catch
        {
            // Нечитаемый/отсутствующий файл иконки не должен ронять построение меню.
            return null;
        }
    }

    /// <summary>Цвет иконки: разбор #RRGGBB; при сбое — серый (как у «Без группы»).</summary>
    private Brush ParseMenuIconColor(string colorHex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(colorHex))
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorHex));
        }
        catch { /* невалидный цвет — серый */ }
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6B7280"));
    }

    /// <summary>Хоткей пункта по имени свойства MainViewModel (из каталога); null — нет хоткея.</summary>
    private string? HotkeyFor(string? hotkeyKey)
    {
        if (string.IsNullOrWhiteSpace(hotkeyKey))
            return null;
        switch (hotkeyKey)
        {
            case "HotkeyCommandPalette": return _viewModel.HotkeyCommandPalette;
            case "HotkeyActualReleases": return _viewModel.HotkeyActualReleases;
            case "HotkeyCollectDiagnostics": return _viewModel.HotkeyCollectDiagnostics;
            case "HotkeyPlatformUpdate": return _viewModel.HotkeyPlatformUpdate;
            case "HotkeyServerConsole": return _viewModel.HotkeyServerConsole;
            case "HotkeyServices": return _viewModel.HotkeyServices;
            case "HotkeyLockApp": return _viewModel.HotkeyLockApp;
            case "HotkeyRunBackup": return _viewModel.HotkeyRunBackup;
            default: return null;
        }
    }

    /// <summary>Привязывает команду/действие к пункту меню по виду команды каталога.</summary>
    private void ApplyCommand(MenuItem item, UtilitiesMenuItem catalogItem)
    {
        switch (catalogItem.CommandKind)
        {
            case UtilitiesMenuCommandKind.CommandPalette:
                item.Command = _viewModel.CommandPaletteCommand; break;
            case UtilitiesMenuCommandKind.ShowActualReleases:
                item.Command = _viewModel.ShowActualReleasesCommand; break;
            case UtilitiesMenuCommandKind.ShowPlatformUpdate:
                item.Command = _viewModel.ShowPlatformUpdateCommand; break;
            case UtilitiesMenuCommandKind.ShowPlatformDownload:
                item.Command = _viewModel.ShowPlatformDownloadCommand; break;
            case UtilitiesMenuCommandKind.ServerMonitor:
                item.Command = _viewModel.ServerMonitorCommand; break;
            case UtilitiesMenuCommandKind.Services:
                item.Command = _viewModel.ShowServicesCommand; break;
            case UtilitiesMenuCommandKind.OpenServerConsole:
                item.Command = _viewModel.OpenServerConsoleCommand; break;
            // Регистрация компонентов консоли (issue #135, Windows-only).
            case UtilitiesMenuCommandKind.RegisterServerConsoleComponents:
                item.Command = _viewModel.RegisterServerConsoleComponentsCommand; break;
            case UtilitiesMenuCommandKind.LockApp:
                item.Command = _viewModel.LockAppCommand; break;
            case UtilitiesMenuCommandKind.UnlockPrivateBases:
                item.Command = _viewModel.UnlockPrivateBasesCommand; break;
            case UtilitiesMenuCommandKind.ChangeAppLock:
                item.Command = _viewModel.ChangeAppLockCommand; break;
            case UtilitiesMenuCommandKind.RunBackupScenario:
                item.Command = _viewModel.RunBackupScenarioCommand; break;
            case UtilitiesMenuCommandKind.MaintenanceCenter:
                item.Command = _viewModel.MaintenanceCenterCommand; break;
            case UtilitiesMenuCommandKind.OpenConfigTypesEdit:
                item.Click += (_, _) => _viewModel.OpenConfigTypesEdit(); break;
            case UtilitiesMenuCommandKind.OpenItsAccounts:
                item.Click += (_, _) => _viewModel.OpenItsAccounts(); break;
            case UtilitiesMenuCommandKind.OpenNotificationChannels:
                item.Click += (_, _) => _viewModel.OpenNotificationChannels(); break;
            case UtilitiesMenuCommandKind.OpenScheduledTasks:
                item.Click += (_, _) => OnScheduledTasksMenuClick(item, new RoutedEventArgs()); break;
            case UtilitiesMenuCommandKind.ShowBackupScenarios:
                item.Command = _viewModel.ShowBackupScenariosCommand; break;
            case UtilitiesMenuCommandKind.ShowScriptsSettings:
                item.Command = _viewModel.ShowScriptsSettingsCommand; break;
            case UtilitiesMenuCommandKind.UsageStatistics:
                item.Command = _viewModel.UsageStatisticsCommand; break;
            case UtilitiesMenuCommandKind.ConfigDiff:
                item.Command = _viewModel.ConfigDiffCommand; break;
            case UtilitiesMenuCommandKind.MetadataExplorer:
                item.Command = _viewModel.MetadataExplorerCommand; break;
            case UtilitiesMenuCommandKind.RepositoryBatchUpdate:
                item.Command = _viewModel.RepositoryBatchUpdateCommand; break;
            case UtilitiesMenuCommandKind.RepositoryBrowser:
                item.Command = _viewModel.RepositoryBrowserCommand; break;
            // Массовые операции по списку баз (issue #91).
            case UtilitiesMenuCommandKind.BatchDumpDt:
                item.Command = _viewModel.BatchDumpDtCommand; break;
            case UtilitiesMenuCommandKind.BatchLoadCf:
                item.Command = _viewModel.BatchLoadCfCommand; break;
            case UtilitiesMenuCommandKind.ExportBasesCsv:
                item.Command = _viewModel.ExportBasesCsvCommand; break;
            case UtilitiesMenuCommandKind.ExportBasesHtml:
                item.Command = _viewModel.ExportBasesHtmlCommand; break;
            case UtilitiesMenuCommandKind.ExportBasesJson:
                item.Command = _viewModel.ExportBasesJsonCommand; break;
            case UtilitiesMenuCommandKind.ImportBasesJson:
                item.Command = _viewModel.ImportBasesJsonCommand; break;
            // Экспорт/импорт в произвольный файл *.v8i (issue #29): те же команды, что
            // в настройках (вкладка «Базы» → «Список баз»), с теми же диалогами.
            case UtilitiesMenuCommandKind.ExportBasesV8iFile:
                item.Command = _viewModel.ExportToIbasesFileCommand; break;
            case UtilitiesMenuCommandKind.ImportBasesV8iFile:
                item.Command = _viewModel.ImportFromIbasesFileCommand; break;
            case UtilitiesMenuCommandKind.ImportClusterInfobases:
                item.Command = _viewModel.ImportClusterInfobasesCommand; break;
            case UtilitiesMenuCommandKind.MigrateClusterInfobases:
                item.Command = _viewModel.MigrateClusterInfobasesCommand; break;
            // Issue #146 (A4): «Инспектор процессов 1С» — снова пункт «Утилит»
            // (по умолчанию на верхнем уровне панели), хоткей Ctrl+Alt+I сохранён.
            case UtilitiesMenuCommandKind.ProcessInspector:
                item.Command = _viewModel.ProcessInspectorCommand; break;
            case UtilitiesMenuCommandKind.KillOneCProcesses:
                item.Command = _viewModel.KillOneCProcessesCommand; break;
            case UtilitiesMenuCommandKind.ConnectionReplace:
                item.Click += (_, _) => OnUtilitiesConnectionReplace_Click(item, new RoutedEventArgs()); break;
            case UtilitiesMenuCommandKind.UndoConnectionReplace:
                item.IsEnabled = _viewModel.CanUndoConnectionReplace;
                item.Click += (_, _) => OnUtilitiesUndoConnectionReplace_Click(item, new RoutedEventArgs()); break;
            case UtilitiesMenuCommandKind.RemoveMissingFileBases:
                item.Command = _viewModel.RemoveMissingFileBasesCommand; break;
            case UtilitiesMenuCommandKind.CheckForUpdates:
                item.Click += (_, _) => OnCheckForUpdatesMenuClick(item, new RoutedEventArgs()); break;
            case UtilitiesMenuCommandKind.ShowLicense:
                item.Click += (_, _) => new LicenseWindow { Owner = this }.ShowDialog(); break;
            case UtilitiesMenuCommandKind.ShowHowToBuy:
                item.Click += (_, _) => new HowToBuyWindow { Owner = this }.ShowDialog(); break;
            case UtilitiesMenuCommandKind.External:
                // Единый гейт на уровне меню: без ключа — окно «Лицензия», действие
                // не выполняется; повторного окна из команды модуля нет (issue #119, T5).
                item.Click += (_, _) => UtilitiesMenuCatalog.ExecuteExternalGated(catalogItem.Id); break;
            case UtilitiesMenuCommandKind.EventLog:
                item.Command = _viewModel.EventLogCommand; break;
            case UtilitiesMenuCommandKind.SharedLists:
                item.Command = _viewModel.SharedListsCommand; break;
            case UtilitiesMenuCommandKind.TelegramBot:
                item.Command = _viewModel.TelegramBotCommand; break;
            case UtilitiesMenuCommandKind.DbmsBackup:
                item.Command = _viewModel.DbmsBackupCommand; break;
            case UtilitiesMenuCommandKind.ServerAlerts:
                item.Command = _viewModel.ServerAlertsCommand; break;
            case UtilitiesMenuCommandKind.TechLog:
                item.Command = _viewModel.TechLogCommand; break;
            case UtilitiesMenuCommandKind.GitVersioning:
                item.Command = _viewModel.GitVersioningCommand; break;
            case UtilitiesMenuCommandKind.ConfigExtensions:
                item.Command = _viewModel.ExtensionsCommand; break;
            case UtilitiesMenuCommandKind.InfobaseUsers:
                item.Command = _viewModel.InfobaseUsersCommand; break;
            case UtilitiesMenuCommandKind.InfobaseScheduledJobs:
                item.Command = _viewModel.ScheduledJobsCommand; break;
            case UtilitiesMenuCommandKind.CollectDiagnostics:
                // «Собрать диагностику» (issue #99): тот же сбор ZIP, что и на вкладке
                // «О программе» настроек, без открытия окна настроек.
                item.Click += async (_, _) => await OnCollectDiagnosticsMenuClickAsync(); break;
            // Команды панели, перенесённые в разделы (навигация 1.0.1.99).
            case UtilitiesMenuCommandKind.ClearCache:
                item.Command = _viewModel.ClearCacheCommand; break;
            case UtilitiesMenuCommandKind.SyncIbases:
                item.Command = _viewModel.SynchronizeWithIbasesCommand; break;
            case UtilitiesMenuCommandKind.CheckAvailability:
                item.Command = _viewModel.CheckAvailabilityCommand; break;
            case UtilitiesMenuCommandKind.ToggleTheme:
                item.Click += (_, _) =>
                {
                    _viewModel.ToggleTheme();
                    UpdateThemeButton();
                };
                break;
            case UtilitiesMenuCommandKind.SwitchUser:
                item.Command = _viewModel.SwitchUserCommand; break;
            case UtilitiesMenuCommandKind.ToggleCompact:
                item.Click += (_, _) => _viewModel.ApplyCompactMode(!_viewModel.CompactMode); break;
        }
    }

    /// <summary>
    /// «Утилиты» → «Информация» → «Собрать диагностику» (issue #99): создаёт архив
    /// диагностики (журналы приложения, трассировка модальных окон, trace.json,
    /// systeminfo.txt), копирует путь в буфер обмена и показывает сообщение.
    /// </summary>
    private async Task OnCollectDiagnosticsMenuClickAsync()
    {
        try
        {
            var result = await Services.DiagnosticsBundleService.CreateBundleAsync();
            try { System.Windows.Clipboard.SetText(result.ZipPath); }
            catch { /* буфер обмена недоступен — путь виден в сообщении */ }
            new WpfDialogService().ShowInfo(
                string.Format(LocalizationManager.T("Settings.About.DiagnosticsDone"), result.ZipPath),
                LocalizationManager.T("Common.Information"));
        }
        catch (Exception ex)
        {
            new WpfDialogService().ShowError(
                LocalizationManager.T("Settings.About.DiagnosticsFailed") + "\n" + ex.Message,
                LocalizationManager.T("Common.Error"));
        }
    }

    /// <summary>
    /// Issue #146: перестраивает кнопки разделов верхней панели по текущей компоновке
    /// (скрытый раздел не показывает кнопку; пользовательская группа верхнего уровня
    /// получает свою кнопку; компоновка без групп показывает одну кнопку «Утилиты»).
    /// Вызывается при загрузке окна и по событию
    /// <see cref="UtilitiesMenuEvents.LayoutChanged"/> — без перезапуска.
    /// </summary>
    private void UpdateSectionButtonsVisibility() => RebuildSectionButtons();

    /// <summary>
    /// Строит динамическую панель разделов: стандартные кнопки в порядке компоновки,
    /// пользовательские группы верхнего уровня и запасная кнопка «Утилиты». Режим
    /// «С надписью» берётся из <see cref="UtilitiesMenuGroupPresentation"/> — так
    /// настройка редактора реально влияет на кнопку панели (issue #146).
    /// </summary>
    private void RebuildSectionButtons()
    {
        if (SectionButtonsPanel is null || _viewModel is null)
            return;

        var store = AppServices.TryGetService<IUtilitiesMenuLayoutStore>();
        var settings = new AppSettings
        {
            UtilitiesMenuEditingEnabled = _viewModel.UtilitiesMenuEditingEnabled
        };
        var layout = UtilitiesMenuResolver.ResolveForDisplay(settings, store);

        SectionButtonsPanel.Children.Clear();
        foreach (var section in UtilitiesSectionMenuPlanner.Build(layout))
        {
            // Issue #146: корневой узел ищется и по GroupId/NodeId (группа), и по
            // ItemId (верхнеуровневый пункт) — см. FindRootNode.
            var node = UtilitiesMenuLayouts.FindRootNode(layout, section.SectionId);
            var element = BuildSectionButton(section, node);
            if (element is not null)
                SectionButtonsPanel.Children.Add(element);
        }
    }

    /// <summary>
    /// Элемент верхней панели по записи планировщика (issue #146):
    /// <see cref="UtilitiesSectionButtonKind.Group"/> — кнопка раздела,
    /// <see cref="UtilitiesSectionButtonKind.Item"/> — кнопка только с иконкой и командой
    /// пункта, <see cref="UtilitiesSectionButtonKind.Separator"/> — вертикальная черта.
    /// null — пункт неизвестен или доступен только в Avalonia/Linux (R10).
    /// </summary>
    private FrameworkElement? BuildSectionButton(UtilitiesSectionButton section, UtilitiesMenuNode? node)
    {
        if (section.Kind == UtilitiesSectionButtonKind.Separator)
            return BuildSectionSeparator();

        if (section.Kind == UtilitiesSectionButtonKind.Item)
            return BuildSectionItemButton(section, node);
        var title = !string.IsNullOrWhiteSpace(section.Title)
            ? section.Title!
            : (!string.IsNullOrWhiteSpace(section.TitleKey)
                ? LocalizationManager.T(section.TitleKey)
                : (node is not null ? GroupTitle(node) : string.Empty));
        if (string.IsNullOrWhiteSpace(title))
            title = LocalizationManager.T(UtilitiesSectionMenuPlanner.UtilitiesTitleKey);

        // Issue #146: стандартный раздел и пользовательская группа используют один
        // расчёт представления — режим «С надписью» реально применяется к кнопке.
        var presentation = node is not null
            ? UtilitiesMenuGroupPresentation.Build(node, title, isTopLevel: true)
            : null;
        var showLabel = presentation?.ShowLabel == true;
        var icon = node is not null
            ? GroupIcon(node)
            : CreateMenuIcon(UtilitiesMenuCatalog.LegacyFallbackIconKey, "#64748B");

        // Issue #146: для режима «С надписью» — отдельный стиль без фиксированных
        // 32×32. Базовый IconButton задаёт Width/Height=32, из-за чего горизонтальный
        // StackPanel с подписью обрезался, и кнопка выглядела как «только иконка»
        // (сохранённый DisplayMode=IconWithLabel при этом был верным).
        var button = new Button
        {
            Style = TryFindResource(showLabel ? "SectionLabelButton" : "IconButton") as Style,
            Margin = new Thickness(0, 0, 2, 0),
            Padding = showLabel ? new Thickness(8, 4, 8, 4) : new Thickness(6),
            MinWidth = 32,
            Tag = section.SectionId,
            ToolTip = title,
        };

        if (showLabel && icon is not null)
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (icon is FrameworkElement element)
                content.Children.Add(element);
            // Issue #177: подпись вынесенного на верхний уровень пункта следует теме.
            // Раньше кисть бралась разово через TryFindResource("TextSecondaryBrush"):
            // при запуске в тёмной теме это #CBD5E1, и после переключения на светлую
            // подпись оставалась светлой — пункт выглядел недоступным. DynamicResource
            // перекрашивает подпись при смене темы; для активного пункта берём цвет
            // основного текста темы (как у значковых кнопок), недоступные пункты
            // по-прежнему гасятся триггером IconButton (Opacity 0.4).
            var label = new TextBlock
            {
                Text = title,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            content.Children.Add(label);
            button.Content = content;
        }
        else
        {
            button.Content = icon;
        }

        button.Click += OnSectionMenuButton_Click;
        // ПКМ по любой кнопке раздела — редактор структуры меню (issue #146).
        button.PreviewMouseRightButtonDown += OnUtilitiesButton_PreviewMouseRightButtonDown;
        return button;
    }

    /// <summary>
    /// Вертикальная черта верхнеуровневого разделителя (issue #146): та же геометрия,
    /// что у статических разделителей панели инструментов (MainWindow.xaml:632).
    /// </summary>
    private Border BuildSectionSeparator()
    {
        var line = new Border
        {
            Width = 1,
            Margin = new Thickness(4, 5, 4, 5),
            Opacity = 0.55,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = TryFindResource("BorderBrushColor") as Brush
                         ?? new SolidColorBrush(Color.FromArgb(0x80, 0x6B, 0x72, 0x80)),
        };
        // ПКМ по черте — редактор структуры меню, как у кнопок разделов.
        line.PreviewMouseRightButtonDown += OnUtilitiesButton_PreviewMouseRightButtonDown;
        return line;
    }

    /// <summary>
    /// Кнопка верхнеуровневого пункта (issue #146): только иконка, подсказка — название,
    /// клик выполняет команду пункта. Команда/действие берутся из общего построителя
    /// пункта меню (<see cref="CreateItem"/>), поэтому поведение совпадает с меню.
    /// </summary>
    private Button? BuildSectionItemButton(UtilitiesSectionButton section, UtilitiesMenuNode? node)
    {
        var catalogItem = UtilitiesMenuCatalog.Find(section.ItemId);
        // Пункты только для Avalonia/Linux в WPF не показываем (R10): иначе получилась
        // бы пустая или нерабочая кнопка.
        if (catalogItem is null || catalogItem.LinuxOnly)
            return null;

        var itemNode = node ?? new UtilitiesMenuNode
        {
            Kind = "item",
            ItemId = section.ItemId,
        };
        var menuItem = CreateItem(itemNode);
        if (menuItem is null)
            return null;

        var title = catalogItem.DisplayText();
        var button = new Button
        {
            Style = TryFindResource("IconButton") as Style,
            Margin = new Thickness(0, 0, 2, 0),
            Padding = new Thickness(6),
            MinWidth = 32,
            Tag = catalogItem.Id,
            ToolTip = catalogItem.DisplayToolTip() ?? title,
            Content = menuItem.Icon,
            Command = menuItem.Command,
            IsEnabled = menuItem.IsEnabled,
        };

        // Пункты, у которых действие задано обработчиком Click (а не командой),
        // получают тот же обработчик через событие MenuItem.Click.
        if (menuItem.Command is null)
        {
            button.Click += (_, _) =>
                menuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        // ПКМ по кнопке пункта — редактор структуры меню (issue #146).
        button.PreviewMouseRightButtonDown += OnUtilitiesButton_PreviewMouseRightButtonDown;
        return button;
    }

    /// <summary>Событие изменения компоновки: обновляем кнопки разделов в UI-потоке.</summary>
    private void OnUtilitiesMenuLayoutChanged(object? sender, EventArgs e)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(UpdateSectionButtonsVisibility));
            return;
        }
        UpdateSectionButtonsVisibility();
    }

    /// <summary>Быстрая кнопка «Тема» на панели (issue #146): возвращена из «Ещё».</summary>
    private void OnQuickThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel?.ToggleTheme();
        UpdateThemeButton();
    }

    /// <summary>Быстрая кнопка «Компактный режим» на панели (issue #146).</summary>
    private void OnQuickCompactButton_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.ApplyCompactMode(!_viewModel.CompactMode);
    }

    /// <summary>Активная цветовая схема для построения меню «Утилиты» (Задача 6).</summary>
    private static Models.ColorScheme ActiveScheme => ThemeManager.CurrentScheme;

    /// <summary>Активен ли тёмный вариант темы (для выбора палитры активной схемы).</summary>
    private static bool IsDarkTheme => ThemeManager.CurrentTheme == ThemeManager.DarkThemeName;

    /// <summary>
    /// Смена полноценной темы (Задача 6): пересобираем контекстное меню кнопки «Утилиты»
    /// и обновляем его цвета/иконки на лету. Меню всё равно пересоздаётся при каждом
    /// открытии (см. <see cref="BuildUtilitiesMenu"/>), поэтому подписка лишь гарантирует
    /// мгновенное обновление уже построенного меню при переключении темы.
    /// </summary>
    private void OnThemeChanged(object? sender, EventArgs e)
    {
        // Глифы кнопок управления окном следуют набору иконок активной темы (Задача 2).
        UpdateWindowControlGlyphs();
        // Issue #188: после смены набора иконок видимость глифа «развернуть/восстановить»
        // снова приводим к фактическому состоянию окна (разметка могла перерисоваться).
        SyncWindowControlGlyphs();

        // Issue #177: подписи и значки вынесенных на верхний уровень пунктов
        // строятся кодом с кистями активной темы. Пересобираем кнопки разделов,
        // чтобы после смены темы они не остались с цветами прежней темы
        // (в частности, подпись «Утилиты» не выглядела серой/недоступной).
        RebuildSectionButtons();

        // Issue #130: ресурс BorderBrushColor заменён вместе с темой — линии сетки
        // перерисовываем после применения ресурсов (иначе они остаются с прежней,
        // в тёмной теме чёрной, кистью).
        RefreshGridLinesAfterThemeChange();

        // Контекстное меню строки базы (issue #56) строится кодом — пересобираем
        // его при смене темы, чтобы цвета/иконки обновились на лету (независимо
        // от наличия кнопки «Утилиты»).
        RebuildRowContextMenu();

        // Навигация 1.0.1.99: кнопки разделов строят меню при каждом клике,
        // поэтому обновлять заранее построенное меню не нужно.
    }
}
#endif
