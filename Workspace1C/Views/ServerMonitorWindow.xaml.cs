using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Окно «Серверы 1С» (0.3.9.124, Windows/WPF): встроенный монитор серверов 1С
    /// через утилиту rac. Слева — справочник «Сервера управления» (issue #3): список
    /// серверов (только Описание) с кнопками «Добавить/Изменить/Удалить»; при активации
    /// строки выполняется подключение к кластеру. Справа — выбор кластера, вкладки
    /// «Рабочие процессы / Сеансы / Соединения / Блокировки / Регламентные задания /
    /// Информация о кластере» и статус-строка. Вся логика — в чистой ViewModel
    /// <see cref="ServerMonitorViewModel"/>. Адрес/порт/логин/пароль хранятся в
    /// справочнике (server_list.json) и на форме не показываются.
    /// </summary>
    public partial class ServerMonitorWindow : Window
    {
        private readonly ServerMonitorViewModel _vm;

        /// <summary>
        /// Открытие «Импорта из кластера 1С» (issue #27): делегат MainViewModel —
        /// окно монитора к репозиторию напрямую не обращается.
        /// </summary>
        private readonly Action<ManagementServer?, Guid?>? _openClusterImport;

        /// <summary>
        /// Открытие «Миграции между кластерами 1С» (issue #41): делегат MainViewModel —
        /// окно монитора к репозиторию напрямую не обращается.
        /// </summary>
        private readonly Action<ManagementServer?, Guid?>? _openClusterMigration;

        /// <summary>
        /// Настройки окна «Серверы 1С» (issue #75): сюда пишутся сохранённые ширины
        /// колонок вкладок при закрытии окна. Загружаются один раз в конструкторе.
        /// </summary>
        private AppSettings _windowSettings = new();

        /// <summary>
        /// Текущие фактические ширины колонок по вкладкам (issue #75): ключ — вкладка
        /// (<c>Sessions</c>/<c>Connections</c>/<c>Locks</c>/<c>Processes</c>). Обновляется
        /// при изменении размеров заголовков колонок и сохраняется в настройки при закрытии.
        /// </summary>
        private readonly Dictionary<string, double[]> _columnWidths = new();

        /// <summary>
        /// Признак «исходно звёздная колонка» по вкладкам (issue #217): снимок
        /// <c>DataGridColumn.Width.IsStar</c> из разметки, сделанный ДО применения
        /// сохранённых ширин. Нужен, чтобы звёздные колонки не сохранялись и не
        /// восстанавливались как пиксельные (пишется 0 — «не сохранять»), а их пиксельный
        /// базис брался из минимума (звёздного заполнения нет, цикл 1.0.2.25).
        /// </summary>
        private readonly Dictionary<string, bool[]> _columnStarSpec = new();

        /// <summary>
        /// Пиксельные БАЗИСЫ колонок по вкладкам (issue #217, цикл 1.0.2.25): фактическая
        /// ширина колонки = базис (не меньше MinWidth), звёздного заполнения нет. Обычное
        /// перетаскивание меняет базис левой колонки, правые базисы неизменны (колонки
        /// «едут как блок»); Ctrl-перетаскивание — два смежных базиса. Пиксельную ширину из
        /// базиса формирует <see cref="ServerMonitorColumnWidthsStore.ComputeLayout"/>.
        /// </summary>
        private readonly Dictionary<string, double[]> _columnBases = new();

        /// <summary>
        /// Защита от рекурсии при применении компоновки колонок (issue #217.5): установка
        /// <c>Width</c> колонок из обработчика <c>SizeChanged</c> грида не должна повторно
        /// запускать пересчёт компоновки.
        /// </summary>
        private bool _applyingColumnLayout;

        /// <summary>
        /// Элемент, находившийся в фокусе до начала перетаскивания границы (issue #217.5,
        /// репорт [15] RafaIS: «фокус сбрасывается при нажатии мышки при перетаскивании
        /// поля»). Восстанавливается после завершения перетаскивания.
        /// </summary>
        private System.Windows.IInputElement? _focusBeforeDrag;

        /// <summary>
        /// Заголовки, к которым уже привязано отслеживание ширины (issue #75): заголовки
        /// пересоздаются при переключении вкладок, повторные подписки на один экземпляр не нужны.
        /// </summary>
        private readonly HashSet<System.Windows.Controls.Primitives.DataGridColumnHeader> _trackedColumnHeaders = new();

        /// <summary>
        /// Гриды, на которых уже установлен ОБЩИЙ перехват перетаскивания границ колонок
        /// (issue #75, 1.0.1.4): перехват висит на гриде (PreviewMouseLeftButtonDown), а не на
        /// заголовках — заголовки пересоздаются при переключении вкладок, и их перехват через
        /// генератор контейнеров в прежних версиях не срабатывал у пользователя (комментарий
        /// 7OH: «вообще ничего не меняется»), грид же стабилен на весь срок жизни окна.
        /// </summary>
        private readonly HashSet<DataGrid> _dragInterceptedGrids = new();

        /// <summary>
        /// Презентеры заголовков, на которые уже установлен «второй пояс» перехвата
        /// (issue #75, 1.0.1.5): тот же обработчик, что и на гриде, но ближе к заголовкам —
        /// страхует случай, когда клик приходит по штатной ручке (Thumb) и грид-уровневый
        /// Preview успевает «потенциально» обработать его раньше внутреннего Thumb.
        /// Презентер стабилен на вкладке, заголовки внутри него пересоздаются — подписка
        /// дедуплицируется набором.
        /// </summary>
        private readonly HashSet<System.Windows.Controls.Primitives.DataGridColumnHeadersPresenter> _dragInterceptedPresenters = new();

        /// <summary>
        /// Диагностика перетаскивания колонок (issue #75, этап диагностики): первая попытка
        /// drag на грид логируется под гейтом CM_RAC + CM_ON (выключен по умолчанию), чтобы
        /// в поле можно было проверить, что перетаскивание вообще стартует, и итоговые
        /// ширины после <see cref="FinishColumnDrag"/>. Более одного INFO-сообщения о старте
        /// на окно не пишется — «не спамить».
        /// </summary>
        private bool _columnDragDiagLogged;

        /// <summary>Состояние перетаскивания границы колонки (issue #75; 1.0.0.96+).</summary>
        private DataGrid? _resizingGrid;
        /// <summary>
        /// Заголовок, границу которого перетаскивают (issue #75, 1.0.1.4): нужен для пересчёта
        /// координат мыши в локальную систему заголовка во время захвата гридом.
        /// </summary>
        private System.Windows.Controls.Primitives.DataGridColumnHeader? _resizingHeader;
        private int _resizingColumnIndex = -1;
        private bool _resizingWithCtrl;
        /// <summary>
        /// Пиксельные базисы колонок на момент старта перетаскивания (issue #217):
        /// обычное перетаскивание меняет только базис ЛЕВОЙ колонки, Ctrl — два смежных;
        /// результат применяется ПИКСЕЛЬНОЙ компоновкой <see cref="ApplyColumnLayout"/>.
        /// </summary>
        private double[] _resizeStartBases = Array.Empty<double>();
        /// <summary>
        /// Ключ вкладки текущего перетаскивания (issue #217.5): нужен, чтобы обновлять
        /// пиксельные базисы вкладки при движении границы.
        /// </summary>
        private string _resizingTabKey = string.Empty;
        private double _resizeTotalDelta;
        /// <summary>Начальная горизонтальная позиция мыши в заголовке (перетаскивание, issue #75).</summary>
        private double _resizeStartX;
        /// <summary>Идёт ли собственный цикл перетаскивания (захват мыши гридом, issue #75).</summary>
        private bool _resizingActive;
        /// <summary>
        /// Ширина «зоны границы» заголовка колонки, px (issue #75): перетаскивание
        /// начинается, когда курсор в правой зоне ширины Thumb
        /// PART_RightHeaderGripper (7 px) + запас — клик в эту зону перехватывается
        /// ДО внутреннего обработчика DataGridColumnHeader. Расширена с 16 до 24 px:
        /// пользователи целятся в границу и по краю заголовка, узкая зона (16 px)
        /// пропускала часть кликов в штатный resize/reorder DataGrid (комментарий 7OH
        /// «Нет — не работает. Всё по-старому», issue #75).
        /// </summary>
        private const double HeaderResizeHotZone = 24.0;

        /// <summary>Фоновое обновление кэша статусов служб (5 с; issue #3, часть 2).</summary>
        private System.Threading.Timer? _servicesStatusTimer;

        private static readonly TimeSpan ServicesStatusRefreshInterval = TimeSpan.FromSeconds(5);

        /// <param name="openClusterImport">
        /// Открытие окна импорта с сервером и выбранным кластером, текущими на момент
        /// нажатия «Импорт» (issue #27; кластер — issue #25); null — кнопка «Импорт»
        /// под списком баз скрыта/не активна.
        /// </param>
        /// <param name="openClusterMigration">
        /// Открытие окна миграции с сервером и выбранным кластером, текущими на момент
        /// нажатия «Миграция» (issue #41); null — кнопка «Миграция» под списком баз
        /// скрыта/не активна.
        /// </param>
        public ServerMonitorWindow(
            Action<ManagementServer?, Guid?>? openClusterImport = null,
            Action<ManagementServer?, Guid?>? openClusterMigration = null)
        {
            InitializeComponent();
            _openClusterImport = openClusterImport;
            _openClusterMigration = openClusterMigration;

            var rac = AppServices.GetRequiredService<IRacClient>();
            var dialogs = AppServices.GetRequiredService<IDialogService>();
            var serverListStore = AppServices.GetRequiredService<IServerListStore>();
            // п.5 «Мониторинг лицензий» (1.0.0.87): установленные программные лицензии
            // (ring/licensetool) и порог «свободно меньше N» из настроек уведомлений.
            var ringLicenses = AppServices.GetRequiredService<IRingLicenseService>();
            var licenseAlerts = AppServices.GetRequiredService<LicenseManager>();
            var licenseSettings = AppServices.GetRequiredService<INotificationSettingsStore>().Load();

            // issue #69: диалог повтора удаления базы открывается из VM (после неудачного
            // rac «infobase drop») — колбэк реализует окно, чтобы VM оставалась тестируемой.
            _vm = new ServerMonitorViewModel(
                rac,
                dialogs,
                action => Application.Current?.Dispatcher.BeginInvoke(action),
                serverListStore,
                (errorText, login, password) =>
                {
                    // issue #69: диалог повтора открывается поверх активного окна
                    // приложения — сама «Серверы 1С», если она активна (обычный случай),
                    // иначе запасной вариант MainWindow (WindowOwnerResolver, issue #41).
                    var retry = new RacInfobaseDropRetryWindow(errorText, login, password)
                    {
                        Owner = WindowOwnerResolver.ActiveOrMain() ?? this
                    };
                    return retry.ShowDialog() == true
                        ? new ViewModels.DropRetryResult(
                            retry.Retry, retry.User, retry.Password,
                            retry.TerminateSessions, retry.BlockScheduledJobs)
                        : ViewModels.DropRetryResult.Cancel;
                },
                ringLicenses,
                licenseAlerts,
                licenseSettings.LicenseFreeThreshold,
                licenseSettings.LicenseAlertRepeatHours,
                dropProgress: () =>
                {
                    // issue #205: модальное блокирующее окно прогресса удаления базы —
                    // интерфейс окна монитора блокируется (IsEnabled=false) на время
                    // операции; окно закрывается и снимает блокировку по завершении.
                    var progress = new InfobaseDropProgressWindow(this);
                    progress.Show();
                    IsEnabled = false;
                    return progress;
                });

            DataContext = _vm;
            Title = LocalizationManager.T("ServerMonitor.Title");
            // Кнопка «Закрыть» на панели подключения убрана (issue #324) — есть кнопка ✕
            // в заголовке окна. Esc сохранён: раньше его давала IsCancel у панельной
            // кнопки, теперь обрабатываем вручную (фокус может быть в текстовом поле).
            PreviewKeyDown += OnWindowPreviewKeyDown;
            // issue #3: таблицы сеансов/соединений/блокировок биндятся на ОТФИЛЬТРОВАННЫЕ
            // коллекции — выбор базы фильтрует их на клиенте без перезагрузки кластера.
            // Список баз и заголовки вкладок привязаны в XAML (Infobases, *TabText).
            SessionsGrid.ItemsSource = _vm.FilteredSessions;
            ConnectionsGrid.ItemsSource = _vm.FilteredConnections;
            LocksGrid.ItemsSource = _vm.FilteredLocks;
            ProcessesGrid.ItemsSource = _vm.Processes;
            // п.5 «Мониторинг лицензий» (1.0.0.87): вкладка «Лицензии».
            LicensedSessionsGrid.ItemsSource = _vm.LicensedSessions;
            InstalledLicensesGrid.ItemsSource = _vm.InstalledLicenses;

            // Состояние окна запоминается (issue #3, комментарий 7OH): максимизировано или нет.
            // Ширины колонок вкладок (issue #75): применяем сохранённые (если есть), «минимальные»
            // ширины по содержимому заголовка заложены в XAML (MinWidth), отслеживаем изменение
            // фактических ширин через заголовки колонок и сохраняем при закрытии окна.
            try
            {
                var repository = AppServices.GetRequiredService<IInfobaseRepository>();
                var settings = repository.LoadSettings();
                _windowSettings = settings;
                if (settings.ServerMonitorMaximized)
                    WindowState = WindowState.Maximized;
                // issue #217 (217.B): восстанавливаем размер окна (позиция не сохраняется —
                // политика приложения) и настройки автообновления (переключатель + интервал).
                var savedWidth = WindowSizeStore.ApplyMin(settings.ServerMonitorWindowWidth, MinWidth);
                if (savedWidth > 0)
                    Width = savedWidth;
                var savedHeight = WindowSizeStore.ApplyMin(settings.ServerMonitorWindowHeight, MinHeight);
                if (savedHeight > 0)
                    Height = savedHeight;
                _vm.IsAutoRefreshEnabled = settings.ServerMonitorAutoRefreshEnabled;
                _vm.AutoRefreshIntervalSeconds = ServerMonitorViewModel.SnapAutoRefreshIntervalSeconds(
                    settings.ServerMonitorAutoRefreshIntervalSeconds);
                ApplySavedColumnWidths();
                AttachColumnWidthTracking();
            }
            catch
            {
                // Запоминание состояния — вспомогательная возможность, сбой не важен.
            }

            // Таймер автообновления останавливается при закрытии окна (без утечки);
            // состояние «максимизировано», размер окна, настройки автообновления и ширины
            // колонок сохраняются в настройки.
            Closed += (_, _) =>
            {
                // Фоновый таймер статусов служб останавливается при закрытии окна (без утечки).
                _servicesStatusTimer?.Dispose();
                _servicesStatusTimer = null;
                // issue #217 (217.B): настройки автообновления снимаются ДО _vm.Dispose() —
                // после Dispose значения VM недоступны.
                var autoRefreshEnabled = _vm.IsAutoRefreshEnabled;
                var autoRefreshInterval = _vm.AutoRefreshIntervalSeconds;
                _vm.Dispose();
                try
                {
                    // issue #75: фиксируем фактические ширины всех вкладок и сохраняем
                    // их в настройки — сохранение переживает закрытие программы.
                    CaptureAllColumnWidths();
                    _windowSettings.ServerMonitorMaximized = WindowState == WindowState.Maximized;
                    // issue #217 (217.B): размер окна (позиция не сохраняется) и настройки
                    // автообновления переживают закрытие программы.
                    WindowSizeStore.SaveSize(_windowSettings, WindowSizeStore.StoredWindowKind.ServerMonitor,
                        Width, Height);
                    _windowSettings.ServerMonitorAutoRefreshEnabled = autoRefreshEnabled;
                    _windowSettings.ServerMonitorAutoRefreshIntervalSeconds = autoRefreshInterval;
                    foreach (var (tabKey, widths) in _columnWidths)
                        ServerMonitorColumnWidthsStore.Save(_windowSettings, tabKey, widths);
                    AppServices.GetRequiredService<IInfobaseRepository>().SaveSettings(_windowSettings);
                }
                catch
                {
                    // Запоминание состояния — вспомогательная возможность, сбой не важен.
                }
            };
        }

        /// <summary>
        /// Двойной клик по строке справочника «Сервера управления» (issue #3): подключение
        /// к кластеру сервера (адрес/порт/логин/пароль из записи). Простое выделение строки
        /// подключение НЕ запускает — строку можно спокойно выделять для правки.
        /// </summary>
        private async void OnServersList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // v100120: async void — исключение не должно уходить в глобальный обработчик
            // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
            try
            {
                if (ServersList.SelectedItem is ManagementServer server)
                    await _vm.ConnectToServerAsync(server);
            }
            catch (Exception ex)
            {
                try { AppServices.TryGetService<Services.IAppLogger>()?.Error("Ошибка подключения к серверу по двойному клику", ex); } catch { /* лог не роняет обработчик */ }
            }
        }

        /// <summary>
        /// «Подключиться» (issue #3): подключение к кластеру выбранного сервера
        /// справочника (если строка выделена); без выделения — по текущим полям.
        /// </summary>
        private void OnConnect_Click(object sender, RoutedEventArgs e) =>
            _vm.ConnectCommand.Execute(null);

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void OnRefresh_Click(object sender, RoutedEventArgs e) => _vm.Refresh();

        private void OnTerminateSession_Click(object sender, RoutedEventArgs e) =>
            _vm.TerminateSessionCommand.Execute(null);

        private void OnDisconnectConnection_Click(object sender, RoutedEventArgs e) =>
            _vm.DisconnectConnectionCommand.Execute(null);

        /// <summary>
        /// Мультивыделение на вкладке «Сеансы» (issue #72): при изменении выбора DataGrid
        /// (простой клик, Ctrl — инверсия, Shift — диапазон) весь набор строк
        /// синхронизируется в ViewModel — кнопка «Завершить сеансы» действует на все.
        /// </summary>
        private void OnSessionsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            _vm.SelectedSessions = SessionsGrid.SelectedItems.Cast<RacSessionRow>().ToList();

        /// <summary>
        /// Мультивыделение на вкладке «Соединения» (issue #72): набор выбранных строк
        /// синхронизируется в ViewModel для кнопки «Разорвать соединения».
        /// </summary>
        private void OnConnectionsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            _vm.SelectedConnections = ConnectionsGrid.SelectedItems.Cast<RacConnectionRow>().ToList();

        /// <summary>
        /// «Сбросить» фильтр по базе (issue #3): клиентская операция — показываются
        /// сеансы/соединения/блокировки всех баз кластера, без rac-вызовов.
        /// </summary>
        private void OnClearInfobaseFilter_Click(object sender, RoutedEventArgs e) =>
            _vm.ClearInfobaseFilter();

        /// <summary>
        /// Сортировка колонок DataGrid (issue #3): явно управляем индикаторами — стрелка
        /// показывается у активной колонки, у остальных сбрасывается. Саму сортировку
        /// выполняет DataGrid (e.Handled = false), направление он переключает сам.
        /// </summary>
        /// <summary>Список баз по алфавиту (issue #3, кнопка «А↓»).</summary>
        private void OnSortInfobasesAsc_Click(object sender, RoutedEventArgs e) => _vm.SortInfobases(false);

        /// <summary>Список баз в обратном порядке (issue #3, кнопка «Я↓»).</summary>
        private void OnSortInfobasesDesc_Click(object sender, RoutedEventArgs e) => _vm.SortInfobases(true);

        private void OnGridSorting(object sender, DataGridSortingEventArgs e)
        {
            var grid = (DataGrid)sender;
            foreach (var column in grid.Columns)
            {
                if (column != e.Column)
                    column.SortDirection = null;
            }
            e.Handled = false;
        }

        // ===================== Кликабельные ячейки лицензий (issue #83, v1.0.1.27) =====================

        /// <summary>
        /// Клик по «Серийный номер» в таблице установленных лицензий: открывает окно
        /// с читабельной информацией из файла лицензии (без начального ключа).
        /// </summary>
        private void OnLicenseSerial_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: ProgramLicense license })
                ShowLicenseDetails(license);
            e.Handled = true;
        }

        /// <summary>
        /// Клик по «Модуль»: открывает папку с файлом лицензии (explorer /select на
        /// Windows, xdg-open на Linux — общий <see cref="Services.LicenseFolderOpener"/>);
        /// при отсутствии файла — тихое сообщение в статус вкладки, не диалогом.
        /// </summary>
        private void OnLicenseModule_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: ProgramLicense license })
            {
                if (!Services.LicenseFolderOpener.TryOpenFolderWithFile(license.FilePath))
                    _vm.ShowTransientLicenseStatus(string.Format(
                        LocalizationManager.T("ServerMonitor.Licenses.FileNotFound"), license.FilePath));
            }
            e.Handled = true;
        }

        /// <summary>Окно деталей лицензии (владелец — окно монитора).</summary>
        private void ShowLicenseDetails(ProgramLicense license)
        {
            var details = new LicenseDetailsWindow(license) { Owner = this };
            details.ShowDialog();
        }

        // ===================== Ширины колонок вкладок (issue #75) =====================
        // Колонки вкладок «Сеансы/Соединения/Блокировки/Рабочие процессы» по умолчанию
        // имеют размер, достаточный для заголовка и стрелки сортировки (MinWidth задан
        // в XAML по расчёту ServerMonitorColumnWidthsStore, «звёздные» колонки не сжимают
        // заголовок). Фактические ширины отслеживаются через заголовки гридов и сохраняются
        // в настройки приложения при закрытии окна — восстановление переживает закрытие
        // программы.

        /// <summary>
        /// Применяет сохранённые ширины колонок всех вкладок (issue #75): для каждой
        /// колонки берётся сохранённая ширина, если она записана и валидна; значение
        /// ограничивается снизу MinWidth колонки (заголовок + стрелка). При отсутствии
        /// записи колонка остаётся с шириной из XAML (дефолтной, уже ≥ MinWidth).
        /// </summary>
        private void ApplySavedColumnWidths()
        {
            ApplySavedWidths(SessionsGrid, ServerMonitorColumnWidthsStore.SessionsKey);
            ApplySavedWidths(ConnectionsGrid, ServerMonitorColumnWidthsStore.ConnectionsKey);
            ApplySavedWidths(LocksGrid, ServerMonitorColumnWidthsStore.LocksKey);
            ApplySavedWidths(ProcessesGrid, ServerMonitorColumnWidthsStore.ProcessesKey);
            // issue #217 (follow-up после 1.0.2.26): обе таблицы вкладки «Лицензии»
            // подключены к тому же единому механизму колонок, что и остальные вкладки.
            ApplySavedWidths(LicensedSessionsGrid, ServerMonitorColumnWidthsStore.LicensedSessionsKey);
            ApplySavedWidths(InstalledLicensesGrid, ServerMonitorColumnWidthsStore.InstalledLicensesKey);
        }

        private void ApplySavedWidths(DataGrid grid, string tabKey)
        {
            // issue #217: фиксируем «исходно звёздные» колонки по разметке ДО применения
            // сохранённых ширин (позже признак был бы потерян). Признак используется при
            // сохранении/восстановлении/миграции, чтобы звёздные колонки не сохранялись и
            // не восстанавливались как пиксели.
            var starSpec = grid.Columns.Select(c => c.Width.IsStar).ToArray();
            _columnStarSpec[tabKey] = starSpec;

            var widths = ServerMonitorColumnWidthsStore.TryLoad(_windowSettings, tabKey);
            if (widths is not null)
            {
                // issue #217.4 (A4): одноразовая миграция загрязнённого состояния — обнуляем
                // ранее записанные пиксельные ширины XAML-звёздных колонок (порча до 1.0.2.22).
                ServerMonitorColumnWidthsStore.MigrateSavedStarColumns(widths, starSpec);
            }

            var minWidths = grid.Columns
                .Select(c => c.MinWidth > 0 ? c.MinWidth : ServerMonitorColumnWidthsStore.AbsoluteMinWidth)
                .ToArray();
            // Пиксельные дефолты разметки (звёздные веса дефолтом не являются — им базис
            // задаёт минимум; звёздного заполнения нет, issue #217).
            var defaults = grid.Columns.Select(c => c.Width.IsStar ? 0.0 : c.Width.Value).ToArray();
            // Фактические ширины для сохранения: звёздные — 0 («не сохранять»), пиксельные — значение.
            _columnWidths[tabKey] = ServerMonitorColumnWidthsStore.ResolveLoadWidths(widths, starSpec, minWidths);
            // Пиксельные БАЗИСЫ вкладки: пиксельные колонки — сохранённая/дефолтная ширина,
            // звёздные — минимум. Компоновка применяется СРАЗУ (без растяжения): таблица
            // занимает сумму базисов; при нехватке ширины справа — пустое поле, при
            // переполнении — горизонтальная прокрутка.
            _columnBases[tabKey] = ServerMonitorColumnWidthsStore.ResolveBases(widths, starSpec, defaults, minWidths);
            ApplyColumnLayout(grid, tabKey);
        }

        /// <summary>
        /// Гарантирует наличие пиксельных БАЗИСОВ вкладки (issue #217, цикл 1.0.2.25), если
        /// они ещё не заданы при загрузке: пиксельные колонки — сохранённая/дефолтная
        /// ширина, звёздные — минимум (<see cref="ServerMonitorColumnWidthsStore.ResolveBases"/>).
        /// Используется как страховка на старте перетаскивания; штатно базисы создаются в
        /// <see cref="ApplySavedWidths"/>.
        /// </summary>
        private void EnsureBases(DataGrid grid, string tabKey)
        {
            if (_columnBases.TryGetValue(tabKey, out var existing) && existing.Length == grid.Columns.Count)
                return;
            var starSpec = _columnStarSpec.TryGetValue(tabKey, out var spec) && spec.Length == grid.Columns.Count
                ? spec
                : grid.Columns.Select(c => c.Width.IsStar).ToArray();
            var minWidths = grid.Columns
                .Select(c => c.MinWidth > 0 ? c.MinWidth : ServerMonitorColumnWidthsStore.AbsoluteMinWidth)
                .ToArray();
            var defaults = grid.Columns.Select(c => c.Width.IsStar ? 0.0 : c.Width.Value).ToArray();
            _columnBases[tabKey] = ServerMonitorColumnWidthsStore.ResolveBases(
                ServerMonitorColumnWidthsStore.TryLoad(_windowSettings, tabKey), starSpec, defaults, minWidths);
        }

        /// <summary>
        /// Применяет ПИКСЕЛЬНУЮ компоновку колонок (issue #217, цикл 1.0.2.25): каждая
        /// колонка получает пиксельную ширину = базис, но не меньше MinWidth (issue #75).
        /// Звёздного заполнения нет — колонки НЕ растягиваются: при Σ width < вьюпорта
        /// справа остаётся пустое поле, при Σ width > вьюпорта — горизонтальная прокрутка.
        /// Драг границы меняет только участвующие базисы, поэтому остальные колонки
        /// сохраняют ширину и сдвигаются как блок.
        /// </summary>
        private void ApplyColumnLayout(DataGrid grid, string tabKey)
        {
            if (_applyingColumnLayout)
                return;
            if (!_columnBases.TryGetValue(tabKey, out var bases) || bases.Length != grid.Columns.Count)
                return;
            var minWidths = grid.Columns
                .Select(c => c.MinWidth > 0 ? c.MinWidth : ServerMonitorColumnWidthsStore.AbsoluteMinWidth)
                .ToArray();
            var layout = ServerMonitorColumnWidthsStore.ComputeLayout(bases, minWidths);
            _applyingColumnLayout = true;
            try
            {
                for (var i = 0; i < grid.Columns.Count && i < layout.Length; i++)
                    grid.Columns[i].Width = new DataGridLength(layout[i]);
            }
            finally
            {
                _applyingColumnLayout = false;
            }
            // issue #217: синхронизируем горизонтальный Extent пустой таблицы с суммой ширин колонок.
            SyncEmptyGridScrollExtent(grid);
        }

        /// <summary>
        /// Вычисляет суммарную ширину видимых колонок <see cref="DataGrid"/> (issue #217):
        /// для пиксельных колонок берётся заданная ширина (актуальна сразу в момент drag
        /// без задержки на следующий проход компоновки), иначе <c>ActualWidth</c> /
        /// <c>Width.DisplayValue</c> / <c>MinWidth</c>.
        /// </summary>
        internal static double ComputeGridColumnsTotalWidth(DataGrid grid)
        {
            if (grid is null || grid.Columns.Count == 0)
                return 0.0;
            var widths = new double[grid.Columns.Count];
            for (var i = 0; i < grid.Columns.Count; i++)
            {
                var col = grid.Columns[i];
                if (col.Visibility != Visibility.Visible)
                    continue;
                var w = col.Width.IsAbsolute && ServerMonitorColumnWidthsStore.IsValid(col.Width.Value)
                    ? Math.Max(col.Width.Value, col.MinWidth > 0 ? col.MinWidth : 0.0)
                    : col.ActualWidth;
                if (!ServerMonitorColumnWidthsStore.IsValid(w))
                    w = col.Width.DisplayValue;
                if (!ServerMonitorColumnWidthsStore.IsValid(w))
                    w = col.MinWidth;
                widths[i] = w;
            }
            return ServerMonitorColumnWidthsStore.ComputeTotalColumnsWidth(widths);
        }

        /// <summary>
        /// Синхронизирует <c>ItemsPresenter.MinWidth</c> внутри <c>DG_ScrollViewer</c>
        /// с суммой ширин видимых колонок (issue #217): у стандартного WPF <c>DataGrid</c>
        /// при <c>Items.Count == 0</c> ширина <c>ItemsPresenter</c> равна 0, поэтому
        /// <c>DG_ScrollViewer</c> считает <c>ScrollableWidth == 0</c> и скрывает
        /// горизонтальный скроллбар, даже если колонки выходят за правый край.
        /// Обновление <c>MinWidth</c> до актуальной суммы ширин колонок гарантирует
        /// появление скроллбара при переполнении и его исчезновение при сужении колонок
        /// независимо от числа строк.
        /// </summary>
        internal static void SyncEmptyGridScrollExtent(DataGrid grid)
        {
            if (grid is null)
                return;
            var scrollViewer = FindVisualChild<ScrollViewer>(grid);
            if (scrollViewer is null)
                return;
            var itemsPresenter = FindVisualChild<ItemsPresenter>(scrollViewer);
            if (itemsPresenter is null)
                return;
            var targetWidth = ComputeGridColumnsTotalWidth(grid);
            var isEmpty = grid.Items.Count == 0;
            // Issue #217: при пустом DataGrid (Items.Count == 0) стандартный DataGridRowsPresenter
            // возвращает DesiredSize=(0,0) и ExtentWidth=0, из-за чего DG_ScrollViewer скрывает
            // горизонтальный скроллбар. Переводим ScrollViewer.CanContentScroll в false на самом
            // DataGrid И задаём MinWidth непосредственно на DataGridRowsPresenter (а не только на
            // ItemsPresenter), чтобы ScrollContentPresenter гарантированно видел полную ширину
            // колонок и показывал рабочий горизонтальный скроллбар даже без строк.
            var changed = false;
            var desiredCanContentScroll = !isEmpty;
            if (ScrollViewer.GetCanContentScroll(grid) != desiredCanContentScroll)
            {
                ScrollViewer.SetCanContentScroll(grid, desiredCanContentScroll);
                changed = true;
            }
            if (scrollViewer.CanContentScroll != desiredCanContentScroll)
            {
                scrollViewer.CanContentScroll = desiredCanContentScroll;
                changed = true;
            }
            if (!double.IsNaN(itemsPresenter.Width))
            {
                itemsPresenter.Width = double.NaN;
                changed = true;
            }
            if (Math.Abs(itemsPresenter.MinWidth - targetWidth) > 0.5)
            {
                itemsPresenter.MinWidth = targetWidth;
                changed = true;
            }
            var targetMinHeight = isEmpty ? 1.0 : 0.0;
            if (Math.Abs(itemsPresenter.MinHeight - targetMinHeight) > 0.1)
            {
                itemsPresenter.MinHeight = targetMinHeight;
                changed = true;
            }
            var rowsPresenter = FindVisualChild<System.Windows.Controls.Primitives.DataGridRowsPresenter>(scrollViewer);
            if (rowsPresenter is not null)
            {
                var targetRowsMinW = isEmpty ? targetWidth : 0.0;
                if (Math.Abs(rowsPresenter.MinWidth - targetRowsMinW) > 0.5)
                {
                    rowsPresenter.MinWidth = targetRowsMinW;
                    changed = true;
                }
                if (Math.Abs(rowsPresenter.MinHeight - targetMinHeight) > 0.1)
                {
                    rowsPresenter.MinHeight = targetMinHeight;
                    changed = true;
                }
                if (changed)
                    rowsPresenter.InvalidateMeasure();
            }
            if (changed)
            {
                itemsPresenter.InvalidateMeasure();
                scrollViewer.InvalidateMeasure();
            }
        }

        /// <summary>
        /// Отслеживает изменение ширины колонок гридов (issue #75): на каждый загруженный
        /// (видимый) заголовок колонки вешается SizeChanged — при перетаскивании границы
        /// фиксируются фактические ширины вкладки. Заголовки пересоздаются при переключении
        /// вкладок, поэтому подписка ставится на каждый Loaded грида.
        /// </summary>
        private void AttachColumnWidthTracking()
        {
            AttachColumnWidthTracking(SessionsGrid, ServerMonitorColumnWidthsStore.SessionsKey);
            AttachColumnWidthTracking(ConnectionsGrid, ServerMonitorColumnWidthsStore.ConnectionsKey);
            AttachColumnWidthTracking(LocksGrid, ServerMonitorColumnWidthsStore.LocksKey);
            AttachColumnWidthTracking(ProcessesGrid, ServerMonitorColumnWidthsStore.ProcessesKey);
            // issue #217 (follow-up после 1.0.2.26): обе таблицы вкладки «Лицензии»
            // подключены к тому же единому перехвату перетаскивания и отслеживанию ширин.
            AttachColumnWidthTracking(LicensedSessionsGrid, ServerMonitorColumnWidthsStore.LicensedSessionsKey);
            AttachColumnWidthTracking(InstalledLicensesGrid, ServerMonitorColumnWidthsStore.InstalledLicensesKey);
        }

        private void AttachColumnWidthTracking(DataGrid grid, string tabKey)
        {
            // issue #75 (1.0.1.4): общий перехват перетаскивания границ колонок вешается
            // на ГРИД сразу (грид существует и стабилен с момента создания окна), тогда
            // как сами заголовки материализуются позже и пересоздаются при переключении
            // вкладок — прежний перехват на заголовках через генератор контейнеров
            // в реальном приложении не срабатывал (см. AttachGridColumnDrag).
            AttachGridColumnDrag(grid, tabKey);
            if (grid.Items is System.Collections.Specialized.INotifyCollectionChanged ncc)
            {
                ncc.CollectionChanged += (_, _) =>
                    Dispatcher.BeginInvoke(new Action(() => SyncEmptyGridScrollExtent(grid)));
            }
            // issue #217: при изменении размера таблицы синхронизируем только MinWidth
            // ItemsPresenter для корректного горизонтального скроллбара на пустой таблице
            // (компоновка колонок при этом НЕ пересчитывается — колонки пиксельные).
            grid.SizeChanged += (_, _) => SyncEmptyGridScrollExtent(grid);
            grid.Loaded += (_, _) =>
            {
                SyncEmptyGridScrollExtent(grid);
                // Заголовки материализуются после первичной компоновки — обрабатываем
                // по низкому приоритету диспетчера, когда визуальное дерево стабильно.
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        AttachHeaderWidthTracking(grid, tabKey);
                        SyncEmptyGridScrollExtent(grid);
                    }),
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle);

                // issue #75 (комментарий 7OH «Нет — не работает. Всё по-старому»):
                // заголовки неактивных вкладок могут материализоваться ПОЗЖЕ первого
                // Loaded (переключение вкладок, первое наполнение данными) — довешиваем
                // подписки по LayoutUpdated, пока все заголовки не будут обслужены
                // (повторные вызовы дедуплицируются HashSet-ом _trackedColumnHeaders).
                void OnGridLayoutUpdated(object? _, EventArgs __)
                {
                    AttachHeaderWidthTracking(grid, tabKey);
                    SyncEmptyGridScrollExtent(grid);
                }
                grid.LayoutUpdated -= OnGridLayoutUpdated;
                grid.LayoutUpdated += OnGridLayoutUpdated;
            };
        }

        private void AttachHeaderWidthTracking(DataGrid grid, string tabKey)
        {
            var presenter = FindVisualChild<System.Windows.Controls.Primitives.DataGridColumnHeadersPresenter>(grid);
            if (presenter is null)
                return;
            // «Второй пояс» перехвата (issue #75, 1.0.1.5): тот же обработчик клика, что
            // и на гриде, но ближе к заголовкам — страхует клики по штатной ручке Thumb,
            // когда tunnel-доставка от грида уже прошла, а внутренний обработчик заголовка
            // ещё не начал штатный ресайз. Презентер стабилен, подписка дедуплицируется.
            if (_dragInterceptedPresenters.Add(presenter))
                presenter.PreviewMouseLeftButtonDown += (_, e) => OnColumnPreviewMouseLeftButtonDown(grid, tabKey, e);
            // issue #75 (1.0.0.96; в 1.0.0.95 — InvalidCastException при открытии окна):
            // коллекция Items презентера заголовков на момент применения (ApplicationIdle)
            // может содержать НЕ только DataGridColumnHeader, но и сырые колонки
            // (DataGridColumn) — Cast<> падал с InvalidCastException. OfType<> безопасно
            // пропускает лишние элементы, и ошибка больше не возникает.
            foreach (var header in presenter.Items.OfType<System.Windows.Controls.Primitives.DataGridColumnHeader>())
                AttachHeaderTracking(grid, tabKey, header);
            // Контейнеры заголовков могут достраиваться/пересоздаваться позже (переключение
            // вкладок, повторная генерация) — «доснимаем» их по статусу генератора.
            presenter.ItemContainerGenerator.StatusChanged += (_, _) =>
            {
                for (var i = 0; i < presenter.Items.Count; i++)
                {
                    if (presenter.ItemContainerGenerator.ContainerFromIndex(i)
                        is System.Windows.Controls.Primitives.DataGridColumnHeader header)
                        AttachHeaderTracking(grid, tabKey, header);
                }
            };
        }

        /// <summary>
        /// Общий перехват перетаскивания границ колонок НА УРОВНЕ ГРИДА (issue #75, 1.0.1.4):
        /// обычное перетаскивание двигает ВСЕ колонки справа как блок (их ширины не меняются,
        /// при переполнении области появляется горизонтальная прокрутка), с зажатым Ctrl
        /// меняется ширина только двух смежных колонок.
        /// <para>
        /// Почему на гриде, а не на заголовках. Штатный ресайз колонок WPF-DataGrid обрабатывает
        /// сам DataGridColumnHeader: при перетаскивании границы «звёздные» колонки справа
        /// перераспределяют ширину на себя и ужимаются до минимума — ровно то, что видел
        /// пользователь в прежних версиях (комментарий 7OH от 2026-10-29: «вообще ничего не
        /// меняется… ужимает 2 справа до определённого предела и всё», «вместо изменения
        /// размера двух соседних»). Прежние фиксы вешали перехват на сами заголовки
        /// (<c>PART_RightHeaderGripper</c> через FindName шаблона в 1.0.0.96, затем
        /// <c>PreviewMouseLeftButtonDown</c> заголовка в 1.0.1.1/1.0.1.3) — в реальном
        /// приложении он не срабатывал: заголовки материализуются и пересоздаются при
        /// переключении вкладок, и перехват через генератор контейнеров либо не успевал
        /// навеситься, либо внутренний обработчик заголовка срабатывал раньше.
        /// </para>
        /// <para>
        /// Здесь перехват висит на самом гриде: <c>PreviewMouseLeftButtonDown</c> грида
        /// срабатывает ДО любого обработчика заголовка (tunnel-фаза идёт от корня вниз),
        /// не зависит от материализации заголовков, а <c>e.Handled</c> останавливает доставку
        /// события штатному ресайзу DataGrid. Заголовок под курсором находится в момент клика
        /// подъёмом от источника события, зона границы — те же 24 px (<see cref="HeaderResizeHotZone"/>).
        /// Мышь на время перетаскивания захватывается гридом (<c>CaptureMouse</c>), движение
        /// применяет единую семантику «как в 1С» из <see cref="ServerMonitorColumnWidthsStore"/>.
        /// </para>
        /// </summary>
        private void AttachGridColumnDrag(DataGrid grid, string tabKey)
        {
            if (!_dragInterceptedGrids.Add(grid))
                return;
            grid.PreviewMouseLeftButtonDown += (_, e) => OnColumnPreviewMouseLeftButtonDown(grid, tabKey, e);
            grid.MouseMove += (_, e) =>
            {
                if (_resizingGrid != grid || !_resizingActive || _resizingHeader is null)
                    return;
                // Гасим штатный ресайз DataGrid (issue #75, 1.0.1.5): если движение идёт по
                // штатной ручке (Thumb PART_RightHeaderGripper), её внутренний обработчик
                // не должен после нашего захвата перехватывать событие и перезаписывать
                // ширины. Координаты берём от грида (заголовок во время драга может быть
                // пересоздан/сдвинут — грид стабилен).
                if (e.OriginalSource is DependencyObject d &&
                    FindAncestor<System.Windows.Controls.Primitives.Thumb>(d) is not null)
                {
                    e.Handled = true;
                }
                UpdateColumnDrag(grid, e.GetPosition(grid).X);
            };
            grid.MouseLeftButtonUp += (_, _) =>
            {
                if (_resizingGrid == grid && _resizingActive)
                {
                    FinishColumnDrag(grid, tabKey);
                    // Освобождаем захват после завершения перетаскивания (LostMouseCapture
                    // при этом вызовет FinishColumnDrag повторно — защищено сбросом состояния).
                    grid.ReleaseMouseCapture();
                }
            };
            grid.LostMouseCapture += (_, _) =>
            {
                if (_resizingGrid == grid && _resizingActive)
                    FinishColumnDrag(grid, tabKey);
            };
        }

        /// <summary>
        /// Обработчик клика по заголовку колонки (issue #75, 1.0.1.5): определяет границу
        /// и запускает перетаскивание «как в 1С». Используется И гридом
        /// (<see cref="AttachGridColumnDrag"/>), И презентером заголовков («второй пояс»,
        /// <see cref="AttachHeaderWidthTracking"/>) — дедупликация подписок наборами.
        /// <para>
        /// issue #75 (репорт 7OH от 2026-10-30): граница определяется ПО КООРДИНАТЕ X клика
        /// относительно грида — чистой функцией
        /// <see cref="ServerMonitorColumnWidthsStore.ResolveDragBoundary"/> (ближайшая
        /// граница колонок в допуске ±<see cref="HeaderResizeHotZone"/>/2): клик по выступу
        /// ручки/левой кромке заголовка B — это граница A|B (index=A), а не B|C; клик в
        /// центре заголовка драг не стартует. Thumb-ручка — гарантированный жест границы,
        /// её индекс тоже подтверждается координатой.
        /// </para>
        /// </summary>
        private void OnColumnPreviewMouseLeftButtonDown(DataGrid grid, string tabKey, MouseButtonEventArgs e)
        {
            if (_resizingActive)
                return;
            var source = e.OriginalSource as DependencyObject;
            var header = source is null
                ? null
                : FindAncestor<System.Windows.Controls.Primitives.DataGridColumnHeader>(source);
            if (header is null || header.Column is null)
                return; // клик не по заголовку (ячейка, скроллбар и т.п.) — не трогаем
            var headerIndex = grid.Columns.IndexOf(header.Column);
            if (headerIndex < 0 || headerIndex >= grid.Columns.Count)
                return;

            // issue #75 (репорт 7OH от 2026-10-30): индекс границы определяем ПО КООРДИНАТЕ
            // X клика относительно грида (ближайшая граница колонок), а не по заголовку под
            // курсором: клик по выступу ручки/левой кромке заголовка B — это граница A|B,
            // а не B|C (off-by-one). Клик в центре заголовка (не у границы) — драг не
            // стартует (сортировка/без действия).
            var startX = e.GetPosition(grid).X;
            var x = startX + GetHorizontalScrollOffset(grid);
            var widths = grid.Columns.Select(c => c.ActualWidth).ToArray();
            const double tolerance = HeaderResizeHotZone / 2.0;
            var boundaryIndex = ServerMonitorColumnWidthsStore.ResolveDragBoundary(widths, x, tolerance);

            // Диагностика (issue #75, усиленная): какая граница/колонка определена и почему —
            // под гейтом CM_RAC + CM_ON (выключен по умолчанию), первая попытка на вкладку.
            if (!_columnDragDiagLogged)
            {
                Log.Info(LogCategory.Rac,
                    $"CM_COLUMNS: клик x={Math.Round(x, 1)}, заголовок #{headerIndex} " +
                    $"(width={Math.Round(header.ActualWidth, 1)}), допуск=±{tolerance}, " +
                    $"граница={boundaryIndex} " +
                    (boundaryIndex < 0
                        ? "— клик дальше допуска от любой границы: драг не стартует."
                        : $"— ближайшая граница (правый край колонки #{boundaryIndex} = " +
                          $"{Math.Round(widths.Take(boundaryIndex + 1).Sum(), 1)}), двигается колонка #{boundaryIndex}."));
            }

            if (boundaryIndex < 0)
                return; // не у границы — не трогаем (поведение «палец» в центре заголовка)

            // Штатная ручка ресайза — гарантированный жест границы; при совпадении
            // координатной и ручечной колонок запускаем драг, при расхождении доверяем
            // координате (ручка выступает за край, курсор «двойная стрелка» у стыка).
            var isThumb = FindAncestor<System.Windows.Controls.Primitives.Thumb>(source) is not null;
            if (isThumb && boundaryIndex != headerIndex && boundaryIndex != headerIndex - 1)
            {
                // Координата не подтвердилась ручкой (редкий случай пересоздания заголовков):
                // для Thumb-клика берём колонку заголовка как раньше — координата ненадёжна.
                boundaryIndex = headerIndex;
            }

            if (!_columnDragDiagLogged)
            {
                Log.Info(LogCategory.Rac,
                    $"CM_COLUMNS: старт перетаскивания границы колонки {boundaryIndex} " +
                    $"(грид {grid.Name}, источник: {(isThumb ? "Thumb" : "зона по координате")}, " +
                    $"Ctrl: {Keyboard.Modifiers.HasFlag(ModifierKeys.Control)}).");
                _columnDragDiagLogged = true;
            }

            StartColumnDrag(grid, header, boundaryIndex, startX, tabKey);
            e.Handled = true;
        }

        /// <summary>
        /// Текущее горизонтальное смещение прокрутки DataGrid (issue #217): учитывается
        /// при определении границы колонки по координате X клика, когда таблица прокручена.
        /// </summary>
        private static double GetHorizontalScrollOffset(DataGrid grid)
            => FindVisualChild<ScrollViewer>(grid)?.HorizontalOffset ?? 0.0;

        /// <summary>
        /// Привязывает к заголовку отслеживание ширины (issue #75): при изменении ширины
        /// колонки (в т.ч. нашим перетаскиванием) фиксируются фактические ширины вкладки.
        /// Заголовки пересоздаются при переключении вкладок, поэтому подписка ставится на
        /// каждый материализованный экземпляр (дедупликация — <see cref="_trackedColumnHeaders"/>).
        /// Само перетаскивание перехватывается на гриде (<see cref="AttachGridColumnDrag"/>),
        /// здесь оно не дублируется.
        /// </summary>
        private void AttachHeaderTracking(DataGrid grid, string tabKey, System.Windows.Controls.Primitives.DataGridColumnHeader header)
        {
            if (!_trackedColumnHeaders.Add(header))
                return;
            header.SizeChanged += (_, _) =>
            {
                CaptureColumnWidths(grid, tabKey);
                SyncEmptyGridScrollExtent(grid);
            };
        }

        /// <summary>
        /// Начало перетаскивания границы колонки (issue #75): фиксируем стартовые
        /// фактические ширины всех колонок (для Ctrl-режима нужна вся пара).
        /// <para>
        /// issue #217 (цикл 1.0.2.25): старт перетаскивания фиксирует ПИКСЕЛЬНЫЕ БАЗИСЫ
        /// вкладки (пиксельные — сохранённая/дефолтная ширина, звёздные — минимум) и не
        /// пересчитывает раскладку: обычное перетаскивание меняет только базис левой колонки
        /// (правые «едут как блок»), Ctrl — два смежных (сумма пары постоянна). Звёздного
        /// заполнения нет — колонки пиксельные и не растягиваются.
        /// </para>
        /// <para>
        /// Мышь захватывается ГРИДОМ (а не заголовком): грид стабилен, а заголовки
        /// пересоздаются при переключении вкладок — захват заголовка мог обрываться.
        /// Движение и отпускание обрабатываются на гриде (см. <see cref="AttachGridColumnDrag"/>).
        /// </para>
        /// </summary>
        private void StartColumnDrag(DataGrid grid, System.Windows.Controls.Primitives.DataGridColumnHeader header, int columnIndex, double startX, string tabKey)
        {
            // issue #217 (цикл 1.0.2.25): базисы вкладки (пиксельные — сохранённая/дефолтная
            // ширина, звёздные — минимум) заданы при загрузке (ApplySavedWidths); EnsureBases
            // — страховка. Обычное перетаскивание меняет только базис ЛЕВОЙ колонки — правые
            // базисы неизменны и «едут как блок» (при переполнении появляется горизонтальная
            // прокрутка); с Ctrl меняются два смежных базиса (сумма постоянна). Компоновку
            // выполняет ApplyColumnLayout (пиксельные ширины, без растяжения).
            EnsureBases(grid, tabKey);
            _resizingTabKey = tabKey;
            _resizeStartBases = (double[])_columnBases[tabKey].Clone();
            // issue #217.5 (A5): запоминаем элемент в фокусе, чтобы вернуть его после драга
            // (репорт [15] RafaIS: «фокус сбрасывается при нажатии мышки при перетаскивании»).
            _focusBeforeDrag = Keyboard.FocusedElement;
            _resizingGrid = grid;
            _resizingHeader = header;
            _resizingColumnIndex = columnIndex;
            _resizingWithCtrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            _resizeTotalDelta = 0;
            _resizeStartX = startX;
            _resizingActive = true;
            // Захват мыши гридом: MouseMove продолжает приходить, даже когда курсор
            // выходит за пределы заголовка/грида (drag границы за пределы окна не обрывается).
            // Перед захватом форсированно сбрасываем возможный захват штатного механизма
            // DataGrid (Thumb заголовка мог успеть захватить мышь) — иначе наш грид-захват
            // не вступит в силу и ширины продолжит перезаписывать штатный ресайз (issue #75).
            grid.ReleaseMouseCapture();
            grid.CaptureMouse();
            // Диагностика (issue #75, этап 0): первая попытка перетаскивания логируется под
            // гейтом CM_RAC + CM_ON (выключен по умолчанию) — проверить, что драг стартует.
            if (!_columnDragDiagLogged)
            {
                Log.Info(LogCategory.Rac,
                    $"CM_COLUMNS: старт перетаскивания границы колонки {columnIndex} (грид {grid.Name}, Ctrl: {_resizingWithCtrl}).");
                _columnDragDiagLogged = true;
            }
        }

        /// <summary>
        /// Применяет ширины колонок по правилам «как в 1С» (issue #75): обычное
        /// перетаскивание — <see cref="ServerMonitorColumnWidthsStore.ApplyDragMoveBlock"/>,
        /// с Ctrl — <see cref="ServerMonitorColumnWidthsStore.ApplyDragResizePair"/>.
        /// <para>
        /// issue #217: меняются базисы ТОЛЬКО участвующих колонок границы — остальные
        /// (в т.ч. бывшие звёздные) не трогаются и «едут как блок»; колонки пиксельные и не
        /// растягиваются, поэтому суммарная ширина таблицы стабильна (нет «размера всей
        /// таблицы»).
        /// </para>
        /// </summary>
        private void UpdateColumnDrag(DataGrid grid, double currentX)
        {
            if (!_resizingActive || _resizingGrid != grid || _resizingColumnIndex < 0)
                return;
            var i = _resizingColumnIndex;
            var columns = grid.Columns;
            if (i >= columns.Count)
                return;
            _resizeTotalDelta = currentX - _resizeStartX;
            // Минимальные ширины колонок (заголовок + стрелка сортировки, issue #75):
            // колонка не сжимается ниже минимума ни в одном режиме.
            var minWidths = columns.Select(c => c.MinWidth > 0 ? c.MinWidth : ServerMonitorColumnWidthsStore.AbsoluteMinWidth).ToArray();
            // issue #217.5: обычное перетаскивание — блочный сдвиг (меняется базис только
            // левой колонки, правые «едут как блок»); Ctrl — два смежных базиса (сумма
            // постоянна). Результат применяется пиксельной компоновкой (без растяжения).
            var newBases = _resizingWithCtrl && i + 1 < columns.Count
                ? ServerMonitorColumnWidthsStore.ApplyDragResizePair(_resizeStartBases, i, _resizeTotalDelta, minWidths)
                : ServerMonitorColumnWidthsStore.ApplyDragMoveBlock(_resizeStartBases, i, _resizeTotalDelta, minWidths);
            _columnBases[_resizingTabKey] = newBases;
            ApplyColumnLayout(grid, _resizingTabKey);
        }

        private void FinishColumnDrag(DataGrid grid, string tabKey)
        {
            if (!_resizingActive || _resizingGrid != grid)
                return;
            // Фиксируем фактические ширины вкладки — при закрытии окна они сохранятся
            // в настройки (переживают закрытие программы).
            CaptureColumnWidths(grid, tabKey);
            // Диагностика (issue #75, этап 0): итоговые фактические ширины вкладки после
            // перетаскивания — под гейтом CM_RAC + CM_ON (выключен по умолчанию).
            Log.Info(LogCategory.Rac,
                $"CM_COLUMNS: итоговые ширины вкладки {tabKey}: " +
                string.Join(", ", grid.Columns.Select(c => Math.Round(c.ActualWidth, 0))) + ".");
            _resizingGrid = null;
            _resizingHeader = null;
            _resizingColumnIndex = -1;
            _resizeStartBases = Array.Empty<double>();
            _resizeTotalDelta = 0;
            _resizingActive = false;
            _resizingTabKey = string.Empty;
            // issue #217.5 (A5): возвращаем фокус, снятый кликом по границе (репорт [15]),
            // и пересчитываем компоновку, чтобы таблица корректно растянулась/прокрутилась.
            if (_focusBeforeDrag is not null && !ReferenceEquals(Keyboard.FocusedElement, _focusBeforeDrag))
                Keyboard.Focus(_focusBeforeDrag);
            _focusBeforeDrag = null;
            ApplyColumnLayout(grid, tabKey);
        }

        /// <summary>
        /// Фиксирует фактические ширины колонок грида по ключу вкладки (issue #75).
        /// Гибкие колонки (*/Auto) записываются нулём — «не сохранять»: при восстановлении
        /// базис такой колонки берётся из минимума (звёздного заполнения нет).
        /// </summary>
        private void CaptureColumnWidths(DataGrid grid, string tabKey)
        {
            // issue #217 (A3): признак «исходно звёздная» берём из снимка разметки (не из
            // текущей ширины — после пиксельной компоновки текущая ширина звёздной колонки
            // уже пиксельная). Звёздные колонки сохраняются нулём — «не сохранять»; при
            // восстановлении их базис берётся из минимума.
            var starSpec = _columnStarSpec.TryGetValue(tabKey, out var spec) && spec.Length == grid.Columns.Count
                ? spec
                : grid.Columns.Select(c => c.Width.IsStar).ToArray();
            _columnWidths[tabKey] = ServerMonitorColumnWidthsStore.CaptureForSave(
                grid.Columns.Select(c => c.ActualWidth).ToArray(), starSpec);
        }

        /// <summary>Фиксирует фактические ширины всех таблиц вкладок перед сохранением (issue #75/#217).</summary>
        private void CaptureAllColumnWidths()
        {
            CaptureColumnWidths(SessionsGrid, ServerMonitorColumnWidthsStore.SessionsKey);
            CaptureColumnWidths(ConnectionsGrid, ServerMonitorColumnWidthsStore.ConnectionsKey);
            CaptureColumnWidths(LocksGrid, ServerMonitorColumnWidthsStore.LocksKey);
            CaptureColumnWidths(ProcessesGrid, ServerMonitorColumnWidthsStore.ProcessesKey);
            CaptureColumnWidths(LicensedSessionsGrid, ServerMonitorColumnWidthsStore.LicensedSessionsKey);
            CaptureColumnWidths(InstalledLicensesGrid, ServerMonitorColumnWidthsStore.InstalledLicensesKey);
        }

        /// <summary>
        /// Ищет в визуальном дереве элемент заданного типа (для доступа к контейнерам
        /// заголовков DataGrid, issue #75).
        /// </summary>
        private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typed)
                    return typed;
                var result = FindVisualChild<T>(child);
                if (result is not null)
                    return result;
            }
            return null;
        }

        /// <summary>
        /// Ищет предка заданного типа в визуальном дереве (включая сам узел): по источнику
        /// события клика поднимается до <see cref="System.Windows.Controls.Primitives.DataGridColumnHeader"/>
        /// (клик может прийти в Thumb «ручки» PART_RightHeaderGripper или внутренний элемент
        /// шаблона заголовка). Та же схема, что в MainWindow (issue #75, 1.0.1.4).
        /// </summary>
        private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
        {
            while (current is not null)
            {
                if (current is T typed)
                    return typed;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        /// <summary>
        /// «Сохранить изменения» на вкладке «Информация о кластере» (issue #324, C3):
        /// rac «cluster update» по изменённым параметрам, перечитывание данных.
        /// </summary>
        private void OnSaveClusterInfo_Click(object sender, RoutedEventArgs e) =>
            _vm.SaveClusterPropertiesCommand.Execute(null);

        /// <summary>
        /// «Диагностика сети…» (0.3.9.232, функция 12): открывает окно диагностики
        /// с адресом/портом выбранного сервера справочника. Не требует успешного
        /// подключения rac — диагностика нужна именно до подключения.
        /// </summary>
        private void OnDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            var target = NetworkDiagnosticsTargets.FromServerMonitor(_vm.ServerAddress, _vm.ServerPort);
            var vm = new NetworkDiagnosticsViewModel(
                AppServices.GetRequiredService<INetworkDiagnosticsService>(),
                target,
                action => Application.Current?.Dispatcher.BeginInvoke(action));
            new NetworkDiagnosticsWindow(vm) { Owner = this }.ShowDialog();
        }

        // ===================== Базы кластера (issue #3) =====================

        /// <summary>
        /// «Добавить базу»: модальный диалог создания информационной базы (rac
        /// «infobase create») → создание в выбранном кластере → обновление списков.
        /// </summary>
        private async void OnAddInfobase_Click(object sender, RoutedEventArgs e)
        {
            // v100120: async void — исключение не должно уходить в глобальный обработчик
            // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
            try
            {
                var dialog = new RacInfobaseCreateWindow() { Owner = this };
                if (dialog.ShowDialog() != true || dialog.Result is not { } request)
                    return;
                // issue #197: список баз приложения — источник учётных данных администратора
                // ИБ для достоверного чтения привязки защищённых баз кластера (иначе rac
                // «infobase info» без кредов привязку не отдаёт — проверка дубликата пропускает).
                System.Collections.Generic.IEnumerable<Infobase>? bases = null;
                try
                {
                    bases = AppServices.GetRequiredService<IInfobaseRepository>().Load();
                }
                catch
                {
                    // Список баз недоступен — привязки читаются без кредов администратора ИБ.
                }
                await _vm.CreateInfobaseAsync(request, bases);
            }
            catch (Exception ex)
            {
                try { AppServices.TryGetService<Services.IAppLogger>()?.Error("Ошибка создания базы кластера", ex); } catch { /* лог не роняет обработчик */ }
            }
        }

        /// <summary>
        /// «Изменить базу» (issue #3, комментарий 7OH): модальный диалог правки свойств
        /// (поля предзаполнены, rac «infobase update») → изменение → обновление списков.
        /// </summary>
        private async void OnEditInfobase_Click(object sender, RoutedEventArgs e)
        {
            // v100120: async void — исключение не должно уходить в глобальный обработчик
            // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
            try
            {
                if (_vm.SelectedInfobase is not { } row || row.InfobaseId == Guid.Empty)
                    return;
                // Полный диалог свойств (issue #3, 7OH 17.10): «infobase info» с учётными
                // данными администратора ИБ из списка баз приложения либо введёнными вручную.
                System.Collections.Generic.IEnumerable<Infobase>? bases = null;
                try
                {
                    bases = AppServices.GetRequiredService<IInfobaseRepository>().Load();
                }
                catch
                {
                    // Список баз недоступен — учётные данные пользователь введёт сам.
                }
                var propertiesVm = _vm.CreateInfobasePropertiesViewModel(SummaryFromRow(row), bases);
                var dialog = new RacInfobasePropertiesWindow(propertiesVm) { Owner = this };
                if (dialog.ShowDialog() != true || dialog.Result is not { } update)
                    return;
                await _vm.UpdateSelectedInfobaseAsync(update);
            }
            catch (Exception ex)
            {
                try { AppServices.TryGetService<Services.IAppLogger>()?.Error("Ошибка изменения базы кластера", ex); } catch { /* лог не роняет обработчик */ }
            }
        }

        /// <summary>Строит «infobase summary» из строки списка для предзаполнения диалога правки.</summary>
        private static RacInfobaseSummary SummaryFromRow(RacInfobaseRow row) => new()
        {
            InfobaseId = row.InfobaseId,
            Name = row.Name,
            // RacInfobaseRow подставляет «—» для пустых строк — в диалог возвращаем пустоту.
            Descr = Unplacehold(row.Descr),
            Dbms = row.Dbms,
            DbServer = row.DbServer,
            DbName = row.DbName,
            DbUser = Unplacehold(row.DbUser),
            Locale = Unplacehold(row.Locale),
            SecurityLevel = row.SecurityLevel
        };

        private static string Unplacehold(string value) =>
            string.Equals(value, "—", StringComparison.Ordinal) ? string.Empty : value;

        /// <summary>
        /// «Удалить базу» (issue #3, комментарий 7OH от 2026-10-17): диалог удаления
        /// с выбором «Просто удалить из кластера» / «Удалить с удалением на сервере
        /// СУБД» (в кластере бывают только клиент-серверные базы, 7OH 18.10 20:24) →
        /// rac «infobase drop [--drop-database]» → обновление.
        /// </summary>
        private async void OnDeleteInfobase_Click(object sender, RoutedEventArgs e)
        {
            // v100120: async void — исключение не должно уходить в глобальный обработчик
            // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
            try
            {
                if (_vm.SelectedInfobase is not { } row)
                    return;
                var dialog = new RacInfobaseDropWindow(
                    row.Name, ServerMonitorViewModel.CanDropDatabaseOnServer(row), row.Dbms, row.DbServer)
                {
                    Owner = this
                };
                if (dialog.ShowDialog() != true)
                    return;
                await _vm.DropSelectedInfobaseAsync(dialog.DropDatabase);
            }
            catch (Exception ex)
            {
                try { AppServices.TryGetService<Services.IAppLogger>()?.Error("Ошибка удаления базы кластера", ex); } catch { /* лог не роняет обработчик */ }
                return;
            }
        }

        /// <summary>
        /// «Импорт» (issue #27): открывает «Импорт из кластера 1С» с текущим сервером —
        /// выбранный в списке, иначе подключённый, иначе первый из справочника. При
        /// пустом справочнике — подсказка и выход. Сам импорт выполняет делегат
        /// MainViewModel (логика добавления баз/групп — там, окно к репозиторию не ходит).
        /// </summary>
        private void OnImport_Click(object sender, RoutedEventArgs e)
        {
            var server = _vm.SelectedServer ?? _vm.ConnectedServer ?? _vm.Servers.FirstOrDefault();
            if (server is null)
            {
                MessageBox.Show(
                    LocalizationManager.T("ClusterImport.ServersEmpty"),
                    LocalizationManager.T("ServerMonitor.Title"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _openClusterImport?.Invoke(server, _vm.SelectedClusterId);
        }

        /// <summary>
        /// «Миграция» (issue #41): открывает «Миграцию между кластерами 1С» с текущим
        /// сервером — выбранный в списке, иначе подключённый, иначе первый из справочника.
        /// При пустом справочнике — подсказка и выход. Сам перенос выполняет делегат
        /// MainViewModel (логика добавления баз/групп — там, окно к репозиторию не ходит).
        /// </summary>
        private void OnMigrate_Click(object sender, RoutedEventArgs e)
        {
            var server = _vm.SelectedServer ?? _vm.ConnectedServer ?? _vm.Servers.FirstOrDefault();
            if (server is null)
            {
                MessageBox.Show(
                    LocalizationManager.T("ClusterImport.ServersEmpty"),
                    LocalizationManager.T("ServerMonitor.Title"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _openClusterMigration?.Invoke(server, _vm.SelectedClusterId);
        }

        // ===================== Справочник «Сервера управления» (issue #3) =====================

        /// <summary>«Добавить»: модальный редактор новой записи → добавление в справочник.</summary>
        private void OnAddServer_Click(object sender, RoutedEventArgs e)
        {
            var edit = new ServerEditWindow() { Owner = this };
            if (edit.ShowDialog() != true || edit.Result is not { } created)
                return;
            _vm.AddServer(created);
        }

        /// <summary>«Изменить»: модальный редактор выбранной записи (правка на копии).</summary>
        private void OnEditServer_Click(object sender, RoutedEventArgs e)
        {
            if (ServersList.SelectedItem is not ManagementServer server)
                return;
            var edit = new ServerEditWindow(CloneServer(server)) { Owner = this };
            if (edit.ShowDialog() != true || edit.Result is not { } updated)
                return; // Отмена — модель не изменялась.
            _vm.UpdateServer(updated);
        }

        /// <summary>«Удалить»: подтверждение → удаление записи из справочника.</summary>
        private void OnDeleteServer_Click(object sender, RoutedEventArgs e)
        {
            if (ServersList.SelectedItem is not ManagementServer server)
                return;
            if (!AppServices.GetRequiredService<IDialogService>().Confirm(
                    string.Format(LocalizationManager.T("ServerMonitor.Servers.ConfirmDelete"), server.Description),
                    LocalizationManager.T("ServerMonitor.Servers.Title")))
                return;
            _vm.RemoveServer(server);
        }

        /// <summary>«Вверх»: переместить выбранный сервер на позицию выше (issue #3).</summary>
        private void OnMoveServerUp_Click(object sender, RoutedEventArgs e) => _vm.MoveServerUp();

        /// <summary>«Вниз»: переместить выбранный сервер на позицию ниже (issue #3).</summary>
        private void OnMoveServerDown_Click(object sender, RoutedEventArgs e) => _vm.MoveServerDown();

        /// <summary>Глубокая копия записи (для правки без мутации исходного экземпляра).</summary>
        private static ManagementServer CloneServer(ManagementServer source) => new()
        {
            Id = source.Id,
            Description = source.Description,
            Address = source.Address,
            Port = source.Port,
            User = source.User,
            Password = source.Password,
        };

        // ===================== Кнопка «СЛУЖБЫ» (issue #3, 18.10 08:57) =====================
        // Кнопка внизу левой колонки справочника серверов показывает подменю служб —
        // то же, что в трее по Ctrl+ПКМ. Данные строит переиспользуемый
        // ServiceTrayMenuBuilder, результат адаптируется к WPF ContextMenu.

        /// <summary>«СЛУЖБЫ»: показывает подменю служб у кнопки (переиспользование построителя трей-меню).</summary>
        private void OnServicesMenu_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button)
                return;
            var menu = new ContextMenu
            {
                PlacementTarget = button,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                // Скин (issue #3, часть 2): тот же стиль, что у меню служб главного окна.
                Style = TryFindResource("ModernContextMenu") as Style,
            };
            foreach (var item in BuildServicesMenuItems())
                menu.Items.Add(ToWpfServiceMenuItem(item));
            menu.IsOpen = true;
        }

        /// <summary>
        /// Пункты подменю «Службы» по данным services.json и статусам из кэша
        /// (issue #3, часть 2): построение не блокирует UI — статусы читаются
        /// из <see cref="ServiceStatusCache"/> и обновляются фоном (как в трее).
        /// </summary>
        private List<ServiceMenuItem> BuildServicesMenuItems()
        {
            var services = AppServices.TryGetService<IServiceControllerService>();
            var store = AppServices.TryGetService<IServicesStore>();
            var data = store?.Load() ?? new ServiceStoreData();
            var builder = new ServiceTrayMenuBuilder();
            if (services is null)
            {
                // Контроллер недоступен — команды неактивны; остаются «Настроить…»
                // и «Все сервисы» с пустым набором.
                return builder.Build(data, _ => new ServiceInfo { Status = ServiceStatus.Unknown }, ServicePlatform.Windows);
            }
            // Мгновенный показ: статусы из кэша (фоновый таймер держит их свежими).
            EnsureServicesStatusTimer();
            return builder.Build(data,
                name => ServicesStatusCache()?.GetStatus(name) ?? new ServiceInfo { ServiceName = name, Status = ServiceStatus.Unknown },
                ServicePlatform.Windows);
        }

        /// <summary>Единый кэш статусов из DI (issue #3, часть 2): тот же экземпляр,
        /// что у трея и главного окна.</summary>
        private Services.ServiceStatusCache? ServicesStatusCache()
            => AppServices.TryGetService<Services.ServiceStatusCache>();

        /// <summary>Запускает фоновый таймер обновления кэша статусов (5 с).
        /// Опросы — в рабочих потоках, UI не блокируется.</summary>
        private void EnsureServicesStatusTimer()
        {
            if (_servicesStatusTimer is not null)
                return;
            _servicesStatusTimer = new System.Threading.Timer(
                _ => RefreshServicesStatusesInBackground(),
                null,
                TimeSpan.Zero, // первый опрос сразу — прогрев кэша
                ServicesStatusRefreshInterval);
        }

        /// <summary>Фоновое обновление кэша статусов по списку из services.json.</summary>
        private void RefreshServicesStatusesInBackground()
        {
            var cache = ServicesStatusCache();
            var store = AppServices.TryGetService<IServicesStore>();
            if (cache is null || store is null)
                return;
            var data = store.Load();
            var names = ServiceStoreData.NormalizeOrder(data)
                .Where(k => !ServiceStoreData.IsGroupKey(k))
                .Concat(data.Groups.SelectMany(g => g.Services))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (names.Count == 0)
                return;
            _ = cache.RefreshAsync(names);
        }

        /// <summary>
        /// Адаптер пункта модели меню служб к WPF-элементу ContextMenu: те же иконки,
        /// что в контекстном меню основного окна — кружок статуса для службы, папка
        /// для группы, шестерёнка у «Настроить…», цветные глифы команд (1.0.0.14).
        /// Стиль скина ModernMenuItem — как у остальных контекстных меню (issue #3, часть 2).
        /// </summary>
        private object ToWpfServiceMenuItem(ServiceMenuItem item)
        {
            switch (item.Kind)
            {
                case ServiceMenuItemKind.Separator:
                    return new Separator();

                case ServiceMenuItemKind.Settings:
                {
                    // Экранирование '_' (WPF AccessKey; issue #11, 7OH 19.10).
                    var settings = new MenuItem
                    {
                        Header = ServiceTrayMenuBuilder.EscapeMenuText(item.Text),
                        Style = TryFindResource("ModernMenuItem") as Style,
                    };
                    // Аудит UI P0-5: цвет из темы, не жёсткий #6B7280.
                    // P1a: шестерёнка — векторная иконка активного набора, не текстовый глиф.
                    settings.Icon = MenuIconGlyph("IconSettings", "@TextSecondaryBrush");
                    settings.Click += (_, _) => ShowServicesSettings();
                    return settings;
                }

                case ServiceMenuItemKind.ServiceSubmenu:
                {
                    var submenu = new MenuItem
                    {
                        Header = ServiceTrayMenuBuilder.EscapeMenuText(item.Text),
                        IsEnabled = item.IsEnabled,
                        Style = TryFindResource("ModernMenuItem") as Style,
                    };
                    if (!string.IsNullOrWhiteSpace(item.StatusColorHex))
                        submenu.Icon = MenuStatusCircle(item.StatusColorHex);
                    foreach (var child in item.Children)
                        submenu.Items.Add(ToWpfServiceMenuItem(child));
                    return submenu;
                }

                case ServiceMenuItemKind.GroupSubmenu:
                case ServiceMenuItemKind.AllServicesSubmenu:
                {
                    var submenu = new MenuItem
                    {
                        Header = ServiceTrayMenuBuilder.EscapeMenuText(item.Text),
                        IsEnabled = item.IsEnabled,
                        Style = TryFindResource("ModernMenuItem") as Style,
                    };
                    // Группа — «микс» папка + кружок статуса (замечание 7OH 19.10),
                    // как в трее и в контекстном меню служб главного окна; «Все сервисы» — меню.
                    submenu.Icon = item.Kind == ServiceMenuItemKind.GroupSubmenu
                        ? MenuGroupIcon(item.StatusColorHex)
                        : MenuIconGlyph("IconMenu", "@PurpleAccentBrush");
                    foreach (var child in item.Children)
                        submenu.Items.Add(ToWpfServiceMenuItem(child));
                    return submenu;
                }

                case ServiceMenuItemKind.ServiceCommand:
                case ServiceMenuItemKind.GroupCommand:
                case ServiceMenuItemKind.AllServicesCommand:
                {
                    var command = new MenuItem
                    {
                        Header = ServiceTrayMenuBuilder.EscapeMenuText(item.Text),
                        IsEnabled = item.IsEnabled,
                        Style = TryFindResource("ModernMenuItem") as Style,
                    };
                    var action = item.Action ?? ServiceAction.Start;
                    command.Icon = MenuIconText(ServiceCommandGlyphs.Glyph(action), ServiceCommandGlyphs.ColorHex(action));
                    var target = item.Target;
                    var targetName = item.TargetName;
                    var names = item.ServiceNames;
                    command.Click += (_, _) => ExecuteServicesOperation(action, target, targetName, names);
                    return command;
                }

                default:
                    return new MenuItem
                    {
                        Header = ServiceTrayMenuBuilder.EscapeMenuText(item.Text),
                        IsEnabled = item.IsEnabled,
                        Style = TryFindResource("ModernMenuItem") as Style,
                    };
            }
        }

        /// <summary>Цветная иконка пункта меню (глиф-текст, как в контекстном меню основного окна).</summary>
        private static TextBlock MenuIconText(string text, string colorHex) => new()
        {
            Text = text,
            // Аудит UI P0-5: поддерживаются и HEX, и «@»-ключи кистей темы.
            Foreground = Themes.WpfBrushes.FromSpec(colorHex),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        /// <summary>
        /// Векторная иконка пункта меню по ключу <c>Icon*</c> (P1a): геометрия активного
        /// набора иконок, цвет — HEX или «@»-ключ кисти темы.
        /// </summary>
        private static FrameworkElement MenuIconGlyph(string iconKey, string colorHex) => new Path
        {
            Data = Converters.IconKeyToGeometryConverter.ResolveGeometry(iconKey),
            Fill = Themes.WpfBrushes.FromSpec(colorHex),
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        /// <summary>Кружок статуса службы в пункте меню (цвет StatusColorHex).</summary>
        private static Border MenuStatusCircle(string colorHex) => new()
        {
            Width = 9,
            Height = 9,
            CornerRadius = new CornerRadius(4.5),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorHex)),
            VerticalAlignment = VerticalAlignment.Center
        };

        /// <summary>
        /// Иконка группы служб в пункте меню — «микс» (замечание 7OH 19.10): папка +
        /// кружок статуса группы справа-снизу (цвет StatusColorHex — зелёный/жёлтый/серый),
        /// как в трее и в контекстном меню служб главного окна. При отсутствии статуса
        /// (кэш пуст, локальная машина) — обычная папка без кружка.
        /// </summary>
        private static FrameworkElement MenuGroupIcon(string statusColorHex)
        {
            var grid = new Grid { Width = 16, Height = 16 };
            grid.Children.Add(MenuIconGlyph("IconPackage", "@PurpleAccentBrush"));
            if (!string.IsNullOrWhiteSpace(statusColorHex))
            {
                grid.Children.Add(new Border
                {
                    Width = 6,
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(statusColorHex)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 1, 1),
                    BorderBrush = new SolidColorBrush(Colors.White),
                    BorderThickness = new Thickness(1)
                });
            }
            return grid;
        }

        /// <summary>«Настроить…»: окно «Управление службами» (модально к монитору).</summary>
        private void ShowServicesSettings()
        {
            var window = new ServicesWindow { Owner = this };
            window.ShowDialog();
        }

        /// <summary>
        /// Выполняет операцию над целевыми службами (отдельная служба / члены группы /
        /// все службы списка): ServiceController блокирующий — работа в фоновом потоке.
        /// После завершения кэш статусов сбрасывается и опрашивается заново (как в трее).
        /// </summary>
        private void ExecuteServicesOperation(
            ServiceAction action,
            ServiceMenuItemTarget target,
            string targetName,
            IReadOnlyList<string> serviceNames)
        {
            var services = AppServices.TryGetService<IServiceControllerService>();
            if (services is null)
                return;

            var names = target switch
            {
                ServiceMenuItemTarget.Group or ServiceMenuItemTarget.All => serviceNames.ToList(),
                _ => new List<string> { targetName }
            };
            if (names.Count == 0)
                return;

            // issue #200: индикатор в трее на всю операцию (для группы — один раз на пакет).
            var activity = AppServices.TryGetService<Services.TrayServiceActivityIcon>();
            activity?.Begin();

            Task.Run(() =>
            {
                // Зависимости служб (issue #221): Start/Stop по графу зависимостей.
                var deps = AppServices.TryGetService<IServicesStore>()?.Load().Dependencies;
                ServiceDependencyResolver.Execute(services, action, names, deps, ServicePlatform.Windows);
            }).ContinueWith(_ =>
            {
                // Статусы изменились — сбрасываем кэш и опрашиваем заново в фоне.
                AppServices.TryGetService<ServiceStatusCache>()?.Invalidate();
                RefreshServicesStatusesInBackground();
                // issue #200: гарантированный возврат обычной иконки (успех или ошибка).
                activity?.End();
            }, TaskScheduler.Default);
        }
    }
}
