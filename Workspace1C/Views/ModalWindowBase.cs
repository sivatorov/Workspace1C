#if LINUX
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C
{
    /// <summary>
    /// База модальных диалоговых окон (Avalonia/Linux). Предоставляет синхронный показ
    /// модального окна с эмуляцией <c>DialogResult</c>, как в <see cref="AvaloniaDialogService"/>:
    /// модальный показ крутит вложенный цикл сообщений <see cref="Dispatcher.PushFrame"/>,
    /// пока окно открыто. Это позволяет вызывать диалоги синхронно из команд ViewModel,
    /// не блокируя UI-поток.
    /// </summary>
    public abstract class ModalWindowBase : Window
    {
        /// <summary>
        /// Задаёт диалогу «стеклянный» стиль главного окна одним местом на все окна:
        /// собственная рамка без системных кнопок, прозрачный фон под acrylic/размытие
        /// и полупрозрачная подложка нужного цвета темы вокруг содержимого. Окну,
        /// которому нужен свой фон, присвоения мало: обёртка держит подложку.
        /// </summary>
        protected ModalWindowBase()
        {
            // Декор окна следует настройке «Системный заголовок окна» (issue #152), как
            // и у главного окна: включена — стандартная системная рамка с её кнопками
            // и перетаскиванием; выключена — собственный безрамковый режим с кнопками
            // управления (свернуть/закрыть) и «стеклянным» полупрозрачным фоном, который
            // рисует базовый класс. Это единое место для всех диалогов, а не повторение
            // в каждом (раньше отдельные окна жёстко ставили SystemDecorations.Full).
            var useSystemTitleBar = ResolveUseSystemTitleBar();
            SystemDecorations = useSystemTitleBar ? SystemDecorations.Full : SystemDecorations.None;

            // Issue #179: на Windows в тёмной теме окно с системной рамкой показывается
            // прозрачным на первый кадр, пока OnOpened не применит DWM-атрибуты — белая
            // вспышка системного заголовка дочерних окон устранена. Переустановка темы
            // на Activated/StateChanged — паритет с WPF (на Linux — no-op).
            AvaloniaWindowCaptionTheme.PrepareEarlyApply(this, useSystemTitleBar);
            AvaloniaWindowCaptionTheme.EnsureApplied(this);

            // Регистрируем общий механизм закрытия подсказок (issue #270): глобальный реестр
            // открытых тултипов/пользовательских Popup/ContextMenu для всех окон Avalonia.
            // Регистрация идемпотентна — повторные вызовы из других окон безопасны.
            ToolTipCloserAvalonia.Register();

            // Подсказки скрываются при потере фокуса окна (issue #275), как контекстное меню:
            // при клике в другое окно/приложение открытый тултип исчезает, а не «висит» поверх.
            // Закрытие идёт через общий механизм ToolTipCloserAvalonia.CloseAll (issue #270):
            // он закрывает тултипы во ВСЕХ окнах приложения, а не только в этом диалоге.
            Deactivated += (_, _) =>
            {
                ToolTipCloserAvalonia.TraceLog($"ModalWindowBase.Deactivated: окно {GetType().Name} потеряло фокус");
                // issue #131: закрытие откладываем и выполняем, только если окно действительно
                // осталось неактивным, — кратковременная деактивация не должна гасить подсказку.
                Dispatcher.UIThread.Post(() =>
                {
                    if (IsActive)
                        return;
                    ToolTipCloserAvalonia.CloseAll();
                }, Avalonia.Threading.DispatcherPriority.Background);
            };

            // Снятие подавления при уходе курсора с владельца подсказки (issue #131):
            // повторное наведение снова показывает подсказку без перезапуска приложения.
            PointerMoved += (_, _) => ToolTipCloserAvalonia.ReleaseSuppressionIfPointerLeft();

            // Первый ESC в диалоге закрывает подсказки на туннельной фазе (Preview), ДО того,
            // как клавиша дойдёт до дочерних контролов и кнопки IsCancel (issue #270): так же,
            // как в главном окне (MainWindow.Avalonia.cs). К моменту всплывающей фазы
            // ToolTip.GetIsOpen на элементе может быть уже сброшен (таймер показа/оверлейный
            // попап), и открытая подсказка не обнаружится — тогда первый ESC закрыл бы диалог.
            AddHandler(InputElement.KeyDownEvent, OnPreviewKeyDownCloseToolTips, RoutingStrategies.Tunnel);

            // На X11 без композитора (или в виртуализации на программном рендере) любое
            // «прозрачное» окно заставляет оконный менеджер непрерывно перерисовывать фон,
            // что проявляется как «зависание» и высокая нагрузка CPU (~36%, issue #153).
            // Поэтому в непрозрачном режиме окно делается простым прямоугольником: без
            // запроса прозрачности и без расширения клиентской области (последнее в
            // безрамковом режиме тоже требует прозрачных полей под скругление/тень).
            // Расширение и прозрачность остаются только для «стекла» на Wayland, где
            // композитор обязателен и постоянной перерисовки фона нет.
            var opaque = useSystemTitleBar || ShouldRenderOpaque;

            // Установка «расширения» клиентской области и прозрачности на X11 без
            // композитора способна бросать исключение или ронять отрисовку безрамочного
            // окна (issue #177: «после правки окно вообще не появилось»). Оборачиваем
            // в try/catch с диагностическим логом, чтобы по журналу видеть первопричину,
            // а не молча получать «чёрное окно» или отсутствие окна на превью.
            try
            {
                ExtendClientAreaToDecorationsHint = !opaque;

                if (opaque)
                {
                    // В непрозрачном режиме прозрачность и расширение не запрашиваем вовсе,
                    // чтобы не провоцировать непрерывную перерисовку фона (issue #153).
                    // Сплошной фон задаём явно, чтобы нативное окно было непрозрачным.
                    // Пустой список эквивалентен null по поведению Avalonia (системный
                    // уровень прозрачности по умолчанию), но не провоцирует CS8625.
                    TransparencyLevelHint = Array.Empty<WindowTransparencyLevel>();

                    // Фон берётся из темы, а не фиксированным тёмным цветом. Со включённым
                    // системным заголовком окна (SystemDecorations.Full) «стеклянной»
                    // подложки у диалога нет, см. UseGlassChrome, и фон окна виден
                    // насквозь: в светлой теме диалог выглядел чёрным прямоугольником
                    // с нечитаемым тёмным текстом. Issue #193: кисть поверхности
                    // дочерних окон (тёмная тема #1E293B, светлая #F1F5F9) — та же,
                    // что у подложки, поэтому смена темы/схемы подхватывается сама.
                    ThemeBrushes.Bind(this, TemplatedControl.BackgroundProperty,
                        ChildWindowSurfacePolicy.BrushKey);
                }
                else
                {
                    // Прозрачность — только в безрамковом режиме: со стандартной системной
                    // рамкой прозрачный фон и расширение клиентской области конфликтуют и могут
                    // ронять приложение при открытии диалога на Linux (issue #150). Размытие
                    // не просим: AcrylicBlur/Blur включает непрерывную перерисовку фона
                    // (issues #150, #153).
                    TransparencyLevelHint = new[]
                    {
                        WindowTransparencyLevel.Transparent
                    };
                    // Issue #195: фон самого окна прозрачный, пока рисуется собственное
                    // скругление (единая политика) — за круглой рамкой в четырёх углах
                    // ничего не рисуется, подложка лежит на обрезанном «стеклянном» корне.
                    // В удалённом сеансе (RDP) фон остаётся непрозрачным — прозрачные
                    // пиксели окна там не композитятся и дают «заливки» за рамкой.
                    if (WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
                            GlassCornerRadius, RemoteSessionDetector.IsRemoteSession(),
                            systemFrame: useSystemTitleBar, opaqueMode: ShouldRenderOpaque,
                            // Issue #195/#206 (1.0.2.3): в этой (непрозрачно-непрозрачной)
                            // ветке прозрачность запрашивает композитор (Wayland) — она
                            // гарантирована. На X11 без композитора ветка не выполняется
                            // (opaque=true выше), фон остаётся непрозрачным.
                            compositorGuaranteesTransparency: true))
                        Background = Brushes.Transparent;
                }
            }
            catch (Exception ex)
            {
                // Логируем и продолжаем: окно обязано появиться даже в случае сбоя
                // запроса прозрачности/расширения. Иначе безрамочный диалог «не появляется»
                // вовсе, а виноват только конфликт свойств окна (issue #177).
                LogWindowConstructionError(
                    "Не удалось настроить прозрачность/расширение безрамочного окна", ex);
            }

            // Диалоги не показываются в панели задач: в разметке WPF
            // ShowInTaskbar="False" стоит у всех шестнадцати окон, поэтому здесь
            // это общее свойство базового окна, а не повторение в каждом.
            ShowInTaskbar = false;

            // Модальные окна по умолчанию центрируются относительно владельца, а не
            // экрана: иначе окно настроек открывалось бы всегда на первом мониторе,
            // даже когда главное окно на втором (issue #151). CenterOwner при отсутствии
            // владельца даёт центр экрана, так что ухудшения нет.
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            // issue #71 (комментарий 7OH «окно спокойно ужимается до размера заголовка»):
            // гарантированный зажим размера диалога к MinWidth/MinHeight при ЛЮБОМ способе
            // изменения (ресайз мышью, растяжение оконным менеджером Linux) — единый
            // механизм для всех окон приложения (см. <see cref="ClampWindowToMinSize"/>),
            // а не дублирование в каждом окне («Настройки», «Настройка ИБ», вкладки
            // «Общие»/«Клавиши» и т.п.). Окна без заданных минимумов (MinWidth/MinHeight
            // по умолчанию) условие не трогает.
            ClampWindowToMinSize(this);

            // Issue #119 (1.0.1.119): окно не должно выходить за рабочую область
            // монитора и не должно быть «гигантским» на большом экране. Общий механизм
            // для всех диалогов; главное окно вызывает его явно (MainWindow.Avalonia.cs).
            ClampWindowToWorkArea(this);
        }

        /// <summary>
        /// Единый механизм гарантии минимального размера окна (issues #71, #55): подписка
        /// на <c>ClientSizeProperty</c> зажимает размер к <c>MinWidth</c>/<c>MinHeight</c>
        /// при ЛЮБОМ способе изменения (ресайз мышью, растяжение оконным менеджером Linux).
        /// Вызывается базовым классом для всех диалогов и окнами вне иерархии
        /// <see cref="ModalWindowBase"/> (главное окно — MainWindow.Avalonia.cs), чтобы
        /// гарантия минимума не дублировалась в каждом окне. Окна без заданных минимумов
        /// (MinWidth/MinHeight по умолчанию) условие не трогает.
        /// </summary>
        public static void ClampWindowToMinSize(Window window)
        {
            window.GetObservable(ClientSizeProperty).Subscribe(new SizeObserver(size =>
            {
                // Issue #171: размер развёрнутого/свёрнутого окна задаёт оконный
                // менеджер. Присвоение Width/Height такому окну возвращало его в
                // Normal — окно открывалось «размером как развёрнутое», но не
                // развёрнутым. Зажимаем минимум только в обычном состоянии.
                if (window.WindowState != WindowState.Normal)
                    return;
                if (window.MinWidth > 0 && size.Width < window.MinWidth)
                    window.Width = window.MinWidth;
                if (window.MinHeight > 0 && size.Height < window.MinHeight)
                    window.Height = window.MinHeight;
            }));
        }

        /// <summary>
        /// Issue #119 (1.0.1.119): единый механизм ограничения размера окна рабочей
        /// областью монитора. В отличие от <see cref="ClampWindowToMinSize"/> зажимает
        /// максимум: окно не выходит за рабочую область и не открывается «гигантским»
        /// на большом экране. Расчёт — чистый <see cref="Services.WindowBoundsPolicy"/>.
        /// Вызывается базовым классом для всех диалогов и главным окном явно.
        /// </summary>
        public static void ClampWindowToWorkArea(Window window)
        {
            if (window is null)
                return;

            window.Opened += (_, _) => ApplyWorkAreaClamp(window);
            // Issue #176: ограничения максимума по рабочей области (минус отступ)
            // не должны действовать на развёрнутое окно — иначе оконный менеджер
            // разворачивает окно не до конца (полосы справа и снизу). При развороте
            // снимаем MaxWidth/MaxHeight, при возврате в Normal — применяем снова.
            window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Window.WindowStateProperty)
                    OnWindowStateChangedForClamp(window);
            };
            if (window.IsVisible)
                ApplyWorkAreaClamp(window);
        }

        /// <summary>
        /// Реакция на смену состояния окна для ограничения по рабочей области
        /// (issue #176): снимает ограничения максимума при развороте и повторно
        /// применяет их при возврате в обычное состояние.
        /// </summary>
        private static void OnWindowStateChangedForClamp(Window window)
        {
            try
            {
                if (window.WindowState == WindowState.Maximized)
                {
                    window.MaxWidth = double.PositiveInfinity;
                    window.MaxHeight = double.PositiveInfinity;
                    return;
                }

                if (window.WindowState == WindowState.Normal)
                    ApplyWorkAreaClamp(window);
            }
            catch
            {
                // Геометрия окна — вспомогательная возможность.
            }
        }

        private static void ApplyWorkAreaClamp(Window window)
        {
            try
            {
                // Issue #171: развёрнутое (и свёрнутое) окно ограничивать не нужно —
                // его границы задаёт оконный менеджер. Присвоение Width/Height
                // развёрнутому окну сбрасывало WindowState в Normal, и при старте
                // окно открывалось «размером как развёрнутое», но обычным.
                // Issue #176: развёрнутое окно не ограничиваем максимумом — его
                // границы задаёт оконный менеджер, а MaxWidth/MaxHeight (рабочая
                // область минус отступ) оставляли полосы справа и снизу.
                if (window.WindowState == WindowState.Maximized)
                {
                    window.MaxWidth = double.PositiveInfinity;
                    window.MaxHeight = double.PositiveInfinity;
                    return;
                }

                if (window.WindowState != WindowState.Normal)
                    return;

                // Окна, которые меряются по содержимому (нет явного Width при
                // SizeToContent=Height), иначе растягиваются по самой длинной строке и
                // открываются «гигантскими»: при бесконечной доступной ширине перенос
                // текста не включается. Ограничиваем ширину разумным потолком контента и
                // фиксируем Width, чтобы включился перенос. Окна с явной шириной (она
                // задана в конструкторе до Opened) не трогаем.
                if (window is ModalWindowBase
                    && (double.IsNaN(window.Width) || window.Width <= 0))
                {
                    var contentWidth = Services.WindowBoundsPolicy.DefaultContentWidth;
                    if (double.IsNaN(window.MaxWidth) || window.MaxWidth > contentWidth)
                        window.MaxWidth = contentWidth;
                    window.Width = Math.Min(contentWidth, window.MaxWidth);
                }

                var screens = window.Screens;
                var screen = screens?.ScreenFromWindow(window) ?? screens?.Primary;
                if (screen is null || screen.Scaling <= 0)
                    return;

                var workWidth = screen.WorkingArea.Width / screen.Scaling;
                var workHeight = screen.WorkingArea.Height / screen.Scaling;
                if (workWidth <= 0 || workHeight <= 0)
                    return;

                var designWidth = window.Width;
                if (double.IsNaN(designWidth) || designWidth <= 0)
                    designWidth = window.Bounds.Width > 0 ? window.Bounds.Width : window.MinWidth;

                var designHeight = window.Height;
                if (double.IsNaN(designHeight) || designHeight <= 0)
                    designHeight = window.Bounds.Height > 0 ? window.Bounds.Height : window.MinHeight;

                // Дефект «серая область внизу программы» (1.0.1.131): главному окну
                // отступ от рабочей области не нужен — пользователь пристёгивает его
                // к краям, и размер задаёт оконный менеджер. Прежний отступ 48 DIP
                // оставлял снизу незакрашенную полосу, когда окно занимало всю высоту
                // рабочей области. Для диалогов отступ сохранён.
                var margin = window is MainWindow
                    ? 0
                    : Services.WindowBoundsPolicy.DefaultMargin;
                var bounds = Services.WindowBoundsPolicy.Recommend(
                    designWidth,
                    designHeight,
                    window.MinWidth,
                    window.MinHeight,
                    workWidth,
                    workHeight,
                    margin);

                // Предел не может быть меньше фактического размера уже показанного
                // окна: иначе платформа ограничит разметку и часть клиентской области
                // останется незакрашенной (полоса снизу или справа).
                // В системной рамке (SystemDecorations.Full, например KDE/Wayland) оконный
                // менеджер сам контролирует границы экрана и дробный масштаб DPI — ручная
                // установка MaxWidth/MaxHeight могла ошибочно ограничивать высоту ресайза
                // мышкой до максимизации/восстановления окна (issue #240).
                if (window.SystemDecorations == SystemDecorations.Full)
                {
                    window.MaxWidth = double.PositiveInfinity;
                    window.MaxHeight = double.PositiveInfinity;
                    return;
                }

                var maxWidth = Services.WindowBoundsPolicy.EffectiveMax(
                    bounds.MaxWidth, window.Bounds.Width, window.IsVisible);
                var maxHeight = Services.WindowBoundsPolicy.EffectiveMax(
                    bounds.MaxHeight, window.Bounds.Height, window.IsVisible);

                if (!double.IsPositiveInfinity(maxWidth) && maxWidth > 0)
                    window.MaxWidth = maxWidth;
                if (!double.IsPositiveInfinity(maxHeight) && maxHeight > 0)
                    window.MaxHeight = maxHeight;

                if (window.MinWidth > window.MaxWidth)
                    window.MinWidth = window.MaxWidth;
                if (window.MinHeight > window.MaxHeight)
                    window.MinHeight = window.MaxHeight;

                if (!double.IsNaN(window.Width) && window.Width > maxWidth)
                    window.Width = maxWidth;
                if (!double.IsNaN(window.Height) && window.Height > maxHeight)
                    window.Height = maxHeight;
            }
            catch
            {
                // Геометрия окна — вспомогательная возможность: сбой определения
                // монитора не должен мешать показу окна.
            }
        }

        // Кэш настройки «Системный заголовок окна» на время жизни процесса.
        private static bool? _systemTitleBarCache;

        /// <summary>
        /// Рисовать ли диалоги непрозрачными (issue #153): на X11 с программным рендером
        /// или в виртуализации прозрачность заставляет оконный менеджер непрерывно
        /// перерисовывать фон, что даёт высокую нагрузку CPU. Вычисляется один раз общим
        /// детектором Services.LinuxRendering — та же логика, что у главного окна.
        /// </summary>
        private static readonly bool ShouldRenderOpaque = Services.LinuxRendering.OpaqueWindow;

        /// <summary>
        /// Пишет диагностику сбоя построения окна в файловый лог (issue #177). Задача —
        /// чтобы перехваченные исключения построения безрамочного окна не исчезали молча:
        /// по журналу можно найти первопричину «окно не появилось» / «чёрное окно» на X11
        /// без композитора. Логгер берётся из контейнера лениво и безопасно: если сервисы
        /// ещё не подняты, пишем в трассировку.
        /// </summary>
        private static void LogWindowConstructionError(string what, Exception ex)
        {
            try
            {
                var logger = AppServices.GetRequiredService<Workspace1C.Services.IAppLogger>();
                logger.Error($"{what} ({GetTypeName()}). {ex}");
            }
            catch
            {
                System.Diagnostics.Trace.WriteLine($"[window] {what}: {ex}");
            }

            static string GetTypeName() => "ModalWindowBase";
        }

        /// <summary>
        /// Читает настройку «Системный заголовок окна» из репозитория. Значение кэшируется
        /// на время жизни процесса, как и у главного окна: изменение вступает в силу после
        /// перезапуска. Issue #179: действующее значение вычисляет
        /// <see cref="SystemTitleBarPolicy.ResolveEffective"/> — на Windows по умолчанию
        /// системная рамка, как у главного окна. Прямое чтение
        /// <c>settings.UseSystemTitleBar</c> давало диалогам безрамковый режим при
        /// системной рамке главного окна («разные рамки»). При ошибке чтения — false
        /// (безрамковый режим), чтобы диалог гарантированно открылся.
        /// </summary>
        private static bool ResolveUseSystemTitleBar()
        {
            if (_systemTitleBarCache is bool cached)
            {
                return cached;
            }
            var value = false;
            try
            {
                var settings = AppServices.GetRequiredService<Workspace1C.Services.IInfobaseRepository>()
                    .LoadSettings();
                // Issue #237: передаём реальную ОС (false на Linux), а не жёсткое true,
                // чтобы подчинённые окна соблюдали настройку «Системная рамка окна».
                value = SystemTitleBarPolicy.ResolveEffective(
                    settings.UseSystemTitleBar,
                    settings.SystemTitleBarConfigured,
                    isWindows: OperatingSystem.IsWindows());
            }
            catch
            {
                value = false;
            }
            _systemTitleBarCache = value;
            return value;
        }

        /// <summary>
        /// Сбрасывает кэш настройки «Системный заголовок окна» (issue #159). Вызывается
        /// из окна настроек после изменения настройки, чтобы уже открываемые далее
        /// модальные окна применили новое значение, не дожидаясь перезапуска.
        /// </summary>
        public static void InvalidateSystemTitleBarCache() => _systemTitleBarCache = null;

        /// <summary>
        /// Источник локализации для привязок XAML: <c>{Binding Loc[Key]}</c>.
        /// При смене языка открытые окна автоматически обновляют текст.
        /// </summary>
        public LocalizationSource Loc => LocalizationManager.Instance.Source;

        // Поля для живого обновления текста кнопок «Отмена»/«ОК» при смене языка.
        private TextBlock? _lastCancelText;
        private TextBlock? _lastOkText;
        private string _lastOkRaw = "";
        // Ключ подписи подтверждения, когда кнопку строили по ключу, а не по
        // готовой строке: только так подпись переводится при смене языка.
        private string? _lastOkKey;
        private bool _languageSubscribed;

        // Поля «стеклянной» обёртки содержимого.
        private Border? _glassRoot;
        private bool _wrappingContent;
        private bool _resizeZonesAdded;
        private IDisposable? _glassStateSub;
        private IDisposable? _titleSub;

        /// <summary>Результат диалога: true — подтверждён (ОК), false — отменён.</summary>
        public bool DialogResult { get; protected set; }

        /// <summary>
        /// Оборачивать ли содержимое диалога в собственную «стеклянную» рамку без системного
        /// заголовка (по умолчанию — да, как у главного окна). Окно автоматически обходится
        /// без неё, если использует стандартный системный заголовок (<see cref="SystemDecorations.Full"/>):
        /// иначе SystemDecorations.None + ExtendClientAreaToDecorationsHint + прозрачный фон
        /// конфликтуют с запрошенной системной рамкой и вызывают падение на Linux (issue #150).
        /// Конкретное окно может отключить обёртку и для безрамкового режима.
        /// </summary>
        protected virtual bool UseGlassChrome => SystemDecorations != SystemDecorations.Full;

        /// <summary>
        /// Радиус скругления «стеклянного» корня диалога (issue #126). В прозрачном
        /// режиме углы скруглены общим радиусом содержимого: вне скругления фон
        /// прозрачный, поэтому «белых треугольников» за рамкой нет. В непрозрачном
        /// режиме (X11 без композитора, виртуализация, системный заголовок)
        /// прозрачности нет, и скруглённая подложка оставляла бы в углах
        /// непрозрачную заливку окна — там углы прямые (fallback «без скругления»,
        /// вариант 7OH «или убирать скругления»).
        /// </summary>
        private double GlassCornerRadius =>
            // Issue #195: общая константа радиуса содержимого с WPF
            // (WindowChromeHelper) и главным окном Avalonia. В непрозрачном режиме
            // (X11 без композитора, виртуализация, системный заголовок) углы прямые;
            // клип по скруглённому контуру — через общую политику
            // WindowContentRoundingPolicy.ShouldClipContent.
            ShouldRenderOpaque ? 0 : WindowSizeMath.DefaultContentCornerRadius;

        /// <summary>
        /// Показывать ли в собственном chrome (без системного заголовка) кнопку
        /// «Развернуть» (issue #324). По умолчанию выключено: обычные диалоги
        /// фиксированного размера в максимизации не нуждаются. Окна с изменяемым
        /// размером (например, «Серверы 1С») переопределяют на true. Со включённым
        /// системным заголовком кнопка не рисуется вовсе — там максимумация
        /// доступна средствами ОС, дублей нет.
        /// </summary>
        protected virtual bool SupportsMaximizeButton => false;

        protected override void OnClosed(EventArgs e)
        {
            ModalCloseTrace.Log($"OnClosed: окно {GetType().Name}");
            try
            {
                // Событие живёт у синглтона локализации, а обработчик это метод
                // экземпляра: без отписки закрытое окно оставалось бы достижимым.
                // Кисти темы отписывать не нужно, их привязку держит сам элемент.
                if (_languageSubscribed)
                {
                    LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;
                    _languageSubscribed = false;
                }

                // Подписки обёртки «стекла» на состояние окна и заголовок.
                _glassStateSub?.Dispose();
                _glassStateSub = null;
                _titleSub?.Dispose();
                _titleSub = null;
            }
            catch (Exception ex)
            {
                // Issue #94 (1.0.1.11): сбой в обработчиках Closed не должен оставлять
                // окно «полузакрытым» — исключение пишется в журнал с полным стеком
                // (у 7OH NRE при закрытии окна Свойств уходил только в терминал).
                LogWindowConstructionError(
                    $"Исключение при закрытии окна {GetType().Name} (OnClosed)", ex);
            }

            base.OnClosed(e);
        }

        /// <summary>
        /// Показывает окно модально (синхронно) относительно владельца и блокирует
        /// вызывающий поток до закрытия окна.
        /// </summary>
        /// <param name="owner">Окно-владелец (например, главное). Может быть null.</param>
        /// <returns>True, если пользователь подтвердил действие (DialogResult == true).</returns>
        public bool ShowDialogSync(Window? owner = null)
        {
            // Диагностика зависаний закрытия (issue #94): вход в синхронный показ —
            // по логу видно, что кадр вообще запущен и для какого окна.
            ModalCloseTrace.Log($"ShowDialogSync: вход, окно {GetType().Name}, owner={(owner is null ? "нет" : "задан")}");

            // Повторный вход при уже открытом окне недопустим: вложенный PushFrame
            // никогда бы не завершился, так как Closed не сработает повторно.
            if (IsVisible)
                return DialogResult;

            // Кадр вложенного цикла снимается не только по закрытию окна, но и по
            // его скрытию. Window.Hide() события Closed не даёт, а прячет окно вместе
            // с дочерними, а такое скрытие приходит со стороны, пока диалог открыт:
            // при настройке «после запуска базы уйти в трей» базу можно запустить
            // из меню трея, и главное окно спрячется вместе с диалогом
            // (MainWindow.Avalonia.cs, OnAfterLaunchRequested). Раньше кадр в этом
            // случае оставался крутиться навсегда, и приложение замирало целиком,
            // оставаясь живым процессом. Кадр пересоздаётся для запасного пути показа,
            // поэтому обработчики читают текущий, а не захваченный при подписке.
            // Результат прошлого сеанса не переносится в новый: окно можно показать
            // повторно, и неотвеченный диалог обязан вернуть отказ, а не прежнее «да».
            DialogResult = false;

            DispatcherFrame frame = new();
            var opened = false;
            var hiddenWithoutClose = false;
            var closed = false;

            void StopFrame() => frame.Continue = false;
            void OnOpened(object? sender, EventArgs e) => opened = true;
            void OnClosedHandler(object? sender, EventArgs e)
            {
                ModalCloseTrace.Log($"ShowDialogSync.OnClosed: окно {GetType().Name} — снимаю кадр");
                closed = true;
                StopFrame();
            }

            void OnVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property != IsVisibleProperty || !Equals(e.NewValue, false) || closed)
                    return;

                // Скрытое окно остаётся открытым для приложения: оно продолжает
                // числиться в списке окон, а при ShutdownMode.OnLastWindowClose это
                // держит процесс живым и не отпускает блокировку единственного
                // экземпляра. Поэтому скрытие доводится до закрытия, но уже после
                // выхода из кадра, чтобы не закрывать окно изнутри его же события.
                ModalCloseTrace.Log($"ShowDialogSync.OnVisibilityChanged: окно {GetType().Name} скрыто без закрытия — снимаю кадр");
                hiddenWithoutClose = true;
                StopFrame();
            }

            Opened += OnOpened;
            Closed += OnClosedHandler;
            PropertyChanged += OnVisibilityChanged;

            // Владелец пригоден только видимый и с измеренной геометрией. На Linux/X11
            // модальный показ относительно неотрисованного владельца (нулевая геометрия)
            // и центрирование по нему способны вызывать нативный abort при открытии
            // диалога (issue #168). С непригодным владельцем окно открываем по центру
            // экрана и без привязки модальности к окну.
            var validOwner = owner is { IsVisible: true } o && HasUsableBounds(o);

            try
            {
                if (validOwner)
                {
                    // validOwner гарантирует ненулевого владельца; оператор ! — только
                    // для анализатора nullability, чтобы не давать ложное предупреждение.
                    WindowStartupLocation = WindowStartupLocation.CenterOwner;
                    _ = ShowDialog(owner!);
                }
                else
                {
                    WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    Show();
                }

                Dispatcher.UIThread.PushFrame(frame);
            }
            catch (Exception ex)
            {
                // Первый способ показа сорвался (нативный сбой Avalonia при открытии
                // диалога, раньше ронявший процесс abort-ом). Не даём окну молча
                // исчезнуть (issue #168: «не падает, но и не открывается»): пробуем
                // запасной путь — немодальный показ по центру экрана. Если и он падает,
                // снимаем кадр и прячем неоткрытое окно. Исключение логируем, чтобы по
                // журналу было видно, на чём именно рвётся показ безрамочного окна
                // (issue #177).
                LogWindowConstructionError("Не удалось открыть модальное окно первым способом", ex);
                frame.Continue = false;
                try
                {
                    // Запасному показу нужен свой кадр: прежний уже остановлен, и
                    // PushFrame на нём возвращается сразу, то есть окно закрывалось бы,
                    // едва открывшись, а результат диалога возвращался бы неспрошенным.
                    frame = new DispatcherFrame();
                    WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    if (!IsVisible)
                        Show();

                    // Ждать имеет смысл только когда окно действительно открылось.
                    // IsVisible этого не доказывает: показ выставляет его до разметки
                    // содержимого, и при исключении в разметке окно остаётся «видимым»,
                    // ни разу не появившись. Ожидание такого окна не закончится никогда.
                    if (opened)
                        Dispatcher.UIThread.PushFrame(frame);
                }
                catch (Exception fallbackEx)
                {
                    LogWindowConstructionError("Запасной показ модального окна тоже не удался", fallbackEx);
                    frame.Continue = false;
                    try { if (IsVisible) Hide(); } catch { /* ignore */ }
                }
            }
            finally
            {
                // Снимаем кадр при любом исходе: если ShowDialog/Show бросили исключение
                // до входа в цикл сообщений, кадр не должен зависнуть, а неоткрытое окно
                // прячем, чтобы повторное открытие не копило висящие окна.
                frame.Continue = false;
                try { if (IsVisible) Hide(); } catch { /* ignore */ }

                // Окно, спрятанное со стороны, закрываем: иначе оно остаётся
                // в списке окон приложения и держит процесс.
                if (hiddenWithoutClose && !closed)
                {
                    // Issue #94 (1.0.1.11): закрытие «скрытого без закрытия» окна
                    // трассируется — по логу видно, что «Отмена» доведена до конца,
                    // даже если Closed не пришёл во время кадра.
                    ModalCloseTrace.Log(
                        $"ShowDialogSync.finally: окно {GetType().Name} скрыто без закрытия — закрываю в finally");
                    try { Close(); }
                    catch (Exception ex)
                    {
                        ModalCloseTrace.Log(
                            $"ShowDialogSync.finally: окно {GetType().Name} — Close не удался: {ex.GetType().Name}: {ex.Message}");
                    }
                }

                // Подписки этого сеанса снимаются: окно может показываться повторно,
                // а обработчики держат кадр уже закончившегося показа.
                Opened -= OnOpened;
                Closed -= OnClosedHandler;
                PropertyChanged -= OnVisibilityChanged;
            }

            // Диагностика зависаний закрытия (issue #94): выход из кадра с причиной.
            // Если пользователь жалуется на зависание и этой записи в логе НЕТ — кадр
            // не завершился вовсе (Close не дошёл до Closed/IsVisible=false), и надо
            // смотреть, что случилось между «клик Отмена» и «OnClosed».
            ModalCloseTrace.Log(
                $"ShowDialogSync: выход, окно {GetType().Name}, closed={closed}, " +
                $"hiddenWithoutClose={hiddenWithoutClose}, DialogResult={DialogResult}, " +
                $"IsVisible={IsVisible}");

            return DialogResult;
        }

        /// <summary>
        /// Признак того, что окно имеет измеренную ненулевую геометрию и пригодно
        /// в качестве владельца модального диалога. На Linux/X11 центрирование по
        /// владельцу с нулевым размером и показ диалога поверх него могут давать
        /// нативный abort при открытии окна (issue #168).
        /// </summary>
        private static bool HasUsableBounds(Window w)
        {
            try
            {
                if (w.Bounds.Width > 0 && w.Bounds.Height > 0)
                    return true;
            }
            catch
            {
                // Bounds может быть недоступен у ещё не показанного окна.
            }
            // Явно заданная ширина/высота тоже считается пригодной геометрией.
            return w.Width > 0 && w.Height > 0;
        }

        /// <summary>
        /// Показывает окно модально (синхронно) без владельца.
        /// </summary>
        public bool ShowDialogSync() => ShowDialogSync(null);

        // ======================= «Стеклянная» обёртка содержимого =======================

        /// <summary>
        /// Каждый диалог строит своё содержимое, не задумываясь о рамке окна. Чтобы
        /// добавить «стеклянную» подложку, собственные кнопки окна и перетаскивание
        /// без правки восемнадцати окон, содержимое оборачивается здесь, в базе:
        /// первый установленный Control становится телом «стеклянного» контейнера
        /// с полосой заголовка (перетаскивание + свернуть/закрыть) поверх.
        /// </summary>
        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != ContentProperty || _wrappingContent)
            {
                return;
            }
            // Окна со стандартной системной рамкой обходятся без «стеклянной» обёртки:
            // прозрачная подложка и ExtendClientAreaToDecorationsHint в сочетании с ней
            // на Linux роняют приложение при открытии диалога (issue #150).
            if (!UseGlassChrome)
            {
                return;
            }
            if (change.GetNewValue<object?>() is Control inner)
            {
                _wrappingContent = true;
                try
                {
                    // Обёртка ставит Content второй раз, пока inner уже числится
                    // логическим ребёнком окна: при замене ContentControl снимает
                    // у него логического родителя, а inner к этому моменту лежит
                    // внутри нового Grid, и обход дерева обёртки падает с
                    // AttachedToLogicalTreeCore ... has no logical parent.
                    // Сброс в null отпускает inner заранее.
                    Content = null;
                    Content = BuildChrome(inner);
                }
                finally
                {
                    _wrappingContent = false;
                }
            }
        }

        /// <summary>
        /// Собирает «стеклянный» контейнер: скруглённый полупрозрачный корень, внутри —
        /// полоса заголовка с кнопками окна и тело диалога.
        /// </summary>
        private Control BuildChrome(Control inner)
        {
            var glass = new Border
            {
                // Радиус «стеклянного» корня — единая константа с WPF-слоем
                // (issue #126): рамка и содержимое скруглены одинаково, в том числе
                // на системах без скругления DWM (RDP/Windows 10). Без прозрачности
                // (непрозрачный режим) скругление не рисуем: иначе в углах остаётся
                // непрозрачная заливка окна — «белые треугольники» за рамкой.
                CornerRadius = new CornerRadius(GlassCornerRadius),
                ClipToBounds = true,
                // Видимая рамка окна (issue #273): даже без системных теней/эффектов
                // (терминал, виртуализация) окно остаётся различимым, а не сливается
                // с фоном рабочего стола за ним.
                BorderThickness = new Thickness(1)
            };
            // Видимость рамки (issue #126): на Linux/без системного ребра DWM контраст
            // рамки поднимается по WCAG до 3:1, иначе линия сливается с фоном.
            ApplyFrameVisual(glass);
            // Смена темы/схемы меняет и цвет рамки, и фон — пересчитываем контраст.
            ThemeBrushes.Observe(glass, "BorderColorBrush", _ => ApplyFrameVisual(glass));
            ApplyGlassBackground(glass);
            _glassRoot = glass;

            // Issue #195 п.2: ClipToBounds обрезает по прямоугольнику, а не по
            // скруглённому контуру, поэтому содержимое/фон могли выходить за рамку
            // в четырёх углах. Задаём явный скруглённый клип и обновляем его при
            // изменении размера окна.
            void UpdateGlassClip()
            {
                var size = glass.Bounds.Size;
                var radius = WindowState == WindowState.Maximized ? 0 : GlassCornerRadius;
                // Issue #195: скруглённый клип на самом внешнем непрозрачном слое окна
                // нужен, только пока рисуется собственное скругление (radius > 0) и окно
                // не развёрнуто. Единый предикат обеих платформ — то же решение, что у
                // главного окна и WPF (WindowChromeHelper).
                glass.Clip = WindowContentRoundingPolicy.ShouldClipContent(
                        radius, WindowState == WindowState.Maximized)
                    && size.Width > 0 && size.Height > 0
                        ? new RectangleGeometry(new Rect(size), radius, radius)
                        : null;
            }
            glass.SizeChanged += (_, _) => UpdateGlassClip();
            UpdateGlassClip();

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // Для окон с SizeToContent по высоте строка содержимого тоже Auto: звёздная
            // строка в окне, меряющемся по содержимому, могла бы схлопнуться или уехать.
            grid.RowDefinitions.Add(new RowDefinition
            {
                Height = SizeToContent == SizeToContent.Height || SizeToContent == SizeToContent.WidthAndHeight
                    ? GridLength.Auto
                    : GridLength.Star
            });

            var strip = BuildTitleStrip();
            Grid.SetRow(strip, 0);
            Grid.SetRow(inner, 1);

            grid.Children.Add(strip);
            grid.Children.Add(inner);

            glass.Child = grid;

            // В развёрнутом виде скругление убираем: в углах окна не должно
            // просвечивать содержимое рабочего стола под рамкой соседних окон.
            _glassStateSub = this.GetObservable(WindowStateProperty)
                .Subscribe(new WindowStateObserver(() =>
                {
                    glass.CornerRadius = WindowState == WindowState.Maximized
                        ? new CornerRadius(0)
                        : new CornerRadius(GlassCornerRadius);
                    // В maximized-окне линия тени рамке не нужна (issue #126).
                    ApplyFrameVisual(glass);
                    // Issue #195 п.2: клип следует за скруглением (в maximized — прямой).
                    UpdateGlassClip();
                }));

            return glass;
        }

        /// <summary>
        /// Видимость рамки диалога (issue #126): на Linux (и в любой среде без
        /// системного ребра/тени DWM) цвет рамки поднимается по WCAG до контраста
        /// ≥ 3:1 к фону содержимого. Иначе #E2E8F0 на #F1F5F9 (светлая тема) даёт
        /// ~1.13:1 — линия физически есть, но невидима. Решение принимает общая
        /// чистая политика <see cref="WindowFramePolicy.Resolve"/> (паритет с WPF).
        /// </summary>
        private void ApplyFrameVisual(Border glass)
        {
            var visual = WindowFramePolicy.Resolve(new WindowFrameInputs(
                // Avalonia/Linux: DWM отсутствует, системного ребра нет — усиливаем.
                CompositionEnabled: false,
                OsRoundsWindows: false,
                DwmStateKnown: false,
                DwmRounded: false,
                Maximized: WindowState == WindowState.Maximized,
                RemoteSession: RemoteSessionDetector.IsRemoteSession(),
                DpiScale: 1.0));

            if (visual.StrengthenContrast)
            {
                var frameColor = ThemeFrameColor("BorderColorBrush", "#E2E8F0");
                var backgroundColor = ThemeFrameColor("ContentBackgroundColorBrush", "#F1F5F9");
                var strengthened = WindowFramePolicy.EnsureContrast(
                    frameColor, backgroundColor, WindowFramePolicy.MinContrastRatio);
                glass.BorderBrush = new SolidColorBrush(
                    Color.FromRgb(strengthened.R, strengthened.G, strengthened.B));
            }
            else
            {
                // Системное ребро есть (например, будущий Windows-бэкенд Avalonia):
                // рамка перекрашивается из темы, как раньше.
                ThemeBrushes.Bind(glass, Border.BorderBrushProperty, "BorderColorBrush");
            }

            glass.BorderThickness = new Thickness(visual.ThicknessDip);
        }

        /// <summary>Цвет кисти темы в платформо-независимый <see cref="WindowFrameColor"/>.</summary>
        private static WindowFrameColor ThemeFrameColor(string brushKey, string fallbackHex)
        {
            var brush = ThemeBrushes.Get(brushKey, fallbackHex);
            return brush is ISolidColorBrush solid
                ? new WindowFrameColor(solid.Color.R, solid.Color.G, solid.Color.B)
                : WindowFrameColor.FromHex(fallbackHex, new WindowFrameColor(0xE2, 0xE8, 0xF0));
        }

        /// <summary>
        /// Подписка стеклянного контейнера на кисть поверхности дочерних окон
        /// (<see cref="ChildWindowSurfacePolicy.BrushKey"/>). Issue #193: подложка
        /// непрозрачная (<see cref="ChildWindowSurfacePolicy.Alpha"/> = 255), иначе
        /// цвет диалога зависел от рабочего стола: <c>ContentBackgroundColor</c>
        /// с альфой <c>0xE8</c> поверх белого давал <c>#252C3D</c> вместо
        /// <c>#1E293B</c> у главного окна. В тёмной теме кисть равна
        /// <c>CardBackgroundColor</c>, в светлой — <c>ContentBackgroundColor</c>.
        /// Непрозрачность заодно исключает лишнюю компоновку кадра на X11 без
        /// композитора (issue #153).
        /// </summary>
        private void ApplyGlassBackground(Border glass)
        {
            const byte alpha = ChildWindowSurfacePolicy.Alpha;
            ThemeBrushes.Observe(glass, ChildWindowSurfacePolicy.BrushKey,
                brush => glass.Background = ThemeBrushes.WithAlpha(brush, alpha));
        }

        /// <summary>
        /// Полоса заголовка диалога: слева заголовок окна, справа собственные кнопки
        /// управления (свернуть, закрыть с красным выделением). Пустое место полосы
        /// таскает окно за собой (<see cref="BeginMoveDrag"/>).
        /// </summary>
        private Control BuildTitleStrip()
        {
            // Прозрачная заливка обязательна: Border без Background не участвует
            // в проверке попадания, нажатие уходит мимо и окно не таскается
            // (issue #177). Внешний вид от неё не меняется.
            // Высота полосы дочерних окон — отдельная метрика (issue #179, 1.0.1.133):
            // комфортная (40 DIP), в неё кнопка (34 DIP) вписана с запасом и
            // центрируется. Главное окно использует свою, более высокую метрику
            // (WPF MainWindow.xaml и Avalonia MainWindow.BuildTitleBar).
            var strip = new Border
            {
                Background = Brushes.Transparent,
                Height = UiMetrics.ChildTitleBarHeight
            };
            strip.PointerPressed += OnTitleStripPointerPressed;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                // Левый отступ — общая метрика полосы (issue #179), как в главном окне.
                Margin = new Thickness(UiMetrics.TitleBarLeftInset, 0, 0, 0),
                // Размер и насыщенность подписи — общие с главным окном (issue #179):
                // стиль шрифта шапок больше не расходится.
                FontSize = UiMetrics.TitleBarFontSize,
                FontWeight = FontWeight.SemiBold,
                // Высота текста не задаётся локально: подпись центрируется в полосе,
                // как в главном окне (issue #179). Локальные 30 DIP расходились с
                // метрикой полосы и обрезали заголовок в компактном режиме.
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            ThemeBrushes.Bind(title, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
            // Заголовок следует за свойством окна (в т.ч. за привязкой {loc:Loc ...}).
            _titleSub = title.Bind(TextBlock.TextProperty, this.GetObservable(TitleProperty));

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                // Промежуток между кнопками — общая метрика (issue #179, уточнение
                // 7OH 1.0.1.136): тот же, что у главного окна (0 — вплотную).
                // Прежний локальный зазор в 2 DIP делал его шире, чем на главной.
                Spacing = UiMetrics.WindowButtonSpacing,
                VerticalAlignment = VerticalAlignment.Center,
                // Issue #237: компактный отступ справа (4 DIP), чтобы кнопка закрытия
                // не отъезжала далеко от правого края окна.
                Margin = new Thickness(0, 0, 4, 0)
            };

            if (SupportsMaximizeButton)
            {
                var maximize = new DialogWindowControlButton(DialogWindowControlKind.Maximize);
                // Подсказка меняется вместе с состоянием окна: развернуть ↔ свернуть в окно.
                void UpdateMaximizeTooltip() => ToolTip.SetTip(maximize,
                    WindowState == WindowState.Maximized
                        ? LocalizationManager.T("Window.RestoreInWindow")
                        : LocalizationManager.T("Window.Maximize"));
                UpdateMaximizeTooltip();
                UiAutomation.SetNameFromTip(maximize);
                this.GetObservable(WindowStateProperty)
                    .Subscribe(new WindowStateObserver(UpdateMaximizeTooltip));
                maximize.Click += (_, _) => WindowState = WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
                buttons.Children.Add(maximize);
            }

            var minimize = new DialogWindowControlButton(DialogWindowControlKind.Minimize);
            ToolTip.SetTip(minimize, LocalizationManager.T("Window.Minimize"));
            UiAutomation.SetNameFromTip(minimize);
            minimize.Click += (_, _) => WindowState = WindowState.Minimized;
            buttons.Children.Add(minimize);

            var close = new DialogWindowControlButton(DialogWindowControlKind.Close);
            ToolTip.SetTip(close, LocalizationManager.T("Common.Close"));
            UiAutomation.SetNameFromTip(close);
            close.Click += (_, _) =>
            {
                ModalCloseTrace.Log($"Кнопка окна «Закрыть».Click: окно {GetType().Name} — Close()");
                Close();
            };
            buttons.Children.Add(close);

            Grid.SetColumn(title, 0);
            Grid.SetColumn(buttons, 1);
            grid.Children.Add(title);
            grid.Children.Add(buttons);

            strip.Child = grid;
            return strip;
        }

        /// <summary>
        /// Перетаскивание окна за полосу заголовка. Кнопки, поля и прочие
        /// интерактивные элементы движение не начинают — только пустое место полосы.
        /// </summary>
        private void OnTitleStripPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;
            if (WindowState == WindowState.Maximized)
                return;
            if (IsInteractiveSource(e.Source))
                return;
            BeginMoveDrag(e);
        }

        /// <summary>true, если источник нажатия — интерактивный элемент полосы заголовка.</summary>
        private static bool IsInteractiveSource(object? source)
        {
            var node = source as Visual;
            while (node is not null)
            {
                if (node is Button or ToggleButton or TextBox or HelpLink)
                    return true;
                node = node.GetVisualParent();
            }
            return false;
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            // Issue #179: платформенный handle диалога уже создан — применяем цвета
            // системного заголовка из темы до первой отрисовки и снимаем гейтинг
            // прозрачности первого кадра (на Linux метод no-op, тёмный caption
            // зависит от DE).
            AvaloniaWindowCaptionTheme.ApplyAndReveal(this);
            // Без системной рамки изменение размера рисуем сами — невидимые зоны по
            // краям и углам. Только для изменяемых окон: у фиксированных ресайза нет.
            if (CanResize && !_resizeZonesAdded && _glassRoot?.Child is Grid grid)
            {
                AddResizeZones(grid);
                _resizeZonesAdded = true;
            }

            // На Linux/X11 окно после показа не всегда сразу получает клавиатурный
            // фокус, пока пользователь не кликнул по какому-нибудь элементу (issue #226):
            // Esc, нажатый сразу после открытия, уходил в главное окно или в никуда,
            // а кнопка «Отмена» (IsCancel) срабатывала только после получения фокуса.
            // Запрашиваем активацию/фокус окна при каждом открытии, чтобы Esc
            // обрабатывался самим диалогом (см. OnKeyDown) с первого нажатия и при
            // повторном открытии, а не был «одноразовым». Активация выставляется через
            // Dispatcher, чтобы не делать её изнутри события показа окна. Флаг IsActive
            // при этом становится истинным, и главное окно по Esc не уходит в трей
            // (MainWindow.Avalonia.cs, HasOpenModalDialog).
            Dispatcher.UIThread.Post(Activate, DispatcherPriority.Input);
        }

        /// <summary>
        /// Esc закрывает активный модальный диалог (issue #226). Обработка живёт на
        /// уровне самой базы, чтобы диалог закрывался сам, а не полагался на главное
        /// окно (которое при открытом диалоге по Esc лишь уходит в трей, см.
        /// MainWindow.Avalonia.cs). Не перехватываем Esc, если его уже обработал
        /// вложенный элемент и пометил событие обработанным: редактируемый ComboBox
        /// с раскрытым списком и HotkeyBox отменяют по Esc свой ввод — такое закрывать
        /// диалог не должно. Закрытие равносильно нажатию «Отмена»: положительный
        /// результат (<see cref="DialogResult"/>) не выставляется.
        /// </summary>
        /// <summary>
        /// Туннельный (Preview) обработчик ESC в диалоге (issue #270). Срабатывает раньше
        /// всплывающего <see cref="OnKeyDown"/> и до дочерних контролов/кнопки IsCancel: первый
        /// ESC закрывает открытые подсказки/пользовательские Popup/контекстные меню через общий
        /// механизм <see cref="ToolTipCloserAvalonia.CloseAll"/> и помечает событие обработанным —
        /// сам диалог на этом ESC не закрывается. Если открытых элементов нет — событие не
        /// трогаем, и второй ESC штатно закрывает диалог через <see cref="OnKeyDown"/>.
        /// </summary>
        private void OnPreviewKeyDownCloseToolTips(object? sender, KeyEventArgs e)
        {
            if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None)
                return;

            // ESC — принудительное закрытие: повторное открытие подавляется на текущий цикл,
            // чтобы подсказка не «мигнула» под курсором (issue #131).
            if (ToolTipCloserAvalonia.CloseAll(suppressReopen: true))
            {
                ToolTipCloserAvalonia.TraceLog($"ModalWindowBase.OnPreviewKeyDownCloseToolTips: первый ESC закрыл подсказки, окно {GetType().Name}");
                e.Handled = true;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && !e.Handled)
            {
                // Первый ESC закрывает открытые всплывающие подсказки (issue #270), а не само окно.
                // Раньше в модальных окнах (в первую очередь в настройках) ESC закрывал всё окно
                // целиком, хотя подсказок там могло быть открыто больше двух. Здесь — общий путь
                // для всех диалогов через ToolTipCloserAvalonia.CloseAll: сначала прячем тултипы
                // (и пользовательские Popup/контекстные меню), повторный ESC уже закрывает окно.
                // Инвариант «сначала подсказка, потом окно» тот же, что в issue #261 для главного
                // окна. На туннельной фазе (OnPreviewKeyDownCloseToolTips) подсказки уже закрыты,
                // поэтому сюда обычно приходит только повторный ESC.
                if (ToolTipCloserAvalonia.CloseAll(suppressReopen: true))
                {
                    ToolTipCloserAvalonia.TraceLog($"ModalWindowBase.OnKeyDown: ESC закрыл подсказки в окне {GetType().Name}");
                    e.Handled = true;
                    return;
                }
                // Issue #160: закрываем только самый верхний диалог. Если ESC пришёл в
                // родителя (фокус на Linux/X11 остался в нём), родитель не закрывается —
                // закрывается открытый поверх него дочерний диалог (см. CloseOnEscape).
                CloseOnEscape();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        /// <summary>
        /// Issue #160 (1.0.1.120): Esc закрывает только самый верхний диалог.
        /// Если у этого окна открыт дочерний диалог (например, «Настройки» → редактор
        /// структуры меню), закрывать нужно именно его: на Linux/X11 клавиатурный фокус
        /// после показа вложенного окна иногда остаётся в родителе, и Esc приходит в
        /// родительский <see cref="OnKeyDown"/>. Прежний безусловный
        /// <see cref="CloseAsCancel"/> закрывал родителя, а вместе с ним (как владельцем) —
        /// и все дочерние окна: один Esc закрывал сразу несколько окон (issue #160).
        /// Теперь родитель остаётся открытым, а закрывается только верхний вложенный
        /// диалог; если вложенных нет — окно закрывается как «Отмена».
        /// </summary>
        internal void CloseOnEscape()
        {
            if (FindTopmostOwnedDialog(this) is { } child)
            {
                ModalCloseTrace.Log(
                    $"CloseOnEscape: окно {GetType().Name} — Esc при открытом дочернем окне " +
                    $"{child.GetType().Name}, закрываю только его");
                if (child is ModalWindowBase modalChild)
                    modalChild.CloseOnEscape();
                else
                    child.Close();
                return;
            }

            CloseAsCancel();
        }

        /// <summary>
        /// Самый верхний по Z-порядку видимый диалог, вложенный в
        /// <paramref name="ancestor"/> по цепочке <see cref="Window.Owner"/>;
        /// <c>null</c>, если вложенных окон нет. Z-порядок берём у платформы
        /// (<see cref="Window.SortWindowsByZOrder"/>), а не порядок открытия.
        /// </summary>
        internal static Window? FindTopmostOwnedDialog(Window ancestor)
        {
            if (Avalonia.Application.Current?.ApplicationLifetime
                    is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                return null;

            var candidates = new List<Window>();
            foreach (var window in desktop.Windows)
            {
                if (ReferenceEquals(window, ancestor) || !window.IsVisible)
                    continue;
                if (IsOwnedBy(window, ancestor))
                    candidates.Add(window);
            }

            if (candidates.Count == 0)
                return null;

            var ordered = candidates.ToArray();
            Window.SortWindowsByZOrder(ordered);
            return ordered[ordered.Length - 1];
        }

        /// <summary>
        /// true, если <paramref name="window"/> вложено в <paramref name="ancestor"/>
        /// (непосредственный владелец или владелец владельца и т.д.).
        /// </summary>
        private static bool IsOwnedBy(Window window, Window ancestor)
        {
            var current = window.Owner;
            // Защита от гипотетического цикла в цепочке владельцев.
            for (var depth = 0; current is not null && depth < 64; depth++)
            {
                if (ReferenceEquals(current, ancestor))
                    return true;
                current = current.Owner;
            }
            return false;
        }

        /// <summary>
        /// Закрывает диалог так же, как кнопка «Отмена»: без положительного
        /// результата. Вызывается из <see cref="CloseOnEscape"/> и из главного окна,
        /// когда Esc пришёл туда (см. MainWindow.Avalonia.Hotkeys.cs, OnWindowKeyDown).
        /// </summary>
        internal void CloseAsCancel()
        {
            ModalCloseTrace.Log($"CloseAsCancel: окно {GetType().Name} (Esc)");
            DialogResult = false;
            Close();
        }

        /// <summary>
        /// Диагностика пути закрытия (issue #94): начало штатного закрытия окна.
        /// Если событие Closing пришло, а OnClosed — нет, значит закрытие было
        /// отменено или прервано между началом и завершением.
        /// </summary>
        protected override void OnClosing(WindowClosingEventArgs e)
        {
            ModalCloseTrace.Log($"OnClosing: окно {GetType().Name}, Cancel={e.Cancel}");
            try
            {
                base.OnClosing(e);
            }
            catch (Exception ex)
            {
                // Issue #94 (1.0.1.11): исключение внутри цепочки Closing (у 7OH —
                // NullReferenceException на вкладке «Идентификатор») обрывало закрытие:
                // окно оставалось «полуживым» (скрыто без Closed) и повторные «Отмена»
                // ничего не делали. Теперь исключение не теряется — пишется в журнал
                // с полным стеком, а окно получает шанс закрыться дальше по кадру.
                LogWindowConstructionError(
                    $"Исключение при закрытии окна {GetType().Name} (OnClosing)", ex);
                ModalCloseTrace.Log(
                    $"OnClosing: окно {GetType().Name} — исключение {ex.GetType().Name}: {ex.Message}");
                // Issue #158 (1.0.1.121): исключение больше НЕ пробрасывается. Повторный
                // throw из OnClosing отменял закрытие и окно «залипало» на экране
                // (у 7OH — редактор «Мои программы» после ошибки сохранения).
                // Ошибка уже в журнале; закрытие продолжаем штатно.
                e.Cancel = false;
            }
            ModalCloseTrace.Log($"OnClosing: окно {GetType().Name}, после base — Cancel={e.Cancel}");
        }

        /// <summary>
        /// Невидимые зоны изменения размера по краям и углам окна (системной рамки
        /// больше нет): нажатие в такой зоне вызывает BeginResizeDrag нужного края.
        /// </summary>
        private void AddResizeZones(Grid root)
        {
            const double edgeThickness = 6;
            const double cornerSize = 12;

            var overlay = new Grid();
            Grid.SetRowSpan(overlay, root.RowDefinitions.Count);
            overlay.ZIndex = 2000;

            AddResizeZone(overlay, WindowEdge.NorthWest, HorizontalAlignment.Left, VerticalAlignment.Top,
                cornerSize, cornerSize, StandardCursorType.TopLeftCorner);
            AddResizeZone(overlay, WindowEdge.NorthEast, HorizontalAlignment.Right, VerticalAlignment.Top,
                cornerSize, cornerSize, StandardCursorType.TopRightCorner);
            AddResizeZone(overlay, WindowEdge.SouthWest, HorizontalAlignment.Left, VerticalAlignment.Bottom,
                cornerSize, cornerSize, StandardCursorType.BottomLeftCorner);
            AddResizeZone(overlay, WindowEdge.SouthEast, HorizontalAlignment.Right, VerticalAlignment.Bottom,
                cornerSize, cornerSize, StandardCursorType.BottomRightCorner);
            AddResizeZone(overlay, WindowEdge.North, HorizontalAlignment.Stretch, VerticalAlignment.Top,
                0, edgeThickness, StandardCursorType.SizeNorthSouth);
            AddResizeZone(overlay, WindowEdge.South, HorizontalAlignment.Stretch, VerticalAlignment.Bottom,
                0, edgeThickness, StandardCursorType.SizeNorthSouth);
            AddResizeZone(overlay, WindowEdge.West, HorizontalAlignment.Left, VerticalAlignment.Stretch,
                edgeThickness, 0, StandardCursorType.SizeWestEast);
            AddResizeZone(overlay, WindowEdge.East, HorizontalAlignment.Right, VerticalAlignment.Stretch,
                edgeThickness, 0, StandardCursorType.SizeWestEast);

            root.Children.Add(overlay);
        }

        private void AddResizeZone(Grid host, WindowEdge edge, HorizontalAlignment ha, VerticalAlignment va,
            double width, double height, StandardCursorType cursor)
        {
            var zone = new Border
            {
                HorizontalAlignment = ha,
                VerticalAlignment = va,
                Width = width > 0 ? width : double.NaN,
                Height = height > 0 ? height : double.NaN,
                // Прозрачная, но не null кисть: по ней всё равно идёт hit-test.
                Background = Brushes.Transparent,
                Cursor = new Cursor(cursor)
            };
            zone.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    BeginResizeDrag(edge, e);
            };
            // host это overlay, созданный как new Grid() без строк и колонок,
            // поэтому span из его счётчиков равен нулю, а Avalonia такой span
            // не принимает: ArgumentException прямо в OnOpened. Зона и без
            // привязок занимает единственную ячейку целиком.
            host.Children.Add(zone);
        }

        // ======================= Панель кнопок «Отмена»/«ОК» =======================

        /// <summary>
        /// Строит стандартный ряд кнопок «Отмена»/«ОК» с иконками и обработчиками.
        /// При нажатии «ОК» сначала выполняется <paramref name="onOk"/> (если задан),
        /// затем устанавливается <see cref="DialogResult"/> и окно закрывается.
        /// </summary>
        /// <param name="okText">Текст кнопки подтверждения. Если пуст/null — используется локализованный текст <c>Common.Ok</c>.</param>
        /// <param name="okWidth">Ширина кнопки подтверждения.</param>
        /// <param name="onOk">Необязательный обратный вызов при подтверждении (например, сохранить результат).</param>

        /// <summary>
        /// Строит правую панель кнопок «Отмена» и подтверждение, как в разметке WPF:
        /// отмена мягкой заливкой, подтверждение акцентом, зазор 8.
        /// </summary>
        /// <param name="okText">Подпись кнопки подтверждения; пусто означает «ОК».</param>
        /// <param name="okWidth">Ширина кнопки подтверждения.</param>
        /// <param name="onOk">Что выполнить перед закрытием с положительным результатом.</param>
        /// <param name="cancelWidth">Ширина кнопки отмены.</param>
        /// <param name="okIconKey">Ключ значка кнопки подтверждения.</param>
        /// <param name="okTextKey">
        /// Ключ подписи подтверждения вместо готовой строки: только так подпись
        /// переводится при смене языка.
        /// </param>
        protected StackPanel BuildButtons(string? okText = null, double okWidth = 130, Action? onOk = null,
            double cancelWidth = 110, string okIconKey = "IconOk", string? okTextKey = null)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8
            };

            // Порядок кнопок приведён к конвенции проекта (issue #98): главная
            // кнопка — слева, «Отмена» — справа (последней), как во всех остальных
            // окнах (см. комментарии к issue #56/#374: «отмена всегда в конце»).
            panel.Children.Add(BuildConfirmButton(okText, okWidth, onOk, okIconKey: okIconKey, okTextKey: okTextKey));
            panel.Children.Add(BuildCancelButton(cancelWidth));
            return panel;
        }

        /// <summary>
        /// Кнопка отмены. По умолчанию это основная кнопка с мягкой заливкой и
        /// основным цветом текста, как её задаёт разметка WPF в диалогах ввода;
        /// <paramref name="secondary"/> переключает её на стиль вторичной кнопки.
        /// </summary>
        /// <param name="width">Ширина кнопки.</param>
        /// <param name="secondary">Оформлять стилем вторичной кнопки.</param>
        /// <param name="minimumWidth">Ширина задаётся как минимальная, а не жёсткая.</param>
        protected Button BuildCancelButton(double width = 110, bool secondary = false, bool minimumWidth = false)
        {
            var caption = new TextBlock
            {
                Text = LocalizationManager.T("Common.Cancel"),
                VerticalAlignment = VerticalAlignment.Center
            };

            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        IconHelper.MakeIcon("IconClose", UiMetrics.IconControl, secondary ? "SecondaryButtonTextBrush" : "TextPrimaryBrush"),
                        caption
                    }
                },
                IsCancel = true,
                // Аудит UI P3a: «Отмена» — последняя в порядке табуляции.
                TabIndex = 1000
            };

            button.Styled(secondary ? ControlThemes.SecondaryButton : ControlThemes.ModernButton);
            if (!secondary)
            {
                Themes.ThemeBrushes.Bind(button, BackgroundProperty, "ItemHoverBrush");
                Themes.ThemeBrushes.Bind(button, ForegroundProperty, "TextPrimaryBrush");
            }

            SetButtonWidth(button, width, minimumWidth);
            button.Click += (_, _) =>
            {
                // Диагностика зависания «Отмена» (issue #94): клик получен — далее
                // должно прийти OnClosing и OnClosed (см. ModalCloseTrace).
                ModalCloseTrace.Log($"BuildCancelButton.Click: окно {GetType().Name} — Close()");
                ClearFocusBeforeClose();
                Close();
            };

            _lastCancelText = caption;
            EnsureLanguageSubscription();
            return button;
        }

        /// <summary>
        /// Кнопка подтверждения: акцентная заливка, значок и подпись, закрытие
        /// с положительным результатом.
        /// </summary>
        /// <param name="okText">Подпись; пусто означает «ОК».</param>
        /// <param name="width">Ширина кнопки.</param>
        /// <param name="onOk">Что выполнить перед закрытием.</param>
        /// <param name="minimumWidth">Ширина задаётся как минимальная, а не жёсткая.</param>
        /// <param name="okIconKey">Ключ значка.</param>
        /// <param name="okTextKey">Ключ подписи вместо готовой строки.</param>
        protected Button BuildConfirmButton(string? okText, double width = 130, Action? onOk = null,
            bool minimumWidth = false, string okIconKey = "IconOk", string? okTextKey = null)
        {
            var caption = new TextBlock
            {
                Text = okTextKey is { Length: > 0 } captionKey
                    ? LocalizationManager.T(captionKey)
                    : ResolveOkText(okText),
                VerticalAlignment = VerticalAlignment.Center
            };

            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        // Кнопка подтверждения акцентная: значок привязан к Foreground
                        // кнопки (TextOnAccentBrush) — совпадает с подписью и остаётся
                        // контрастным при наведении (issue #147, аудит UI P0-1).
                        IconHelper.MakeIconForButton(okIconKey, UiMetrics.IconControl),
                        caption
                    }
                },
                IsDefault = true,
                // Аудит UI P3a: кнопки диалога идут после полей формы.
                TabIndex = 900
            };

            button.Styled(ControlThemes.DialogConfirmButton);
            SetButtonWidth(button, width, minimumWidth);
            button.Click += (_, _) =>
            {
                onOk?.Invoke();
                DialogResult = true;
                Close();
            };

            _lastOkText = caption;
            _lastOkRaw = okText ?? "";
            _lastOkKey = okTextKey;
            EnsureLanguageSubscription();
            return button;
        }

        /// <summary>
        /// Кнопка подтверждения нижней панели диалога: акцентная ModernButton
        /// (заливка акцентом темы, значок и подпись — контрастный TextOnAccentBrush,
        /// единый контракт issue #26).
        /// </summary>
        /// <param name="textKey">Ключ локализации подписи.</param>
        /// <param name="iconKey">Ключ значка.</param>
        /// <param name="width">Ширина кнопки.</param>
        /// <param name="onOk">Что выполнить перед закрытием с положительным результатом.</param>
        /// <param name="height">Высота кнопки.</param>
        /// <param name="iconSize">Размер значка.</param>
        /// <param name="iconGap">Зазор между значком и подписью.</param>
        /// <param name="closeOnClick">
        /// Закрывать окно по нажатию. Ложь нужна окнам, где кнопка сначала
        /// проверяет введённое и закрывает окно сама.
        /// </param>
        protected Button BuildConfirmActionButton(string textKey, string iconKey, double width,
            Action? onOk = null, double height = 36, double iconSize = 16, double iconGap = 6,
            bool closeOnClick = true)
        {
            var caption = new TextBlock
            {
                Text = LocalizationManager.T(textKey),
                VerticalAlignment = VerticalAlignment.Center
            };

            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = iconGap,
                    Children =
                    {
                        // Issue #147: значок берёт Foreground кнопки (TextOnAccentBrush),
                        // поэтому не пропадает на AccentHoverBrush при наведении.
                        IconHelper.MakeIconForButton(iconKey, iconSize),
                        caption
                    }
                },
                // Аудит UI P1c: минимальная ширина вместо фиксированной (120..140),
                // чтобы длинные английские подписи не обрезались.
                MinWidth = Math.Max(width, 120),
                Height = height,
                IsDefault = true,
                // Аудит UI P3a: кнопки диалога идут после полей формы в порядке табуляции.
                TabIndex = 900
            };

            button.Styled(ControlThemes.DialogConfirmButton);
            if (closeOnClick)
            {
                button.Click += (_, _) =>
                {
                    onOk?.Invoke();
                    DialogResult = true;
                    Close();
                };
            }
            else if (onOk is not null)
            {
                button.Click += (_, _) => onOk();
            }

            _lastOkText = caption;
            _lastOkKey = textKey;
            EnsureLanguageSubscription();
            return button;
        }

        /// <summary>
        /// Кнопка отмены нижней панели диалога: вторичная SecondaryButton — фон
        /// карточки, контур и текст темы, единый контракт (issue #26).
        /// </summary>
        /// <param name="width">Ширина кнопки.</param>
        /// <param name="height">Высота кнопки.</param>
        /// <param name="iconSize">Размер значка.</param>
        /// <param name="iconGap">Зазор между значком и подписью.</param>
        protected Button BuildCancelActionButton(double width = 140, double height = 36,
            double iconSize = 16, double iconGap = 6)
        {
            var caption = new TextBlock
            {
                Text = LocalizationManager.T("Common.Cancel"),
                VerticalAlignment = VerticalAlignment.Center
            };

            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = iconGap,
                    Children =
                    {
                        // Issue #147: значок берёт Foreground кнопки (SecondaryButtonTextBrush),
                        // единый цвет с подписью «Отмена».
                        IconHelper.MakeIconForButton("IconClose", iconSize),
                        caption
                    }
                },
                // Аудит UI P1c: минимальная ширина вместо фиксированной.
                MinWidth = Math.Max(width, 120),
                Height = height,
                IsCancel = true,
                // Аудит UI P3a: «Отмена» — последняя в порядке табуляции.
                TabIndex = 1000
            };

            button.Styled(ControlThemes.DialogCancelButton);
            button.Click += (_, _) =>
            {
                // Диагностика зависания «Отмена» (issue #94): клик получен — далее
                // должно прийти OnClosing и OnClosed (см. ModalCloseTrace).
                ModalCloseTrace.Log($"BuildCancelActionButton.Click: окно {GetType().Name} — Close()");
                ClearFocusBeforeClose();
                Close();
            };

            _lastCancelText = caption;
            EnsureLanguageSubscription();
            return button;
        }

        /// <summary>
        /// Issue #94 (1.0.1.11): перед программным закрытием диалога фокус ввода
        /// переносится на само окно. Активный редактор/список на вкладке
        /// «Идентификатор» окна Свойств (у 7OH — после double-click по «Произвольным
        /// полям») держал фокус, и закрытие обрывалось «скрытием без Closed» — окно
        /// зависало. Сбой сброса фокуса закрытию не мешает (проглатывается).
        /// </summary>
        private void ClearFocusBeforeClose()
        {
            try
            {
                // Перенос фокуса на окно (TopLevel) — снимает фокус с редакторов
                // и списков; отдельного ClearFocus у IFocusManager не требуется.
                this.Focus();
            }
            catch
            {
                // Фокус не критичен для закрытия окна.
            }
        }

        /// <summary>
        /// Берёт на себя перевод подписи кнопки, которую окно собрало само.
        /// Без этого при смене языка переводится только «Отмена», и панель
        /// остаётся двуязычной.
        /// </summary>
        /// <param name="caption">Подпись кнопки подтверждения.</param>
        /// <param name="textKey">Ключ локализации этой подписи.</param>
        protected void RegisterConfirmCaption(TextBlock caption, string textKey)
        {
            _lastOkText = caption;
            _lastOkKey = textKey;
            EnsureLanguageSubscription();
        }

        private static void SetButtonWidth(Button button, double width, bool minimumWidth)
        {
            // Аудит UI P1c: у кнопок с текстом фиксированная ширина заменена
            // минимальной — английские подписи не обрезаются, а кнопка растёт
            // под содержимое. Параметр minimumWidth сохранён ради совместимости
            // вызовов: теперь ширина ВСЕГДА минимальная.
            _ = minimumWidth;
            button.MinWidth = Math.Max(width, 120);
        }

        /// <summary>
        /// Возвращает локализованный текст кнопки подтверждения.
        /// Пустое значение (null/пустая строка) интерпретируется как <c>Common.Ok</c>.
        /// </summary>
        private static string ResolveOkText(string? okText) =>
            string.IsNullOrEmpty(okText) ? LocalizationManager.T("Common.Ok") : okText;

        /// <summary>
        /// Включает подписку на смену языка. Вызывается сама для окон
        /// со стандартной панелью кнопок; окну, которое строит кнопки само,
        /// нужно вызвать её явно.
        /// </summary>
        protected void EnsureLanguageSubscription()
        {
            if (_languageSubscribed)
                return;
            _languageSubscribed = true;
            LocalizationManager.Instance.LanguageChanged += OnLanguageChanged;
        }

        protected virtual void OnLanguageChanged(object? sender, EventArgs e)
        {
            if (_lastCancelText is not null)
                _lastCancelText.Text = LocalizationManager.T("Common.Cancel");
            if (_lastOkText is not null)
                _lastOkText.Text = _lastOkKey is { Length: > 0 } key
                    ? LocalizationManager.T(key)
                    : ResolveOkText(_lastOkRaw);
        }

        /// <summary>Простой наблюдатель bool (для IsEnabled кнопки управления окном).</summary>
        private sealed class BoolObserver : IObserver<bool>
        {
            private readonly Action<bool> _action;
            public BoolObserver(Action<bool> action) => _action = action;
            public void OnCompleted() { }
            public void OnError(Exception error) { }
            public void OnNext(bool value) => _action(value);
        }

        /// <summary>Простой наблюдатель WindowState (для скругления при развороте).</summary>
        private sealed class WindowStateObserver : IObserver<WindowState>
        {
            private readonly Action _action;
            public WindowStateObserver(Action action) => _action = action;
            public void OnCompleted() { }
            public void OnError(Exception error) { }
            public void OnNext(WindowState value) => _action();
        }

        /// <summary>Простой наблюдатель Size (зажим размера к минимумам окна, issue #71).</summary>
        private sealed class SizeObserver : IObserver<Size>
        {
            private readonly Action<Size> _action;
            public SizeObserver(Action<Size> action) => _action = action;
            public void OnCompleted() { }
            public void OnError(Exception error) { }
            public void OnNext(Size value) => _action(value);
        }

        /// <summary>Вид кнопки управления окном диалога: свернуть, развернуть или закрыть.</summary>
        private enum DialogWindowControlKind { Minimize, Maximize, Close }

        /// <summary>
        /// Собственная кнопка управления окном диалога (свернуть/закрыть) в духе
        /// macOS/VSCode: скруглённая подложка, плавные переходы цвета и масштаба, значок
        /// Segoe Fluent-стиля. Параметры подложки (кисть наведения, скругление, размер)
        /// приходят из темы, как у кнопок главного окна (Задача 4). У кнопки «закрыть»
        /// красная подложка при наведении/нажатии и белый значок, как у главного окна.
        /// </summary>
        private sealed class DialogWindowControlButton : Button
        {
            // Запасной контур (черта в поле 24×24) — только если резолв активного
            // набора вернул null. Ключи IconMinimize/IconMaximize/IconClose есть
            // в базовом словаре Icons.axaml, поэтому в норме недостижимо (Задача 2).
            private const string MinimizeData = "M6,12 L18,12";

            // Диаметр подложки, ширина и высота кнопки диалога — только из общих
            // метрик (issue #179, 1.0.1.130), как у главного окна: локального числа
            // 26 здесь больше нет, поэтому кнопки диалогов не расходятся с главным
            // окном по геометрии.

            private readonly DialogWindowControlKind _kind;
            private readonly Avalonia.Controls.Shapes.Path _glyph;

            /// <summary>
            /// Ключ глифа в словарях иконок для резолва активного набора (Задача 2).
            /// </summary>
            private string GlyphKey => _kind switch
            {
                // Штриховые глифы кнопок окна (0.3.12.61) — отдельно от залитых иконок.
                DialogWindowControlKind.Close => "GlyphWindowClose",
                DialogWindowControlKind.Maximize => "GlyphWindowMaximize",
                _ => "GlyphWindowMinimize"
            };

            private IBrush _hoverBg = Brushes.Transparent;
            private IBrush _closeHoverBg = Brushes.Transparent;

            /// <summary>Кисть подложки «свернуть» (Задача 3): у macOS-«светофора» жёлтый круг.</summary>
            private IBrush _minimizeHoverBg = Brushes.Transparent;

            /// <summary>Кисть подложки «развернуть» (Задача 3): у macOS-«светофора» зелёный круг.</summary>
            private IBrush _maximizeHoverBg = Brushes.Transparent;

            private IBrush _pressedBg = Brushes.Transparent;
            private IBrush _baseGlyphBrush = Brushes.Transparent;
            private IBrush _accentBrush = Brushes.Transparent;
            private bool _hovered;
            private bool _pressed;
            private bool _focused;

            /// <summary>Скругление подложки из темы (как в главном окне).</summary>
            private double _cornerRadius = UiMetrics.WindowButtonCircleRadius;

            // Части шаблона: задаются при его применении, до этого null (ApplyState
            // вызывается и из конструктора, поэтому обращения защищены проверкой).
            private Border? _circle;
            private ScaleTransform? _circleScale;
            private ScaleTransform? _glyphScale;
            private Border? _focusRing;

            // Красная подложка кнопки «закрыть» при нажатии: алый при наведении приходит
            // из темы (WindowButtonCloseHoverBrush), нажатие — темнее. Значок на ней белый.
            private static readonly IBrush ClosePressedBrush = ThemeBrushes.Get("DangerPressedBrush", "#B91C1C"); // fallback

            // Тёмный значок «светофора» macOS (Задача 3): почти чёрный под курсором,
            // полупрозрачный в покое — как у настоящих кнопок macOS.
            private static readonly IBrush MacOsGlyphBrush = new SolidColorBrush(Color.Parse("#1F1F1F"));
            private static readonly IBrush MacOsGlyphRestBrush = new SolidColorBrush(Color.Parse("#661F1F1F"));

            /// <summary>Затемняет кисть «светофора» при нажатии (как у кнопок macOS).</summary>
            private static IBrush Darken(IBrush brush)
            {
                if (brush is SolidColorBrush scb)
                {
                    var c = scb.Color;
                    return new SolidColorBrush(Color.FromArgb(c.A,
                        (byte)(c.R * 0.8), (byte)(c.G * 0.8), (byte)(c.B * 0.8)));
                }
                return brush;
            }

            public DialogWindowControlButton(DialogWindowControlKind kind)
            {
                _kind = kind;

                // Ширина и высота — из общих метрик (issue #179, 1.0.1.130/133): как у
                // кнопок главного окна. Ширина не зависит от темы, высота кнопки меньше
                // высоты полосы заголовка, поэтому кнопка центрируется и не обрезается.
                Width = UiMetrics.WindowButtonWidth;
                Height = UiMetrics.WindowButtonHeight;
                Padding = new Thickness(0);
                HorizontalContentAlignment = HorizontalAlignment.Center;
                VerticalContentAlignment = VerticalAlignment.Center;
                Cursor = new Cursor(StandardCursorType.Hand);

                // Issue #194.1: кнопки заголовка диалога не должны получать
                // клавиатурный фокус — иначе Tab/Alt+Tab оставляли акцентное кольцо
                // на кнопке окна. Focusable=false убирает кнопку из цепочки фокуса,
                // FocusAdorner=null подавляет Fluent-рамку фокуса.
                Focusable = false;
                FocusAdorner = null;

                // Кастомный шаблон: круглая подложка + ContentPresenter (без Fluent-хрома).
                // Цвет подложки меняется плавно через BrushTransition, тактильные
                // отклики масштаба — через DoubleTransition на ScaleTransform.
                Theme = new ControlTheme(typeof(Button))
                {
                    Setters =
                    {
                        new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<DialogWindowControlButton>((_, _) =>
                        {
                            var diameter = UiMetrics.WindowButtonCircleDiameter;
                            // Скругление из темы (как в главном окне), ограничено половиной
                            // диаметра, чтобы подложка не выходила за свои границы.
                            var radius = Math.Min(_cornerRadius, UiMetrics.WindowButtonCircleRadius);

                            _circle = new Border
                            {
                                Width = diameter,
                                Height = diameter,
                                CornerRadius = new CornerRadius(radius),
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center
                            };
                            _circle[!Border.BackgroundProperty] = new TemplateBinding(TemplatedControl.BackgroundProperty);
                            UiMetrics.AddBrushTransition(_circle, background: true, border: false);

                            _circleScale = new ScaleTransform();
                            _circle.RenderTransform = _circleScale;
                            UiMetrics.AddScaleTransition(_circleScale, 90);

                            // Кольцо фокуса: тонкая акцентная обводка вокруг подложки.
                            _focusRing = new Border
                            {
                                Width = diameter,
                                Height = diameter,
                                CornerRadius = new CornerRadius(radius),
                                BorderThickness = new Thickness(1.5),
                                BorderBrush = Brushes.Transparent,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center,
                                IsHitTestVisible = false
                            };
                            UiMetrics.AddBrushTransition(_focusRing, background: false, border: true);

                            var presenter = new ContentPresenter();
                            presenter[!ContentPresenter.ContentProperty] = new TemplateBinding(ContentControl.ContentProperty);
                            presenter[!ContentPresenter.HorizontalContentAlignmentProperty] = new TemplateBinding(ContentControl.HorizontalContentAlignmentProperty);
                            presenter[!ContentPresenter.VerticalContentAlignmentProperty] = new TemplateBinding(ContentControl.VerticalContentAlignmentProperty);
                            presenter.HorizontalAlignment = HorizontalAlignment.Center;
                            presenter.VerticalAlignment = VerticalAlignment.Center;

                            _glyphScale = new ScaleTransform();
                            presenter.RenderTransform = _glyphScale;
                            UiMetrics.AddScaleTransition(_glyphScale, 110);

                            var root = new Grid();
                            root.Children.Add(_circle);
                            root.Children.Add(_focusRing);
                            root.Children.Add(presenter);
                            return root;
                        }))
                    }
                };

                // Issue #237: горизонтальная линия (height=0) при Stretch.Uniform в Avalonia
                // схлопывается в точку. Для Minimize рисуем чёткий 12px штрих без Uniform-сжатия.
                var isMinimize = _kind == DialogWindowControlKind.Minimize;
                _glyph = new Avalonia.Controls.Shapes.Path
                {
                    Width = isMinimize ? 12 : UiMetrics.WindowButtonGlyphSize,
                    Height = isMinimize ? 2 : UiMetrics.WindowButtonGlyphSize,
                    Stretch = isMinimize ? Stretch.None : Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    StrokeThickness = _kind is DialogWindowControlKind.Close or DialogWindowControlKind.Maximize ? 1.7 : 2.0,
                    StrokeLineCap = PenLineCap.Round,
                    StrokeJoin = PenLineJoin.Round,
                    Data = isMinimize
                        ? StreamGeometry.Parse("M0,1 L12,1")
                        : (IconHelper.Geometry(GlyphKey) ?? StreamGeometry.Parse(MinimizeData))
                };
                Content = _glyph;

                // Цвет значка и hover-подложка следуют теме. У кнопки «закрыть» цвет значка
                // храним отдельно: при красной подложке он перекрашивается в белый, а при
                // выходе курсора возвращается к теме (см. ApplyState).
                if (_kind == DialogWindowControlKind.Close)
                    ThemeBrushes.Observe(this, "TextPrimaryColorBrush", b => { _baseGlyphBrush = b; ApplyState(); });
                else
                    ThemeBrushes.Bind(_glyph, Avalonia.Controls.Shapes.Path.StrokeProperty, "TextPrimaryColorBrush");
                // Подложка наведения берётся не из схемы, а из стиля кнопок окна
                // (WindowButtonHoverBrush кладёт ThemeManager по WindowButtonStyle,
                // Задача 4), поэтому наблюдение ItemHoverBrush здесь не нужно.
                ThemeBrushes.Observe(this, "AccentPressedBrush", b => { _pressedBg = b; ApplyState(); });
                ThemeBrushes.Observe(this, "AccentBrush", b => { _accentBrush = b; ApplyState(); });

                PointerEntered += (_, _) => { _hovered = true; ApplyState(); };
                PointerExited += (_, _) => { _hovered = false; _pressed = false; ApplyState(); };
                PointerPressed += (_, _) => { _pressed = true; ApplyState(); };
                PointerReleased += (_, _) => { _pressed = false; ApplyState(); };
                PointerCaptureLost += (_, _) => { _pressed = false; ApplyState(); };
                this.GetObservable(IsEnabledProperty).Subscribe(new BoolObserver(_ => ApplyState()));
                this.GetObservable(IsKeyboardFocusWithinProperty).Subscribe(new BoolObserver(v => { _focused = v; ApplyState(); }));

                // Метрики стиля кнопок (кисти/радиус/размер) читаются из ресурсов темы
                // и обновляются при смене полноценной темы (ThemeManager.ApplyFullTheme).
                ApplyWindowButtonTheme();
                ThemeManager.ThemeChanged += OnThemeChanged;
            }

            /// <summary>
            /// Применяет метрики стиля кнопок окна (<see cref="WindowButtonThemeMetrics"/>):
            /// кисти наведения, размер кнопки и скругление подложки. Вызывается при создании
            /// кнопки и при смене полноценной темы.
            /// </summary>
            private void ApplyWindowButtonTheme()
            {
                var metrics = WindowButtonThemeMetrics.Current();
                _hoverBg = metrics.Hover;
                _closeHoverBg = metrics.CloseHover;
                _minimizeHoverBg = metrics.MinimizeHover;
                _maximizeHoverBg = metrics.MaximizeHover;
                _cornerRadius = metrics.CornerRadius;
                // Ширина — общая метрика (не из темы, issue #179/1.0.1.130), как у
                // главного окна.
                Width = UiMetrics.WindowButtonWidth;
                // Высота кнопки меньше высоты полосы (issue #179/1.0.1.133): кнопка
                // центрируется по вертикали и не обрезается; в компактном режиме —
                // компактная константа, а не общий масштаб 0.8.
                Height = UiMetrics.WindowButtonHeight;
                var radius = Math.Min(_cornerRadius, UiMetrics.WindowButtonCircleRadius);
                if (_circle is not null)
                    _circle.CornerRadius = new CornerRadius(radius);
                if (_focusRing is not null)
                    _focusRing.CornerRadius = new CornerRadius(radius);
                ApplyState();
            }

            /// <summary>Смена полноценной темы: перечитываем метрики и глиф кнопок окна.</summary>
            private void OnThemeChanged(object? sender, EventArgs e)
            {
                ApplyWindowButtonTheme();
                UpdateGlyph();
            }

            /// <summary>Пересобирает глиф кнопки по активному набору иконок (Задача 2).</summary>
            private void UpdateGlyph()
                => _glyph.Data = _kind == DialogWindowControlKind.Minimize
                    ? StreamGeometry.Parse("M0,1 L12,1")
                    : (IconHelper.Geometry(GlyphKey) ?? StreamGeometry.Parse(MinimizeData));

            /// <summary>Подписка на смену темы снимается вместе с выходом кнопки из дерева.</summary>
            protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
            {
                base.OnDetachedFromVisualTree(e);
                ThemeManager.ThemeChanged -= OnThemeChanged;
            }

            private void ApplyState()
            {
                if (!IsEnabled)
                {
                    Opacity = 0.55;
                    Background = Brushes.Transparent;
                    BorderBrush = Brushes.Transparent;
                    ApplyFeedback(disabled: true);
                    return;
                }

                Opacity = 1.0;
                BorderBrush = Brushes.Transparent;

                if (_kind == DialogWindowControlKind.Close)
                {
                    // Кнопка «закрыть»: красная подложка при наведении/нажатии (алый из темы),
                    // значок — белый.
                    var redActive = _pressed || _hovered;
                    Background = _pressed ? ClosePressedBrush : (_hovered ? _closeHoverBg : Brushes.Transparent);
                    _glyph.Stroke = redActive ? Brushes.White : _baseGlyphBrush;
                }
                else if (ThemeManager.CurrentWindowButtonStyle == WindowButtonStyle.MacOS)
                {
                    // «Светофор» macOS (Задача 3): круг всегда цветной — жёлтый у «свернуть»,
                    // зелёный у «развернуть»; значок тёмный, при нажатии круг темнеет.
                    var traffic = _kind == DialogWindowControlKind.Minimize ? _minimizeHoverBg : _maximizeHoverBg;
                    Background = _pressed ? Darken(traffic) : traffic;
                    _glyph.Stroke = _hovered || _pressed ? MacOsGlyphBrush : MacOsGlyphRestBrush;
                }
                else
                {
                    Background = _pressed ? _pressedBg : (_hovered ? _hoverBg : Brushes.Transparent);
                }

                // Кольцо фокуса: акцентная обводка для клавиатурной навигации.
                if (_focusRing is not null)
                    _focusRing.BorderBrush = _focused ? _accentBrush : Brushes.Transparent;

                ApplyFeedback(disabled: false);
            }

            /// <summary>
            /// Тактильные отклики масштабом: лёгкое увеличение значка при наведении,
            /// «пружинное» сжатие круга и значка при нажатии (см. WindowControlButton).
            /// </summary>
            private void ApplyFeedback(bool disabled)
            {
                if (_circleScale is not null)
                {
                    var c = disabled || _pressed ? 0.9 : 1.0;
                    _circleScale.ScaleX = c;
                    _circleScale.ScaleY = c;
                }
                if (_glyphScale is not null)
                {
                    var g = disabled ? 1.0 : _pressed ? 0.92 : _hovered ? 1.08 : 1.0;
                    _glyphScale.ScaleX = g;
                    _glyphScale.ScaleY = g;
                }
            }
        }
    }

    /// <summary>
    /// Диагностический трейс пути закрытия модальных окон Avalonia (issue #94):
    /// «клик Отмена → Close() → OnClosing → OnClosed → кадр снят». Гейт — переменная
    /// окружения <c>CM_MODAL_TRACE=1</c> (включается перед запуском тестовой сборки),
    /// лог — <c>/tmp/cm_modal_trace.log</c> (Path.GetTempPath(), уважает TMPDIR),
    /// формат тот же, что у ToolTipCloserAvalonia.TraceLog. Файл append-ится,
    /// поэтому собирает историю всех диалогов сеанса: на Linux-тестовом билде
    /// достаточно воспроизвести зависание и прислать лог.
    /// </summary>
    internal static class ModalCloseTrace
    {
        /// <summary>Гейт: трейс включён только при CM_MODAL_TRACE=1.</summary>
        private static readonly bool Enabled = string.Equals(
            Environment.GetEnvironmentVariable("CM_MODAL_TRACE"), "1", StringComparison.OrdinalIgnoreCase);

        /// <summary>Файл лога: /tmp/cm_modal_trace.log (или TMPDIR).</summary>
        private static readonly string Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "cm_modal_trace.log");

        private static readonly object Lock = new();

        /// <summary>Пишет строку в лог; при выключенном гейте — no-op, при ошибке — молчит.</summary>
        public static void Log(string message)
        {
            if (!Enabled)
                return;
            try
            {
                lock (Lock)
                {
                    File.AppendAllText(Path,
                        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
                }
            }
            catch
            {
                // Лог не должен влиять на поведение: любая ошибка записи игнорируется.
            }
        }
    }
}
#endif