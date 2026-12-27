#if WINDOWS
using System;
using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C
{
    /// <summary>
    /// Общий «стеклянный» стиль диалоговых окон (Windows/WPF): собственный WindowChrome
    /// без системных кнопок, полупрозрачная подложка цвета темы, системный acrylic/mica
    /// (или blur-behind), скруглённые углы DWM и собственные кнопки «свернуть/закрыть»
    /// (у закрытия — красное выделение). Стиль применяется централизованно ко всем окнам
    /// через <see cref="RegisterGlobalWindowStyling"/>, поэтому отдельные окна править
    /// не нужно: оформление навешивается единым кодом (главное окно, оформленное
    /// собственными средствами, пропускается).
    /// </summary>
    public static class WindowChromeHelper
    {
        /// <summary>Альфа полупрозрачной подложки «стекла» — 0xE8 (~91% непрозрачности).</summary>
        private const byte GlassBackgroundAlpha = 0xE8;

        /// <summary>
        /// Радиус скругления верхних углов полосы заголовка (в DIP), совпадает с радиусом
        /// скругления углов окна, который DWM применяет через DwmWindowCornerPreference
        /// на Windows 11. Если не совпадать с ним, прямоугольная акцентная полоса выходит
        /// за скруглённый клип окна, и в углах шапки просвечивает стеклянная подложка.
        /// </summary>
        private const double DwmCornerRadius = 8;

        /// <summary>
        /// Радиус собственного скругления содержимого окон (issue #126), общий с
        /// Avalonia-слоем. Применяется, когда состояние DWM неизвестно (RDP/Windows 10),
        /// но композиция включена: рамка повторяет скругление содержимого, а не
        /// остаётся квадратной вокруг скруглённых углов.
        /// </summary>
        private const double FrameContentCornerRadius = WindowSizeMath.DefaultContentCornerRadius;

        /// <summary>
        /// Issue #195-X7a (цикл 1.0.2.13): «запас невидимости» (<b>физические</b>
        /// пиксели), на который диаметр региона HWND МЕНЬШЕ дуги AA-рамки. Рамка и
        /// регион РАЗВЯЗАНЫ (радиус рамки = радиус политики, а не производный от
        /// диаметра региона), поэтому зазор двигает ТОЛЬКО регион.
        /// <para>
        /// Прежнее значение <c>5</c> (цикл 1.0.2.11, X5) делало радиус региона заметно
        /// меньше радиуса рамки, и из-за геометрии скруглённого угла (меньший радиус
        /// сохраняет БОЛЬШЕ площади у угла) кромка региона оказывалась <b>снаружи</b>
        /// дуги видимой рамки — в верхних углах за рамкой выглядывала непрозрачная
        /// подложка окна («цвет за границей», X7). Значение снижено до <c>1</c>:
        /// <c>R_региона ≈ R_рамки</c> (зазор ≈ 0.5 физического пикселя — субпиксельная
        /// полоса), инвариант <c>R_региона ≤ R_рамки</c> удержан, а жёсткая GDI-кромка
        /// не срезает внешнюю часть AA-штриха (риск X5 — регион не «резче» рамки).
        /// Остаточная субпиксельная полоса перекрывается утолщённой рамкой режима
        /// OwnRounded (<see cref="WindowFramePolicy"/>.<c>OwnRoundedFrameThicknessDip</c>).
        /// </para>
        /// </summary>
        private const int RegionArcInsetPixels = 1;

        // Issue #195-D (1.0.2.6): инсет штриха FrameStrokeInset убран — он сдвигал
        // внешний край рамки внутрь ~на 1 px («рамка на пиксель меньше» — E). Рамка
        // рисуется строго внутри формы без Margin (см. ApplyLayerCornerRadius).

        // DWMWA_SYSTEMBACKDROP_TYPE (38): 1 = None, 2 = Mica, 3 = Acrylic.
        private const int DwmSystemBackdropType = 38;
        private const int DwmBackdropNone = 1;
        private const int DwmBackdropAcrylic = 3;
        private const int DwmBackdropMica = 2;

        // DWMWA_WINDOW_CORNER_PREFERENCE (33): 1 = не скруглять, 2 = скруглять.
        private const int DwmWindowCornerPreference = 33;
        private const int DwmCornerRound = 2;
        private const int DwmCornerDoNotRound = 1;

        // DWMWA_WINDOW_CORNER_STATE (34): фактическое состояние скругления углов окна,
        // которое DWM применил к окну. 1 = DWMWCS_DO_NOT_ROUND (в том числе у
        // максимизированных окон), 2 = DWMWCS_ROUNDED. Читается для синхронизации
        // скругления видимой рамки с системным скруглением (issue #126).
        private const int DwmWindowCornerState = 34;
        private const int DwmStateDoNotRound = 1;
        private const int DwmStateRounded = 2;

        // Сообщения, после которых DWM может пересоздать скругление углов окна
        // (issue #126): смена системной темы/схемы и смена режима композиции
        // (включение/выключение Aero, вход/выход из RDP). Рамка не должна
        // «застревать» в прежнем радиусе — пересчитываем её без перезапуска.
        private const int WmThemeChanged = 0x031A;
        private const int WmDwmCompositionChanged = 0x031E;

        // Issue #179: активация/деактивация неклиентской области окна. При активации
        // дочернего окна DWM может вернуть светлый системный заголовок, поэтому
        // caption-атрибуты переустанавливаются и по этому сообщению.
        private const int WmNcActivate = 0x0086;

        // Issue #179 (1.0.1.141): калибровка неклиентской области и её отрисовка —
        // самые первые сообщения, на которых DWM собирает системный заголовок.
        // Пока окно ещё не видимо (первый показ), атрибуты переустанавливаются прямо
        // в WndProc: DWM получает их до того, как кадр с заголовком будет показан,
        // поэтому белой вспышки нет. После показа окна эти сообщения не трогаем —
        // лишние вызовы DWM на каждой перерисовке не нужны (issue #185).
        private const int WmNcCalcSize = 0x0083;
        private const int WmNcPaint = 0x0085;

        // WM_SIZE: регион окна (issue #126) задаётся в координатах HWND, поэтому
        // после изменения размера его нужно пересоздать — иначе углы обрежутся
        // по прежнему размеру окна.
        private const int WmSize = 0x0005;

        // Issue #206 «Заливка поплыла»: начало и конец интерактивного перетаскивания
        // размера окна. WM_ENTERSIZEMOVE — начало (регион применяем без перерисовки,
        // чтобы подложка не мерцала и не «скакала»); WM_EXITSIZEMOVE — конец
        // (финальный пересчёт с перерисовкой по фактическому состоянию окна).
        private const int WmEnterSizeMove = 0x0231;
        private const int WmExitSizeMove = 0x0232;

        // Задержка отложенного повтора пересчёта радиуса после показа окна:
        // один кадр (Dispatcher) закрывает обычный случай, ~200 мс — медленное
        // применение темы/композиции (холодный старт, RDP, виртуализация).
        private const int FrameCornerDeferredDelayMs = 200;

        // DWM_BB_ENABLE для DwmEnableBlurBehindWindow.
        private const int DwmBbEnable = 0x00000001;

        // Помечает окно оформленным, чтобы не оборачивать содержимое повторно.
        private static readonly DependencyProperty AppliedProperty =
            DependencyProperty.RegisterAttached(
                "Applied", typeof(bool), typeof(WindowChromeHelper), new PropertyMetadata(false));

        private static bool IsApplied(DependencyObject d) => (bool)d.GetValue(AppliedProperty);
        private static void MarkApplied(DependencyObject d) => d.SetValue(AppliedProperty, true);

        // Ссылки на элементы, скругление которых синхронизируется с системным
        // скруглением DWM (issue #126): видимый оверлей-рамка и полоса заголовка.
        // Хранятся как вложенные свойства, чтобы StateChanged-хук мог обновить
        // радиусы при максимизации/восстановлении окна без внешних словарей.
        private static readonly DependencyProperty FrameBorderProperty =
            DependencyProperty.RegisterAttached(
                "FrameBorder", typeof(Border), typeof(WindowChromeHelper), new PropertyMetadata(null));
        private static Border? GetFrameBorder(DependencyObject d) => (Border?)d.GetValue(FrameBorderProperty);
        private static void SetFrameBorder(DependencyObject d, Border? value) => d.SetValue(FrameBorderProperty, value);

        // Контейнер содержимого диалога (шапка + тело) со скруглением, совпадающим с
        // радиусом видимой рамки (issue #126): иначе при неизвестном DWM (RDP/Windows 10)
        // рамка скругляется по радиусу содержимого, а само содержимое остаётся
        // прямоугольным — «скруглённая рамка вокруг квадратных углов». Радиус и клип
        // синхронизируются в ApplyFrameCornerRadius вместе с рамкой.
        private static readonly DependencyProperty ContentBorderProperty =
            DependencyProperty.RegisterAttached(
                "ContentBorder", typeof(Border), typeof(WindowChromeHelper), new PropertyMetadata(null));
        private static Border? GetContentBorder(DependencyObject d) => (Border?)d.GetValue(ContentBorderProperty);
        private static void SetContentBorder(DependencyObject d, Border? value) => d.SetValue(ContentBorderProperty, value);

        // Корневой элемент содержимого окна, оформленного собственными средствами
        // (главное окно WPF: Apply/BuildChrome для него не вызываются). Клипуется по
        // скруглённому контуру тем же радиусом, что и видимая рамка (issue #195):
        // главное окно скругляется одинаково с дочерними на системах, где DWM не
        // скругляет окно (Windows 10/RDP, отключённое скругление). Регистрируется
        // методом AttachOwnContentRounding.
        private static readonly DependencyProperty ContentRootProperty =
            DependencyProperty.RegisterAttached(
                "ContentRoot", typeof(FrameworkElement), typeof(WindowChromeHelper), new PropertyMetadata(null));
        private static FrameworkElement? GetContentRoot(DependencyObject d) => (FrameworkElement?)d.GetValue(ContentRootProperty);
        private static void SetContentRoot(DependencyObject d, FrameworkElement? value) => d.SetValue(ContentRootProperty, value);

        private static readonly DependencyProperty TitleBarBorderProperty =
            DependencyProperty.RegisterAttached(
                "TitleBarBorder", typeof(Border), typeof(WindowChromeHelper), new PropertyMetadata(null));
        private static Border? GetTitleBarBorder(DependencyObject d) => (Border?)d.GetValue(TitleBarBorderProperty);
        private static void SetTitleBarBorder(DependencyObject d, Border? value) => d.SetValue(TitleBarBorderProperty, value);

        // Дополнительная полупрозрачная линия тени рядом с видимой рамкой (issue #126):
        // нужна только там, где DWM не рисует собственное ребро/тень (Windows 10/RDP,
        // выключенная композиция). Создаётся один раз на окно и хранится вложенным
        // свойством, чтобы не плодить оверлеи при каждом пересчёте.
        private static readonly DependencyProperty OuterShadowLineProperty =
            DependencyProperty.RegisterAttached(
                "OuterShadowLine", typeof(Border), typeof(WindowChromeHelper), new PropertyMetadata(null));
        private static Border? GetOuterShadowLine(DependencyObject d) => (Border?)d.GetValue(OuterShadowLineProperty);
        private static void SetOuterShadowLine(DependencyObject d, Border? value) => d.SetValue(OuterShadowLineProperty, value);

        // Состояние слежения за скруглением рамки конкретного окна (issue #126):
        // последний применённый радиус (чтобы не переустанавливать CornerRadius без
        // изменения — риск мерцания) и одноразовый таймер отложенного повтора после
        // показа окна. Хранится вложенным свойством: подписки/таймер умирают вместе
        // с окном, глобальных словарей нет.
        private static readonly DependencyProperty FrameTrackingProperty =
            DependencyProperty.RegisterAttached(
                "FrameTracking", typeof(FrameCornerTracking), typeof(WindowChromeHelper),
                new PropertyMetadata(null));

        private static FrameCornerTracking? GetFrameTracking(DependencyObject d)
            => (FrameCornerTracking?)d.GetValue(FrameTrackingProperty);
        private static void SetFrameTracking(DependencyObject d, FrameCornerTracking? value)
            => d.SetValue(FrameTrackingProperty, value);

        /// <summary>
        /// Состояние пересчёта радиуса рамки окна (issue #126): последний применённый
        /// радиус и таймер отложенного повтора. Не UI-элемент — только данные.
        /// </summary>
        private sealed class FrameCornerTracking
        {
            public double? LastRadius { get; set; }
            public bool Closed { get; set; }
            public DispatcherTimer? PendingTimer { get; set; }

            /// <summary>
            /// Последнее применённое визуальное решение рамки (issue #126): толщина,
            /// усиление контраста, линия тени. Нужно, чтобы не переустанавливать
            /// кисть/свойства на каждом Activated/DPI без реального изменения.
            /// </summary>
            public WindowFrameVisual? LastFrameVisual { get; set; }

            /// <summary>
            /// Фактические цвета рамки и фона, для которых посчитано последнее решение:
            /// при смене темы/схемы цвета меняются, и решение нужно пересчитать даже
            /// при том же самом наборе флагов.
            /// </summary>
            public (uint Frame, uint Background)? LastFrameColors { get; set; }

            /// <summary>Фактический контраст рамки к фону (для строки журнала frame-corner).</summary>
            public double? LastFrameContrast { get; set; }

            /// <summary>
            /// Скругление рисуем мы сами (policy=ContentRadius): фон окна должен быть
            /// прозрачным, а подложка темы — на контейнере содержимого (issue #126).
            /// Не зависит от успеха <c>SetWindowRgn</c>: если регион не сработал,
            /// прозрачный фон всё равно убирает «белые углы» (клип содержимого).
            /// </summary>
            public bool OwnRounding { get; set; }

            /// <summary>
            /// Issue #195: вызывается при смене режима скругления окна
            /// («своё скругление ↔ системное DWM»). Окно переключает подложку:
            /// при своём скруглении фон окна прозрачный, а самый внешний непрозрачный
            /// слой — непрозрачный (alpha 0xFF) и обрезан по скруглению; при системном
            /// (Windows 11 локально) — подложка полупрозрачная (acrylic сквозь неё).
            /// Иначе после входа/выхода из RDP подложка осталась бы в прежнем режиме.
            /// </summary>
            public Action? OnOwnRoundingChanged { get; set; }

            /// <summary>
            /// Регион окна (issue #126) применён: вне скругления фон окна прозрачный,
            /// а подложка темы лежит на контейнере содержимого. Нужно, чтобы не
            /// переключать фон зря и снимать регион только когда он реально был.
            /// </summary>
            public bool RegionApplied { get; set; }

            /// <summary>Последний применённый диаметр региона (физические пиксели).</summary>
            public int RegionDiameter { get; set; }

            /// <summary>Ширина окна, для которой построен регион (физические пиксели).</summary>
            public int RegionWidth { get; set; }

            /// <summary>Высота окна, для которой построен регион (физические пиксели).</summary>
            public int RegionHeight { get; set; }

            /// <summary>
            /// Issue #206: последнее вычисленное решение о регионе (Apply + диаметр в
            /// физических пикселях). Нужно, чтобы пересоздать регион на WM_SIZE
            /// СИНХРОННО, без повторного опроса DWM: диаметр берётся из единого расчёта
            /// <see cref="WindowSizeMath.ResolveWindowRegion"/> (общий источник радиуса
            /// с клипом/рамкой), формула не дублируется.
            /// </summary>
            public WindowSizeMath.WindowRegionResult LastRegion { get; set; }

            /// <summary>
            /// Issue #206: идёт интерактивное перетаскивание размера
            /// (WM_ENTERSIZEMOVE … WM_EXITSIZEMOVE). В этом режиме регион применяется
            /// без перерисовки (bRedraw=false) — иначе подложка мерцает/«скачет».
            /// </summary>
            public bool Resizing { get; set; }

            /// <summary>
            /// Issue #206: защита от реентерабельности синхронного пересчёта региона
            /// (WM_SIZE → SetWindowRgn → перерисовка). Повторный вход игнорируется,
            /// чтобы не зацикливать сообщение.
            /// </summary>
            public bool RegionUpdateInProgress { get; set; }

            /// <summary>
            /// Issue #195/#206 (1.0.2.2): синхронизация DWM-backdrop (<c>DWMSBT_NONE</c>)
            /// уже выполнена для текущего значения «своё скругление». На <c>WM_SIZE</c>
            /// во время ресайза не переустанавливаем атрибут DWM каждый кадр (дешёвая
            /// идемпотентная проверка). Обновляется в <see cref="ApplyFrameCornerRadius"/>
            /// и <see cref="EnsureDwmBackdropForbidden"/>.
            /// </summary>
            public bool? BackdropSyncedForOwnRounding { get; set; }

            /// <summary>
            /// Предупреждение «показанное окно, но DWM не сообщил состояние скругления»
            /// уже записано — повторно не спамим на каждом Activated/DPI.
            /// </summary>
            public bool WarnedUnknownState { get; set; }

            public void StopTimer()
            {
                try
                {
                    PendingTimer?.Stop();
                }
                catch
                {
                    // Таймер уже мог быть остановлен/освобождён — не критично.
                }
                PendingTimer = null;
            }
        }

        // ---- Вложенные свойства собственных кнопок управления окном (App.xaml) ----
        // Круглая «подложка» кнопок: шаблон WindowControlButton рисует три наложенных
        // круга (hover/press/фокус) и подставляет их кисти из этих свойств. Смена цвета
        // при наведении/нажатии анимируется прозрачностью слоёв, поэтому сами кисти
        // можно спокойно брать DynamicResource'ом из темы — переключение схемы не
        // «замораживает» значения в анимациях. Акцентные варианты стилей переопределяют
        // только эти свойства, не дублируя шаблон.
        public static readonly DependencyProperty HoverBrushProperty =
            DependencyProperty.RegisterAttached(
                "HoverBrush", typeof(Brush), typeof(WindowChromeHelper), new PropertyMetadata(null));
        public static void SetHoverBrush(DependencyObject element, Brush value) => element.SetValue(HoverBrushProperty, value);
        public static Brush GetHoverBrush(DependencyObject element) => (Brush)element.GetValue(HoverBrushProperty);

        public static readonly DependencyProperty PressedBrushProperty =
            DependencyProperty.RegisterAttached(
                "PressedBrush", typeof(Brush), typeof(WindowChromeHelper), new PropertyMetadata(null));
        public static void SetPressedBrush(DependencyObject element, Brush value) => element.SetValue(PressedBrushProperty, value);
        public static Brush GetPressedBrush(DependencyObject element) => (Brush)element.GetValue(PressedBrushProperty);

        /// <summary>Кисть кольца фокуса вокруг круга (акцентная в обычных темах, светлая на акцентной шапке).</summary>
        public static readonly DependencyProperty FocusBrushProperty =
            DependencyProperty.RegisterAttached(
                "FocusBrush", typeof(Brush), typeof(WindowChromeHelper), new PropertyMetadata(null));
        public static void SetFocusBrush(DependencyObject element, Brush value) => element.SetValue(FocusBrushProperty, value);
        public static Brush GetFocusBrush(DependencyObject element) => (Brush)element.GetValue(FocusBrushProperty);

        /// <summary>
        /// Вложенное свойство: при true у окна не рисуется кнопка «развернуть/восстановить»
        /// в собственной шапке, а системная максимизация (Win+Up, двойной клик по шапке)
        /// подавляется снятием WS_MAXIMIZEBOX (issue #3). Ресайз (CanResize/CanResizeWithGrip)
        /// сохраняется. Устанавливается окном в конструкторе до показа.
        /// </summary>
        public static readonly DependencyProperty SuppressMaximizeButtonProperty =
            DependencyProperty.RegisterAttached(
                "SuppressMaximizeButton", typeof(bool), typeof(WindowChromeHelper), new PropertyMetadata(false));
        public static void SetSuppressMaximizeButton(DependencyObject element, bool value) => element.SetValue(SuppressMaximizeButtonProperty, value);
        public static bool GetSuppressMaximizeButton(DependencyObject element) => (bool)element.GetValue(SuppressMaximizeButtonProperty);

        /// <summary>
        /// Вложенное свойство: рисовать ли видимую рамку окна (issue #126). По умолчанию
        /// true — все диалоговые окна, как и главное окно (issue #273, MainWindow.xaml),
        /// получают тонкую рамку цвета темы (DynamicResource BorderBrushColor), чтобы
        /// окно оставалось различимым на системах без системных теней/эффектов DWM
        /// (терминал, виртуализация, некоторые темы ОС). Специальные окна (полноэкранные,
        /// просмотрщики изображений и т.п.) могут отключить рамку, установив false
        /// в конструкторе до показа.
        /// </summary>
        public static readonly DependencyProperty ShowWindowFrameProperty =
            DependencyProperty.RegisterAttached(
                "ShowWindowFrame", typeof(bool), typeof(WindowChromeHelper), new PropertyMetadata(true));
        public static void SetShowWindowFrame(DependencyObject element, bool value) => element.SetValue(ShowWindowFrameProperty, value);
        public static bool GetShowWindowFrame(DependencyObject element) => (bool)element.GetValue(ShowWindowFrameProperty);

        /// <summary>
        /// Issue #179: включён ли ранний тёмный системный заголовок для окна.
        /// Стиль ставит true всем окнам приложения, поэтому caption-атрибуты DWM
        /// применяются на <c>SourceInitialized</c> — когда HWND уже создан, но окно
        /// ещё не видимо (WPF вызывает это событие из <c>CreateSourceWindow</c> до
        /// <c>ShowWindow</c>), и белой вспышки заголовка нет.
        /// <para>
        /// ВАЖНО (1.0.1.141): неявный стиль <c>TargetType="{x:Type Window}"</c> в
        /// <c>App.xaml</c> применяется ТОЛЬКО к экземплярам ровно типа
        /// <see cref="Window"/>: WPF ищет неявный стиль по <c>this.GetType()</c>
        /// (FrameworkElement.FindImplicitStyleResource), без обхода базовых типов.
        /// Поэтому для всех производных классов окон стили с этим вложенным
        /// свойством регистрируются программно в
        /// <see cref="RegisterGlobalWindowStyling"/> — иначе поведение не
        /// подключалось и заголовок применялся только на <c>Loaded</c> (после
        /// первого кадра) — это и была причина белой вспышки.
        /// </para>
        /// Для окон, собираемых кодом, то же делает <c>WpfUi.SetupWindow</c>.
        /// Обработчик идемпотентен: повторная установка значения ничего не дублирует.
        /// </summary>
        public static readonly DependencyProperty CaptionThemeEnabledProperty =
            DependencyProperty.RegisterAttached(
                "CaptionThemeEnabled", typeof(bool), typeof(WindowChromeHelper),
                new PropertyMetadata(false, OnCaptionThemeEnabledChanged));

        public static void SetCaptionThemeEnabled(DependencyObject element, bool value)
            => element.SetValue(CaptionThemeEnabledProperty, value);
        public static bool GetCaptionThemeEnabled(DependencyObject element)
            => (bool)element.GetValue(CaptionThemeEnabledProperty);

        private static void OnCaptionThemeEnabledChanged(
            DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Window window && e.NewValue is true)
                EnsureCaptionThemeApplied(window);
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        // Состояние композиции DWM (issue #126): при выключенных эффектах системного
        // скругления нет — рамка не должна скругляться «наугад».
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmIsCompositionEnabled(out bool pfEnabled);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref DwmBlurBehind pBlurBehind);

        // Issue #185: после смены состояния окна принудительно завершаем кадр DWM
        // и перерисовываем клиентскую область целиком — иначе под полупрозрачной
        // подложкой остаются участки, нарисованные до смены толщины стеклянной рамки.
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmFlush();

        [DllImport("user32.dll", PreserveSig = true)]
        private static extern bool RedrawWindow(IntPtr hwnd, IntPtr updateRect, IntPtr updateRgn, uint flags);

        private const uint RdwInvalidate = 0x0001;
        private const uint RdwErase = 0x0004;
        private const uint RdwFrame = 0x0400;
        private const uint RdwAllChildren = 0x0080;

        /// <summary>
        /// Issue #185: коалесценция обновлений рамки у дочерних окон — по одной
        /// очереди на окно (не создаёт утечек: ключ — само окно).
        /// </summary>
        private static readonly ConditionalWeakTable<Window, GlassFrameUpdateQueue> GlassFrameQueues = new();

        private static GlassFrameUpdateQueue GlassQueueFor(Window window)
            => GlassFrameQueues.GetValue(window, _ => new GlassFrameUpdateQueue());

        /// <summary>
        /// Issue #185: ставит обновление геометрии рамки в очередь окна. Повторные
        /// вызовы в пределах одного прохода диспетчера схлопываются; во время
        /// перехода состояния толщина стеклянной рамки не меняется.
        /// </summary>
        private static void RequestGlassFrameUpdate(Window window)
        {
            // Issue #185: при системной рамке WindowChrome нет — пересчитывать
            // геометрию стеклянной рамки нечего.
            if (!SystemTitleBarCompositionPolicy.UseGlassFrameCoalescing(UseSystemTitleBar))
                return;

            var queue = GlassQueueFor(window);
            if (!queue.TryBeginUpdate())
                return;

            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                queue.CompleteUpdate();
                UpdateGlassFrameForMaximize(window, queue.CanApplyGlassThickness);
            }), DispatcherPriority.Render);
        }

        /// <summary>
        /// Issue #185: принудительно обновляет композицию окна и всех дочерних
        /// элементов после завершения перехода состояния.
        /// </summary>
        public static void RefreshWindowComposition(Window window)
        {
            try
            {
                // Issue #185: при системной рамке WindowChrome нет — тяжёлый
                // RedrawWindow+DwmFlush не нужен, достаточно инвалидации.
                if (!SystemTitleBarCompositionPolicy.UseGlassFrameCoalescing(UseSystemTitleBar))
                {
                    window.InvalidateVisual();
                    return;
                }

                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero,
                        RdwInvalidate | RdwErase | RdwFrame | RdwAllChildren);
                    DwmFlush();
                }
                window.InvalidateVisual();
            }
            catch
            {
                // Обновление композиции — косметика: окно продолжает работать.
            }
        }

        /// <summary>
        /// Issue #185: завершает один кадр DWM без <c>RedrawWindow</c>. Используется
        /// в системном режиме, где WindowChrome снят: после перехода состояния
        /// достаточно одной инвалидации списка и одного <c>DwmFlush</c>.
        /// </summary>
        public static void FlushCompositionFrame()
        {
            try
            {
                DwmFlush();
            }
            catch
            {
                // Косметика: без DWM окно продолжает работать.
            }
        }

        // DWMWA_USE_IMMERSIVE_DARK_MODE: 20 — Windows 10 2004+/Windows 11,
        // 19 — ранние сборки Windows 10 (1809–1909). Issue #179.
        private const int DwmUseImmersiveDarkMode = 20;
        private const int DwmUseImmersiveDarkModeLegacy = 19;

        // Issue #179: цвета системного заголовка Windows 11 22000+.
        // 34 — DWMWA_BORDER_COLOR, 35 — DWMWA_CAPTION_COLOR, 36 — DWMWA_TEXT_COLOR.
        // Значение 34 совпадает с DwmWindowCornerState: DWMWA_WINDOW_CORNER_STATE
        // отдельного атрибута не имеет, а читается только у окон без системной рамки
        // (там caption-атрибуты не применяются), поэтому пути не конфликтуют.
        private const int DwmBorderColor = 34;
        private const int DwmCaptionColor = 35;
        private const int DwmTextColor = 36;

        /// <summary>Минимальная сборка Windows 11, где поддерживаются caption-цвета DWM.</summary>
        private const int Windows11Build = 22000;

        /// <summary>Ошибка DWM при установке caption-атрибутов уже записана в журнал.</summary>
        private static int _captionDwmErrorLogged;

        /// <summary>
        /// Окна, для которых уже установлен хук переустановки caption-атрибутов
        /// (issue #179). Ключ — само окно, поэтому подписка живёт вместе с ним.
        /// </summary>
        private static readonly ConditionalWeakTable<Window, CaptionHookState> CaptionHooks = new();

        private sealed class CaptionHookState
        {
            /// <summary>Подписка на <c>SourceInitialized</c> (раннее применение) выполнена.</summary>
            public bool SourceInitializedHooked { get; set; }

            /// <summary>Подписка на <c>Activated</c>/<c>StateChanged</c> выполнена.</summary>
            public bool WindowEventsHooked { get; set; }

            /// <summary>Хук сообщений DWM (<c>WM_THEMECHANGED</c> и др.) установлен.</summary>
            public bool MessageHookInstalled { get; set; }
        }

        /// <summary>
        /// Issue #179: подключает окно к раннему применению caption-темы и к
        /// переустановке при активации/смене состояния. Идемпотентно: повторный
        /// вызов для того же окна не дублирует подписки, а лишь применяет атрибуты,
        /// если HWND уже создан.
        /// <para>
        /// <c>SourceInitialized</c> — самый ранний момент, когда HWND уже существует,
        /// но окно ещё не видимо: DWM принимает атрибуты до первого показа, и белой
        /// вспышки системного заголовка дочерних окон нет. Переустановка на
        /// <c>Activated</c>/<c>StateChanged</c>/<c>WM_NCACTIVATE</c> не даёт заголовку
        /// «светлеть» при активации. Композиция при этом не пересоздаётся и
        /// <c>RedrawWindow</c> не вызывается — это ограничение issue #185.
        /// </para>
        /// </summary>
        public static void EnsureCaptionThemeApplied(Window window)
        {
            if (window is null)
                return;

            try
            {
                var state = CaptionHooks.GetValue(window, _ => new CaptionHookState());

                // Issue #179 (1.0.1.141): фон окна из темы до показа. У окон, собранных
                // кодом без WpfUi.SetupWindow, Background оставался системным белым до
                // применения стиля/темы — вторая часть «белой вспышки» дочерних окон.
                EnsureThemeBackground(window);

                // Раннее применение: HWND создан, окно ещё не показано.
                if (!state.SourceInitializedHooked)
                {
                    state.SourceInitializedHooked = true;
                    window.SourceInitialized += (_, _) => ApplySystemCaptionTheme(window);
                }

                // Активация/смена состояния: DWM может вернуть системный (светлый)
                // цвет заголовка — переустанавливаем атрибуты без пересоздания
                // композиции и без RedrawWindow (issue #185).
                if (!state.WindowEventsHooked)
                {
                    state.WindowEventsHooked = true;
                    window.Activated += (_, _) => ApplySystemCaptionTheme(window);
                    window.StateChanged += (_, _) => ApplySystemCaptionTheme(window);
                }

                // Окно могло уже получить HWND (кодовое окно после Show) —
                // применяем немедленно, не дожидаясь событий.
                if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
                    ApplySystemCaptionTheme(window);
            }
            catch
            {
                // Ранний заголовок — оформление: сбой не должен мешать открытию окна.
            }
        }

        /// <summary>
        /// Issue #179: включает/выключает тёмный системный заголовок окна средствами DWM
        /// и (на Windows 11 22000+) задаёт цвета заголовка, текста и рамки из темы.
        /// Применяется только к окнам с системной рамкой; при собственной шапке системного
        /// заголовка нет и атрибуты не трогаются. Ошибки DWM (старая Windows, отключённая
        /// композиция, RDP) не критичны: окно продолжает работать.
        /// </summary>
        public static void ApplySystemCaptionTheme(Window window)
        {
            try
            {
                if (!OperatingSystem.IsWindows())
                    return;

                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                // При собственной безрамковой шапке системного заголовка нет — не
                // переопределяем и не сбрасываем caption-атрибуты.
                if (!WindowCaptionTheme.ShouldApplyCaptionAttributes(UseSystemTitleBar))
                    return;

                // Issue #179: переустановка атрибутов после WM_THEMECHANGED /
                // WM_DWMCOMPOSITIONCHANGED — иначе DWM возвращает caption системный цвет,
                // и заголовок «плющит» после манипуляций с окном.
                EnsureCaptionThemeMessageHook(window, hwnd);

                bool dark = ThemeManager.CurrentTheme == ThemeManager.DarkThemeName;
                int size = sizeof(int);

                // DWMWA_USE_IMMERSIVE_DARK_MODE (20, fallback 19).
                int darkValue = WindowCaptionTheme.ResolveAttributeValue(
                    dark, systemFrameEnabled: UseSystemTitleBar);
                int hr = DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref darkValue, size);
                if (hr != 0)
                    hr = DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref darkValue, size);
                if (hr != 0)
                    LogCaptionDwmErrorOnce(window, hwnd, "immersive-dark-mode", hr);

                // Windows 11 22000+: цвета заголовка/текста/рамки из темы. На Windows 10
                // эти атрибуты не поддерживаются — DWM просто вернёт ошибку, которую
                // игнорируем (один раз пишем в журнал).
                if (Environment.OSVersion.Version.Build >= Windows11Build)
                {
                    ApplyCaptionColorAttribute(window, hwnd, DwmCaptionColor,
                        WindowCaptionTheme.ResolveCaptionColor(dark, systemFrameEnabled: true));
                    ApplyCaptionColorAttribute(window, hwnd, DwmTextColor,
                        WindowCaptionTheme.ResolveTextColor(dark, systemFrameEnabled: true));
                    ApplyCaptionColorAttribute(window, hwnd, DwmBorderColor,
                        WindowCaptionTheme.ResolveBorderColor(dark, systemFrameEnabled: true));
                }
            }
            catch
            {
                // Тёмный заголовок — оформление; при сбое остаётся системный цвет.
            }
        }

        private static void ApplyCaptionColorAttribute(
            Window window, IntPtr hwnd, int attribute, WindowCaptionColor color)
        {
            if (!color.HasValue)
                return;
            try
            {
                int value = unchecked((int)color.ToColorRef());
                int hr = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
                if (hr != 0)
                    LogCaptionDwmErrorOnce(window, hwnd, $"attribute-{attribute}", hr);
            }
            catch
            {
                // Цвет заголовка — косметика: окно продолжает работать.
            }
        }

        /// <summary>
        /// Issue #179: ставит на окно хук WM_THEMECHANGED / WM_DWMCOMPOSITIONCHANGED /
        /// WM_NCACTIVATE, после которых DWM может сбросить caption-атрибуты (в том числе
        /// вернуть светлый заголовок при активации окна). Идемпотентно: повторный вызов
        /// для того же окна не ставит второй хук.
        /// </summary>
        private static void EnsureCaptionThemeMessageHook(Window window, IntPtr hwnd)
        {
            if (CaptionHooks.TryGetValue(window, out var existing) && existing.MessageHookInstalled)
                return;

            try
            {
                var source = HwndSource.FromHwnd(hwnd);
                if (source is null)
                    return;
                source.AddHook((_, msg, _, _, ref handled) =>
                {
                    if (msg != WmThemeChanged && msg != WmDwmCompositionChanged &&
                        msg != WmNcActivate && msg != WmNcCalcSize && msg != WmNcPaint)
                        return IntPtr.Zero;
                    try
                    {
                        // Issue #179 (1.0.1.141): первый кадр. Пока окно не видимо
                        // (идёт первый показ), переустанавливаем атрибуты синхронно
                        // прямо в WndProc — DWM соберёт заголовок уже тёмным, без
                        // белой вспышки. После показа окна WM_NCCALCSIZE/WM_NCPAINT
                        // не трогаем: лишние вызовы DWM на каждой перерисовке не нужны.
                        if (msg == WmNcCalcSize || msg == WmNcPaint)
                        {
                            if (!IsWindowVisible(hwnd))
                                ApplySystemCaptionTheme(window);
                            return IntPtr.Zero;
                        }

                        // Не трогаем DWM внутри WndProc: переустановка — в UI-потоке
                        // после завершения обработки сообщения. Без RedrawWindow и
                        // DwmFlush — иначе возвращаются артефакты issue #185.
                        window.Dispatcher.BeginInvoke(DispatcherPriority.Background,
                            new Action(() => ApplySystemCaptionTheme(window)));
                    }
                    catch
                    {
                        // Окно закрывается — переустановка не нужна.
                    }
                    return IntPtr.Zero;
                });
                CaptionHooks.GetValue(window, _ => new CaptionHookState()).MessageHookInstalled = true;
            }
            catch
            {
                // Хук недоступен — останутся вызовы на Activated/StateChanged/смене темы.
            }
        }

        private static void LogCaptionDwmErrorOnce(
            Window window, IntPtr hwnd, string operation, int hresult)
        {
            if (Interlocked.Exchange(ref _captionDwmErrorLogged, 1) != 0)
                return;
            try
            {
                Log.Info(LogCategory.Themes,
                    $"caption-theme dwm-set {operation} window={window.GetType().Name} " +
                    $"hwnd=0x{hwnd.ToInt64():X} hr=0x{hresult:X8}");
            }
            catch
            {
                // Журнал недоступен — диагностика не критична.
            }
        }

        /// <summary>
        /// Issue #179: переставляет тёмный/светлый системный заголовок всем открытым
        /// окнам приложения (главное + дочерние) после смены темы.
        /// </summary>
        public static void ApplySystemCaptionThemeToAllWindows()
        {
            try
            {
                if (Application.Current?.Windows is null)
                    return;
                foreach (Window window in Application.Current.Windows)
                {
                    if (window is null)
                        continue;
                    try
                    {
                        // Окно могло быть создано, но ещё не загружено (SourceInitialized):
                        // HWND уже есть — атрибуты применять можно.
                        if (new WindowInteropHelper(window).Handle == IntPtr.Zero)
                            continue;
                        if (window is MainWindow || UseSystemTitleBar)
                            ApplySystemCaptionTheme(window);
                    }
                    catch
                    {
                        // Одно проблемное окно не мешает остальным.
                    }
                }
            }
            catch
            {
                // Смена темы не должна падать из-за оформления заголовка.
            }
        }

        // GWL_STYLE и флаги стилей окна для удаления системных кнопок заголовка.
        // WS_MAXIMIZEBOX в RemoveSystemCaptionButtons НЕ срезается — на нём держатся
        // Win+Up и штатная максимизация на рабочую область (issue #368).
        private const int GwlStyle = -16;
        private const int WsSysMenu = 0x00080000;
        private const int WsMinimizeBox = 0x00020000;
        private const int WsMaximizeBox = 0x00010000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        // Реальная видимость окна (WS_VISIBLE): до первого показа окно имеет HWND,
        // но ещё не видимо — состояние DWM в этот момент недостоверно (issue #126).
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        // Сеанс удалённого рабочего стола (RDP): общий детектор для WPF и Avalonia
        // (issue #195, уточнение 1.0.1.160; SM_REMOTESESSION). В удалённом сеансе DWM
        // окно не скругляет — скругление рисуем сами (регион HWND), а рамку усиливаем
        // по контрасту (issue #126). Значение попадает и в строку журнала frame-corner.
        private static bool IsRemoteSession() => RemoteSessionDetector.IsRemoteSession();

        // Флаги SetWindowPos для принудительной перерисовки рамки после смены стиля.
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpFrameChanged = 0x0020;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);

        // ---- Регион окна со скруглёнными углами (issue #126) ----
        // На Windows 10/RDP DWM не обрезает окно по скруглению: клип содержимого
        // обрезает только содержимое, а Window.Background заливал весь прямоугольник
        // HWND, и вне рамки оставались четыре треугольника фона темы («белые углы»).
        // Регион обрезает сам HWND по тому же радиусу, что и рамка/клип.
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateRoundRectRgn(
            int nLeftRect, int nTopRect, int nRightRect, int nBottomRect,
            int nWidthEllipse, int nHeightEllipse);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        private const int ComplexRegion = 3;

        [DllImport("user32.dll")]
        private static extern int GetWindowRgnBox(IntPtr hWnd, out RectLt lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RectLt lpRect);

        [StructLayout(LayoutKind.Sequential)]
        private struct DwmBlurBehind
        {
            public int dwFlags;
            public int fEnable;
            public IntPtr hRgnBlur;
            public int fTransitionOnMaximized;
        }

        // ---- WM_GETMINMAXINFO: максимизация строго на рабочую область (issue #368) ----

        private const int WmGetMinMaxInfo = 0x0024;

        // ---- Подавление максимизации (issue #3): WM_STYLECHANGING / WM_SYSCOMMAND ----
        // WM_STYLECHANGING: система собирается изменить стиль окна — снимаем WS_MAXIMIZEBOX
        // из предлагаемого стиля, чтобы максимизация не вернулась. WM_SYSCOMMAND/SC_MAXIMIZE:
        // команда разворота (Win+Up, системное меню) — игнорируется.
        private const int WmStyleChanging = 0x007C;
        private const int WmSysCommand = 0x0112;
        private const int ScMaximize = 0xF030;

        [StructLayout(LayoutKind.Sequential)]
        private struct StyleStruct
        {
            public int StyleOld;
            public int StyleNew;
        }

        /// <summary>MONITOR_DEFAULTTONEAREST — ближайший к окну монитор (если окно невидимо).</summary>
        private const uint MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct PointLt { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public PointLt Reserved;
            public PointLt MaxSize;
            public PointLt MaxPosition;
            public PointLt MinTrackSize;
            public PointLt MaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RectLt
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int CbSize;
            public RectLt RcMonitor;
            public RectLt RcWork;
            public int DwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

        /// <summary>
        /// Колбэк применения пользовательского шрифта интерфейса к окну (аудит UI
        /// 1.0.1.10, п. 1.9). Устанавливается из <c>App.OnStartup</c>: литералы
        /// <c>FontFamily="Segoe UI"</c> убраны из разметки окон, диалоги открываются
        /// с <c>FontSettings.FontFamily</c> из настроек, а не с фиксированным значением.
        /// </summary>
        public static Action<Window>? GlobalFontApplier { get; set; }

        /// <summary>
        /// Действующий режим оформления дочерних окон (issue #183): true — стандартная
        /// системная рамка Windows (оформление не навешивается), false — собственный
        /// безрамковый <c>WindowChrome</c> со «стеклянной» шапкой. Значение задаётся
        /// из <c>App.OnStartup</c> по настройке профиля и обновляется при сохранении
        /// настроек, поэтому диалоги, открытые после этого, используют новый режим.
        /// По умолчанию — системная рамка, как и у главного окна на Windows.
        /// </summary>
        public static bool UseSystemTitleBar { get; private set; } = SystemTitleBarPolicy.WindowsDefault;

        /// <summary>
        /// Задаёт режим оформления дочерних окон (issue #183). Идемпотентно; уже
        /// показанные окна не переоформляются — для них нужен перезапуск/повторное
        /// открытие, что соответствует поведению настройки.
        /// </summary>
        public static void ConfigureSystemTitleBar(bool useSystemTitleBar)
        {
            UseSystemTitleBar = useSystemTitleBar;
        }

        /// <summary>
        /// Регистрирует обработчик класса <c>Window.Loaded</c>, который применяет
        /// «стеклянный» стиль ко всем окнам приложения, и стили раннего применения
        /// caption-темы для всех типов окон. Вызывается один раз из
        /// <c>App.OnStartup</c> до показа первого окна.
        /// </summary>
        public static void RegisterGlobalWindowStyling()
        {
            EventManager.RegisterClassHandler(
                typeof(Window),
                Window.LoadedEvent,
                new RoutedEventHandler(OnWindowLoaded));

            // Issue #179 (1.0.1.141): неявный стиль TargetType="{x:Type Window}" из
            // App.xaml применяется только к экземплярам ровно типа Window — WPF ищет
            // неявный стиль по this.GetType() без обхода базовых типов. Поэтому всем
            // производным классам окон (диалоги «Назначить теги», «Выбор родительской
            // группы», Настройки и др.) ставим стиль с CaptionThemeEnabled=true явно.
            RegisterCaptionThemeStyles();

            // Issue #179: при смене темы переставляем тёмный системный заголовок всем
            // открытым окнам (главному и дочерним) без перезапуска приложения.
            if (!_captionThemeSubscribed)
            {
                _captionThemeSubscribed = true;
                ThemeManager.ThemeChanged += (_, _) => ApplySystemCaptionThemeToAllWindows();
            }
        }

        private static bool _captionThemeSubscribed;

        /// <summary>
        /// Issue #179 (1.0.1.141): регистрирует неявные стили для КАЖДОГО конкретного
        /// типа окон приложения, включая производные от <see cref="Window"/>.
        /// <para>
        /// Причина: WPF ищет неявный стиль по точному типу элемента
        /// (<c>FrameworkElement.FindImplicitStyleResource(this, this.GetType())</c>,
        /// см. reference source), базовые типы не перебираются. Стиль
        /// <c>TargetType="{x:Type Window}"</c> из <c>App.xaml</c> попадал только в
        /// экземпляры ровно <see cref="Window"/> (например, окно картинки-доната),
        /// а все XAML-диалоги — производные классы — оставались без поведения:
        /// caption-тема применялась лишь на <c>Loaded</c> (класс-обработчик), уже
        /// после первого кадра, отсюда белая вспышка заголовка. Здесь стиль создаётся
        /// программно для каждого типа, поэтому поведение подключается в общем месте
        /// до показа любого окна — без правки каждого диалога.
        /// </para>
        /// Идемпотентно: повторная регистрация не заменяет уже существующие стили.
        /// </summary>
        private static void RegisterCaptionThemeStyles()
        {
            try
            {
                var app = Application.Current;
                if (app?.Resources is not { } resources)
                    return;

                var assembly = typeof(WindowChromeHelper).Assembly;
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException ex)
                {
                    // Частично загруженная сборка: берём то, что удалось загрузить.
                    var loaded = new System.Collections.Generic.List<Type>();
                    foreach (var loadedType in ex.Types)
                    {
                        if (loadedType is not null)
                            loaded.Add(loadedType);
                    }
                    types = loaded.ToArray();
                }

                foreach (var type in types)
                {
                    if (type is null || type.IsAbstract || !typeof(Window).IsAssignableFrom(type))
                        continue;
                    EnsureCaptionThemeStyle(resources, type);
                }

                // Экземпляры ровно System.Windows.Window (окна, собранные кодом).
                EnsureCaptionThemeStyle(resources, typeof(Window));
            }
            catch
            {
                // Стили — оформление: сбой регистрации не должен мешать запуску.
            }
        }

        /// <summary>
        /// Issue #179: добавляет неявный стиль для конкретного типа окна, если его ещё
        /// нет. Существующий стиль (например, <c>Window</c> из <c>App.xaml</c>) не
        /// перетирается — иначе можно потерять другие сеттеры.
        /// </summary>
        private static void EnsureCaptionThemeStyle(ResourceDictionary resources, Type windowType)
        {
            try
            {
                if (resources.Contains(windowType))
                    return;

                var style = new Style(windowType);
                style.Setters.Add(new Setter(CaptionThemeEnabledProperty, true));
                resources.Add(windowType, style);
            }
            catch
            {
                // Стиль для этого типа уже добавлен или ресурс запечатан — не критично.
            }
        }

        /// <summary>
        /// Issue #179 (1.0.1.141): выставляет фон окна из темы до показа, если окно не
        /// задало его само (XAML или <c>WpfUi.SetupWindow</c>). У окон, собранных кодом
        /// без общей настройки, Background оставался системным белым до загрузки
        /// ресурсов — это вторая часть «белой вспышки» дочерних окон.
        /// </summary>
        private static void EnsureThemeBackground(Window window)
        {
            try
            {
                // Главное окно оформляет фон собственными средствами (собственный
                // WindowChrome/стеклянная подложка) — не перетираем его фон.
                if (window is MainWindow)
                    return;
                if (window.ReadLocalValue(Window.BackgroundProperty) != DependencyProperty.UnsetValue)
                    return;
                // Issue #193: поверхность дочерних окон — непрозрачная кисть
                // ChildWindowSurfaceBrush (тёмная тема #1E293B, светлая #F1F5F9).
                // Фолбэк на ContentBackgroundBrush — только если тема ещё не применилась.
                var key = Application.Current?.TryFindResource(ChildWindowSurfacePolicy.BrushKey) is Brush
                    ? ChildWindowSurfacePolicy.BrushKey
                    : "ContentBackgroundBrush";
                if (Application.Current?.TryFindResource(key) is not Brush)
                    return;
                window.SetResourceReference(Control.BackgroundProperty, key);
            }
            catch
            {
                // Фон — оформление: сбой не должен мешать открытию окна.
            }
        }

        private static void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            var window = (Window)sender;
            // Issue #179: страховка для окон, созданных кодом без WpfUi.SetupWindow
            // и без неявного стиля: подписка на SourceInitialized/Activated/StateChanged
            // идемпотентна, а на Loaded HWND уже есть — атрибуты применятся сразу.
            EnsureCaptionThemeApplied(window);
            // Главное окно оформлено собственными средствами (WindowChrome, свои кнопки),
            // поэтому общий «стеклянный» стиль ему не нужен. Но гарантию минимального
            // размера (issue #55) оно получает тем же общим механизмом WM_GETMINMAXINFO,
            // что и все диалоги: иначе живой ресайз мышью сжимал бы главное окно ниже
            // MinWidth/MinHeight «почти в ноль».
            if (window is MainWindow)
            {
                HookMinTrackAndMaximize(window);
                // Issue #179: главное окно с системной рамкой тоже должно получить
                // тёмный системный заголовок в тёмной теме.
                if (UseSystemTitleBar)
                    ApplySystemCaptionTheme(window);
                return;
            }
            // Пользовательский шрифт интерфейса применяется к каждому диалогу
            // (аудит UI, п. 1.9); сбой не должен ломать показ окна.
            try { GlobalFontApplier?.Invoke(window); }
            catch { /* шрифт не критичен для показа диалога */ }
            // Issue #183: при включённой настройке «Системный заголовок окна» диалог
            // остаётся обычным окном Windows — системная рамка с её кнопками и
            // перетаскиванием. Собственный WindowChrome/«стеклянную» шапку не навешиваем,
            // чтобы не получить двойной заголовок. Минимальный размер и максимизация
            // по-прежнему обеспечиваются общим WM_GETMINMAXINFO.
            if (UseSystemTitleBar)
            {
                // Помечаем окно, чтобы повторный Loaded не навешивал хук дважды;
                // собственный chrome в этом режиме не применяется.
                MarkApplied(window);
                // Issue #193: страница диалога и в системной рамке должна совпадать
                // с главным окном — непрозрачная ChildWindowSurfaceBrush вместо
                // локального ContentBackgroundBrush из XAML.
                window.SetResourceReference(Control.BackgroundProperty, ChildWindowSurfacePolicy.BrushKey);
                // Issue #179: системная рамка + тёмная тема → тёмный заголовок DWM.
                ApplySystemCaptionTheme(window);
                HookMinTrackAndMaximize(window);
                return;
            }
            if (IsApplied(window))
                return;
            try
            {
                Apply(window);
            }
            catch
            {
                // Оформление не должно ломать показ диалога.
            }
        }

        /// <summary>
        /// Применяет «стеклянный» стиль к конкретному окну (идемпотентно): рамка без
        /// системных кнопок, полупрозрачная подложка, acrylic/mica, скруглённые углы
        /// и собственные кнопки окна поверх содержимого.
        /// </summary>
        public static void Apply(Window window)
        {
            if (IsApplied(window))
                return;
            MarkApplied(window);

            // Issue #179: без WindowStyle=None стандартный неклиентский каркас остаётся
            // под WindowChrome — клиентская область смещается на толщину рамки, и кнопки
            // «свернуть/развернуть/закрыть» выглядят сдвинутыми. Собственный каркас
            // требует WindowStyle=None; ресайз обеспечивает WindowChrome.ResizeBorderThickness,
            // максимизацию — общий WM_GETMINMAXINFO (issue #368).
            window.WindowStyle = WindowStyle.None;

            // Собственный каркас окна вместо системного (аналог WindowChrome главного окна):
            // UseAeroCaptionButtons=false прячет системные кнопки, CaptionHeight=0 отключает
            // системную зону заголовка, ResizeBorderThickness оставляет невидимую рамку ресайза.
            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip
                    ? new Thickness(6)
                    : new Thickness(0),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });

            // Оборачиваем содержимое в полосу заголовка с кнопками «свернуть/закрыть».
            if (window.Content is UIElement inner)
            {
                // Сначала отсоединяем текущее содержимое окна, иначе WPF бросает
                // InvalidOperationException «элемент уже является логическим дочерним для
                // другого элемента» при добавлении inner в новую сетку BuildChrome.
                window.Content = null;
                window.Content = BuildChrome(window, inner);
            }

            // Полупрозрачная подложка пересчитывается при смене темы (ThemeManager заменяет
            // словари в Application.Resources). Подписку снимаем при закрытии окна.
            var themeChangedHandler = new NotifyCollectionChangedEventHandler((_, _) =>
            {
                try
                {
                    window.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        ApplyGlassBackground(window);
                        // Смена темы/схемы меняет BorderColor и ContentBackgroundColor:
                        // решение о контрасте рамки нужно пересчитать (issue #126).
                        if (GetFrameBorder(window) is { } themeFrame)
                            ApplyWindowFrameVisual(window, themeFrame);
                    }));
                }
                catch { /* не блокируем смену темы */ }
            });
            if (Application.Current?.Resources is { } resources)
                ((INotifyCollectionChanged)resources.MergedDictionaries).CollectionChanged += themeChangedHandler;
            window.Closed += (_, _) =>
            {
                if (Application.Current?.Resources is { } res)
                    ((INotifyCollectionChanged)res.MergedDictionaries).CollectionChanged -= themeChangedHandler;
            };

            ApplyGlassBackground(window);
            ApplySystemBackdrop(window);
            ApplyCornerPreference(window);
            // Слежение за скруглением рамки (issue #126): состояние создаётся ДО первого
            // применения радиуса, чтобы пересчёт после показа/активации не переустанавливал
            // CornerRadius без реального изменения (иначе рамка мерцала бы).
            HookFrameCornerTracking(window);
            // Рамка и шапка повторяют системное скругление углов (issue #126):
            // читаем фактическое состояние DWM после применения CornerPreference.
            ApplyFrameCornerRadius(window);
            // Убираем системные кнопки заголовка (свернуть/развернуть/закрыть), которые DWM
            // может рисовать «призрачными» поверх расширенной стеклянной рамки.
            RemoveSystemCaptionButtons(window);

            // Подавление максимизации (issue #3): окно с SuppressMaximizeButton=true не
            // получает кнопку «развернуть» в собственной шапке и не разворачивается
            // системно (Win+Up, двойной клик по шапке). Ресайз сохраняется.
            if (GetSuppressMaximizeButton(window))
                HookSuppressMaximize(window);

            // Максимизация — строго на рабочую область монитора (без панели задач) + Win+Up
            // снова работает: WS_MAXIMIZEBOX сохранён (issue #368). Параллельно тот же
            // WM_GETMINMAXINFO зажимает ptMinTrackSize из MinWidth/MinHeight окна (issue #71):
            // система физически не даёт ужать диалог мышью ниже минимума даже при кастомном
            // WindowChrome/DPI, когда зажим на SizeChanged не успевает.
            HookMinTrackAndMaximize(window);

            // Дефект «пустое поле внизу программы» (1.0.1.122): толщина стеклянной рамки
            // зависит не только от состояния окна, но и от его фактического положения
            // относительно рабочей области, поэтому пересчитываем её при изменении
            // размеров/позиции и после загрузки — как в главном окне. Issue #172: при
            // смене DPI (перенос между мониторами 100% ↔ 125% ↔ 150%) геометрия рамки
            // тоже устаревает — пересчитываем по фактическому DPI окна.
            // Issue #185: коалесцированные запросы — не более одного применения
            // геометрии рамки за проход диспетчера. При системной рамке WindowChrome
            // снят: подписки на SizeChanged/LocationChanged/DpiChanged ради стеклянной
            // рамки не нужны и не навешиваются.
            if (SystemTitleBarCompositionPolicy.UseGlassFrameCoalescing(UseSystemTitleBar))
            {
                window.SizeChanged += (_, _) => RequestGlassFrameUpdate(window);
                window.LocationChanged += (_, _) => RequestGlassFrameUpdate(window);
                window.DpiChanged += (_, _) => RequestGlassFrameUpdate(window);
                window.Loaded += (_, _) => RequestGlassFrameUpdate(window);
                UpdateGlassFrameForMaximize(window, applyGlassThickness: true);
            }

            // В развёрнутом виде скругление убираем и сбрасываем толщину стеклянной рамки.
            window.StateChanged += (_, _) =>
            {
                try
                {
                    ApplyCornerPreference(window);
                    // Рамка/шапка следуют за состоянием DWM (issue #126): при
                    // максимизации DWM рисует прямые углы — радиусы обнуляются,
                    // при восстановлении скругление возвращается.
                    ApplyFrameCornerRadius(window);
                    // В maximized-окне линия тени рамке не нужна (issue #126).
                    if (GetFrameBorder(window) is { } stateFrame)
                        ApplyWindowFrameVisual(window, stateFrame);

                    // Issue #185: при системной рамке стеклянной рамки нет — не
                    // запускаем переход и не перерисовываем всё окно на каждом
                    // переходе (достаточно одного применения декора выше).
                    if (!SystemTitleBarCompositionPolicy.UseGlassFrameCoalescing(UseSystemTitleBar))
                        return;

                    // Issue #185: во время анимации перехода толщину стеклянной рамки
                    // не трогаем — иначе серия SizeChanged/LocationChanged переключает
                    // GlassFrameThickness -1 ↔ 0 и DWM оставляет артефакты.
                    var queue = GlassQueueFor(window);
                    queue.BeginTransition();
                    RequestGlassFrameUpdate(window);
                    window.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!queue.EndTransition())
                            return;
                        RequestGlassFrameUpdate(window);
                        RefreshWindowComposition(window);
                    }), DispatcherPriority.ApplicationIdle);
                }
                catch { /* некритично */ }
            };
        }

        /// <summary>
        /// Перехватывает WM_GETMINMAXINFO: при максимизации подставляет границы рабочей
        /// области ближайшего монитора (см. <see cref="WindowSizeMath.ComputeMaximizedBounds"/>),
        /// поэтому окно никогда не перекрывает панель задач — даже если системный стиль
        /// урезан или DWM ведёт себя нестандартно (issue #368). Параллельно зажимает
        /// ptMinTrackSize из MinWidth/MinHeight окна (issue #71): ОС физически не даёт
        /// ужать окно мышью ниже минимума, что не гарантирует зажим на SizeChanged
        /// (при кастомном WindowChrome или нестандартном DPI WPF может не перевести
        /// минимумы в трек-размер, и окно «ужимается до размера заголовка»).
        /// </summary>
        private static IntPtr MinTrackAndMaximizeWndProc(Window window, IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WmGetMinMaxInfo)
                return IntPtr.Zero;

            try
            {
                var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);

                // Максимум — рабочая область ближайшего монитора (issue #368).
                var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
                if (monitor != IntPtr.Zero)
                {
                    var mi = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
                    if (GetMonitorInfo(monitor, ref mi))
                    {
                        WindowSizeMath.ComputeMaximizedBounds(
                            (mi.RcMonitor.Left, mi.RcMonitor.Top, mi.RcMonitor.Right, mi.RcMonitor.Bottom),
                            (mi.RcWork.Left, mi.RcWork.Top, mi.RcWork.Right, mi.RcWork.Bottom),
                            out mmi.MaxPosition.X, out mmi.MaxPosition.Y,
                            out mmi.MaxSize.X, out mmi.MaxSize.Y);
                    }
                }

                // Минимум — из MinWidth/MinHeight окна (issue #71): DIP → физические пиксели.
                var scale = GetWindowDpiScale(window);
                var minTrackX = window.MinWidth > 0 ? (int)Math.Ceiling(window.MinWidth * scale.X) : 0;
                var minTrackY = window.MinHeight > 0 ? (int)Math.Ceiling(window.MinHeight * scale.Y) : 0;
                if (minTrackX > 0 && mmi.MinTrackSize.X < minTrackX)
                    mmi.MinTrackSize.X = minTrackX;
                if (minTrackY > 0 && mmi.MinTrackSize.Y < minTrackY)
                    mmi.MinTrackSize.Y = minTrackY;

                Marshal.StructureToPtr(mmi, lParam, true);
                handled = true;
            }
            catch
            {
                // Не критично: останется системное поведение ресайза/максимизации.
            }

            return IntPtr.Zero;
        }

        /// <summary>
        /// Масштаб DPI окна (WPF DIP → физические пиксели) для пересчёта MinWidth/MinHeight
        /// в ptMinTrackSize WM_GETMINMAXINFO (issue #71). До показа окна возвращает 1.0.
        /// </summary>
        private static (double X, double Y) GetWindowDpiScale(Window window)
        {
            try
            {
                var dpi = VisualTreeHelper.GetDpi(window);
                return (dpi.DpiScaleX, dpi.DpiScaleY);
            }
            catch
            {
                return (1.0, 1.0);
            }
        }

        /// <summary>
        /// Ставит хук <see cref="MinTrackAndMaximizeWndProc"/> на окно (идемпотентно,
        /// безопасно до создания HWND — в этом случае просто не ставится).
        /// </summary>
        private static void HookMinTrackAndMaximize(Window window)
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;
                System.Windows.Interop.HwndSource.FromHwnd(hwnd)
                    ?.AddHook((h, m, w, l, ref handled) => MinTrackAndMaximizeWndProc(window, h, m, w, l, ref handled));
            }
            catch
            {
                // Не критично: останется системное поведение максимизации.
            }
        }

        /// <summary>
        /// Подавляет максимизацию окна (issue #3): снимает WS_MAXIMIZEBOX со стиля окна
        /// и ставит хук <see cref="SuppressMaximizeWndProc"/>, чтобы Win+Up и системная
        /// максимизация не разворачивали окно. Ресайз (CanResize/CanResizeWithGrip)
        /// не затрагивается. Идемпотентно, безопасно до создания HWND.
        /// </summary>
        private static void HookSuppressMaximize(Window window)
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;
                System.Windows.Interop.HwndSource.FromHwnd(hwnd)
                    ?.AddHook(SuppressMaximizeWndProc);

                // Снимаем WS_MAXIMIZEBOX сразу: без флага системная максимизация
                // (Win+Up, двойной клик по системному заголовку) не работает вовсе.
                int style = GetWindowLong(hwnd, GwlStyle);
                if ((style & WsMaximizeBox) != 0)
                {
                    SetWindowLong(hwnd, GwlStyle, style & ~WsMaximizeBox);
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                        SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
                }
            }
            catch
            {
                // Не критично: кнопка максимизации уже не рисуется в собственной шапке.
            }
        }

        /// <summary>
        /// WndProc-хук подавления максимизации: не даёт системе вернуть WS_MAXIMIZEBOX
        /// (WM_STYLECHANGING) и игнорирует команду разворота (WM_SYSCOMMAND/SC_MAXIMIZE).
        /// Не пересекается с <see cref="MaximizeToWorkAreaWndProc"/> (issue #368): тот
        /// обрабатывает только WM_GETMINMAXINFO.
        /// </summary>
        private static IntPtr SuppressMaximizeWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmStyleChanging)
            {
                try
                {
                    var ss = Marshal.PtrToStructure<StyleStruct>(lParam);
                    ss.StyleNew &= ~WsMaximizeBox;
                    Marshal.StructureToPtr(ss, lParam, true);
                }
                catch
                {
                    // Не критично: максимизация подавлена и снятием флага в HookSuppressMaximize.
                }
                return IntPtr.Zero;
            }

            if (msg == WmSysCommand && (wParam.ToInt32() & 0xFFF0) == ScMaximize)
            {
                handled = true;
                return IntPtr.Zero;
            }

            return IntPtr.Zero;
        }

        /// <summary>
        /// Снимает флаги стиля окна WS_SYSMENU / WS_MINIMIZEBOX, чтобы
        /// системные кнопки заголовка (свернуть/развернуть/закрыть) не рисовались DWM
        /// «призрачными» поверх расширенной стеклянной рамки (GlassFrameThickness=-1).
        /// <para>
        /// WS_MAXIMIZEBOX <b>оставляем</b>: именно на него опираются системный хоткей
        /// Win+Up и штатная максимизация на рабочую область. Собственные кнопки окна
        /// (свернуть/развернуть/закрыть) рисует сам WindowChromeHelper
        /// (UseAeroCaptionButtons=false), поэтому системные кнопки не нужны, а вот
        /// Win+Up без WS_MAXIMIZEBOX молча перестаёт работать (issue #368).
        /// </para>
        /// </summary>
        private static void RemoveSystemCaptionButtons(Window window)
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                int style = GetWindowLong(hwnd, GwlStyle);
                style &= ~(WsSysMenu | WsMinimizeBox);
                SetWindowLong(hwnd, GwlStyle, style);

                // Принудительно перерисовываем рамку, чтобы изменения стиля применились сразу.
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                    SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
            }
            catch
            {
                // Не критично: останется штатное поведение WindowChrome.
            }
        }

        /// <summary>
        /// Оборачивает содержимое окна в сетку: сверху полоса заголовка (перетаскивание +
        /// кнопки окна), ниже — исходное содержимое диалога.
        /// </summary>
        private static UIElement BuildChrome(Window window, UIElement inner)
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var titleBar = BuildTitleBar(window);
            Grid.SetRow(titleBar, 0);
            Grid.SetRow(inner, 1);

            grid.Children.Add(titleBar);
            grid.Children.Add(inner);

            // Видимая рамка окна (issue #126): у главного окна она есть (issue #273,
            // MainWindow.xaml — Border поверх всей клиентской области), а диалоговые
            // окна на системах без теней/эффектов DWM сливались с фоном. Рамка — тонкий
            // слой поверх всего окна (шапка + содержимое) цвета темы: DynamicResource
            // BorderBrushColor перекрашивается при смене темы/схемы так же, как у
            // главного окна. Слой не перехватывает мышь и не получает фокус. Окно может
            // отключить рамку вложенным свойством ShowWindowFrame=false.
            if (!GetShowWindowFrame(window))
                return grid;

            var root = new Grid();

            // Содержимое (шапка + тело) живёт в контейнере с тем же радиусом, что и
            // видимая рамка (issue #126): на Windows 10/RDP, где DWM не клипует окно,
            // скруглённая рамка вокруг прямоугольного содержимого выглядела бы как
            // «срезанные» углы. Радиус и клип синхронизируются в ApplyFrameCornerRadius.
            var contentHost = new Border
            {
                // Issue #195 (регресс 1.0.1.163): контейнер содержимого скругляет
                // ТОЛЬКО внешние (нижние) углы окна. Верхние углы окна рисует полоса
                // заголовка (BuildTitleBar) — если контейнер скруглял и верхние углы
                // «сам по себе», в нижней части шапки появлялся «шов»/двойное
                // скругление, а в углах — разноцветные «заплатки» подложки.
                // Скруглённый клип (ApplyRoundedContentClip) обрезает фон контейнера
                // Issue #195/#206 (1.0.2.4): форму окна задаёт регион HWND; внутреннее
                // скругление контейнера убрано (прямоугольный слой внутри региона).
                CornerRadius = new CornerRadius(0)
            };
            contentHost.Child = grid;
            // Issue #195/#206 (H2, 1.0.2.3): CornerRadius и Clip контейнера задаются
            // ВМЕСТЕ единым помощником (только нижние углы) — верхние даёт шапка.
            // #206: новый размер и клип должны попасть в один проход компоновки.
            contentHost.SizeChanged += (_, _) => ApplyContentHostRounding(window, contentHost);
            SetContentBorder(window, contentHost);
            ApplyContentHostRounding(window, contentHost);
            root.Children.Add(contentHost);

            var frame = new Border
            {
                IsHitTestVisible = false,
                Focusable = false,
                BorderThickness = new Thickness(1),
                // Скругление рамки синхронизируется с системным скруглением углов окна
                // (issue #126): стартовое значение 0 — актуальный радиус выставит
                // ApplyFrameCornerRadius по фактическому состоянию DWM.
                CornerRadius = new CornerRadius(0)
            };
            frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");
            SetFrameBorder(window, frame);
            Panel.SetZIndex(frame, 2000);
            root.Children.Add(frame);
            // Видимость рамки (issue #126): если DWM не рисует ребро/тень, цвет
            // усиливается по WCAG-контрасту и добавляется линия тени. На Windows 11
            // остаётся прежняя привязка к BorderBrushColor — поведение не меняется.
            ApplyWindowFrameVisual(window, frame);
            return root;
        }

        /// <summary>
        /// Обрезает содержимое окна по скруглённому контуру (issue #126). WPF
        /// <see cref="Border"/> с CornerRadius сам содержимое не клипует, поэтому
        /// клип задаётся геометрией по фактическому размеру элемента. Радиус
        /// синхронизирован с радиусом видимой рамки; при прямых углах
        /// (<paramref name="radius"/> <= 0) клип снимается.
        /// </summary>
        private static void ApplyRoundedContentClip(FrameworkElement element, double radius)
        {
            try
            {
                if (radius <= 0 || element.ActualWidth <= 0 || element.ActualHeight <= 0)
                {
                    element.Clip = null;
                    return;
                }

                ApplyRoundedRectClip(element, radius, radius);
            }
            catch
            {
                // Клип — косметика: при сбое содержимое просто останется прямоугольным.
                element.Clip = null;
            }
        }

        /// <summary>
        /// Issue #206-A (1.0.2.8): задаёт прямоугольный скруглённый клип, <b>мутируя</b>
        /// существующий <see cref="RectangleGeometry"/> (<see cref="RectangleGeometry.Rect"/>)
        /// вместо присваивания нового <see cref="UIElement.Clip"/>. Переприсваивание клипа
        /// на каждом <c>SizeChanged</c> заставляло композитор пере-клиповать окно каждый
        /// кадр — остаточный jitter при ресайзе (J). Если радиус тот же, меняется только
        /// прямоугольник; при несовпадении радиуса/типа геометрии клип пересоздаётся.
        /// </summary>
        private static void ApplyRoundedRectClip(FrameworkElement element, double radiusX, double radiusY)
        {
            var rect = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
            if (element.Clip is RectangleGeometry existing && !existing.IsFrozen &&
                Math.Abs(existing.RadiusX - radiusX) < 0.01 &&
                Math.Abs(existing.RadiusY - radiusY) < 0.01)
            {
                if (existing.Rect != rect)
                    existing.Rect = rect;
                return;
            }

            element.Clip = new RectangleGeometry(rect, radiusX, radiusY);
        }

        /// <summary>
        /// Обрезает элемент по скруглённому контуру с ЯВНО заданными углами
        /// (issue #195 «Края окна 2», уточнение 1.0.1.166). В отличие от
        /// <see cref="ApplyRoundedContentClip"/> (все четыре угла), этот метод скругляет
        /// только нужные: шапке — только верхние (<see cref="WindowContentRoundingPolicy.WindowRoundingLayer.Header"/>),
        /// содержимому — только нижние. Поэтому низ заголовка никогда не получает
        /// «лишнее» скругление (H2), а внешний слой обрезан ровно по контуру рамки.
        /// Решение о наборе углов принимает единая политика
        /// <see cref="WindowContentRoundingPolicy.ResolveLayerCorners"/> (паритет с Avalonia).
        /// </summary>
        private static void ApplyRoundedCornersClip(
            FrameworkElement element, double radius, WindowContentRoundingPolicy.RoundedCorners corners)
        {
            try
            {
                if (radius <= 0 || corners == WindowContentRoundingPolicy.RoundedCorners.None
                    || element.ActualWidth <= 0 || element.ActualHeight <= 0)
                {
                    element.Clip = null;
                    return;
                }

                // Все четыре угла — прямоугольный клип (сохраняет форму
                // RectangleGeometry, которую читает диагностика GetClipCornerRadius).
                // Issue #206-A (1.0.2.8): мутируем существующий RectangleGeometry.Rect
                // вместо присваивания нового Clip (нет пере-клипования окна каждый
                // кадр — нет jitter при ресайзе).
                if (corners == WindowContentRoundingPolicy.RoundedCorners.All)
                {
                    ApplyRoundedRectClip(element, radius, radius);
                    return;
                }

                element.Clip = BuildCornerClip(
                    element.ActualWidth, element.ActualHeight, radius, corners);
            }
            catch
            {
                // Клип — косметика: при сбое содержимое просто останется прямоугольным.
                element.Clip = null;
            }
        }

        /// <summary>
        /// Issue #195/#206 (H2, 1.0.2.3): единый помощник скругления слоя окна — задаёт
        /// <see cref="Border.CornerRadius"/> и <see cref="UIElement.Clip"/> ВМЕСТЕ из ОДНОГО
        /// набора углов <paramref name="corners"/>. Это устраняет рассинхрон «CornerRadius =
        /// низ, Clip = все углы»: охватывающий слой (contentHost/RootContentHost) скругляет
        /// только нижние углы, шапка — только верхние, оверлей-рамка — контур окна. Единый
        /// источник набора углов — <see cref="WindowContentRoundingPolicy.ResolveLayerCorners"/>.
        /// </summary>
        private static void ApplyLayerRounding(
            FrameworkElement element, double radius,
            WindowContentRoundingPolicy.RoundedCorners corners)
        {
            if (element is Border border)
                border.CornerRadius = ToCornerRadius(radius, corners);
            ApplyRoundedCornersClip(element, radius, corners);
        }

        /// <summary>
        /// Issue #195 (H2): переводит набор углов
        /// <see cref="WindowContentRoundingPolicy.RoundedCorners"/> в
        /// <see cref="CornerRadius"/> тем же радиусом — чтобы <c>CornerRadius</c> и
        /// <c>Clip</c> слоя всегда описывали ровно одни и те же углы.
        /// </summary>
        private static CornerRadius ToCornerRadius(
            double radius, WindowContentRoundingPolicy.RoundedCorners corners)
        {
            if (radius <= 0 || corners == WindowContentRoundingPolicy.RoundedCorners.None)
                return new CornerRadius(0);
            double tl = corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.TopLeft) ? radius : 0;
            double tr = corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.TopRight) ? radius : 0;
            double br = corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.BottomRight) ? radius : 0;
            double bl = corners.HasFlag(WindowContentRoundingPolicy.RoundedCorners.BottomLeft) ? radius : 0;
            return new CornerRadius(tl, tr, br, bl);
        }

        /// <summary>
        /// Issue #195 (H2): скругление контейнера содержимого диалога — ТОЛЬКО нижние
        /// (внешние) углы, тем же радиусом, что и видимая рамка. Единый помощник
        /// <see cref="ApplyLayerRounding"/> задаёт <c>CornerRadius</c> и <c>Clip</c>
        /// вместе, поэтому верхние углы окна (их даёт полоса заголовка) не получают
        /// «чужого» скругления внизу шапки.
        /// </summary>
        private static void ApplyContentHostRounding(Window window, FrameworkElement contentHost)
        {
            // Issue #195-B (1.0.2.7): самый внешний непрозрачный слой окна (contentHost
            // диалога) обрезается СКРУГЛЁННЫМ клипом тем же радиусом, что авторитет формы
            // (DWM — системный радиус; регион — радиус содержимого). Единый предикат
            // WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer гарантирует то же
            // решение, что у Avalonia-слоя. В прямых углах (radius<=0) и в maximized клип
            // снимается. Это страховка от «заливки за скруглением» на старте/перемещении
            // (X1/X3): даже если регион ещё не применён, углы контента уже обрезаны.
            ApplyOutermostOpaqueLayerClip(window, contentHost);
        }

        /// <summary>
        /// Issue #195-U (цикл 1.0.2.10): <b>ЕДИНЫЙ</b> помощник скругления слоя окна —
        /// один путь отрисовки для главного окна (<c>RootContentHost</c>) и диалогов
        /// (<c>contentHost</c>). Набор углов берётся из единой политики
        /// <see cref="WindowContentRoundingPolicy.ResolveLayerClipCorners"/> (а не жёстко
        /// <c>RoundedCorners.All</c>), а <see cref="Border.CornerRadius"/> и
        /// <see cref="UIElement.Clip"/> задаются ВМЕСТЕ через
        /// <see cref="ApplyLayerRounding"/> — поэтому расхождение «только главное окно»
        /// (X4) становится невозможным по построению.
        /// </summary>
        private static void ApplyWindowLayerRounding(
            Window window, FrameworkElement element,
            WindowContentRoundingPolicy.WindowRoundingLayer layer)
        {
            double radius = GetFrameTracking(window)?.LastRadius ?? 0;
            bool maximized = window.WindowState == WindowState.Maximized;
            var corners = WindowContentRoundingPolicy.ResolveLayerClipCorners(layer, radius, maximized);
            ApplyLayerRounding(element, radius, corners);
        }

        /// <summary>
        /// Строит скруглённый прямоугольник с РАЗНЫМ радиусом по углам (issue #195):
        /// скругляются только углы из <paramref name="corners"/> (остальные прямые).
        /// Используется, чтобы шапка скругляла только верхние углы, а низ заголовка
        /// оставался прямым (H2). Радиус клампится половиной меньшей стороны.
        /// </summary>
        private static Geometry BuildCornerClip(
            double width, double height, double radius,
            WindowContentRoundingPolicy.RoundedCorners corners)
        {
            double r = Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));
            bool tl = (corners & WindowContentRoundingPolicy.RoundedCorners.TopLeft) != 0;
            bool tr = (corners & WindowContentRoundingPolicy.RoundedCorners.TopRight) != 0;
            bool br = (corners & WindowContentRoundingPolicy.RoundedCorners.BottomRight) != 0;
            bool bl = (corners & WindowContentRoundingPolicy.RoundedCorners.BottomLeft) != 0;

            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(tl ? r : 0, 0), isFilled: true, isClosed: true);
                // Верхняя кромка.
                ctx.LineTo(new Point(tr ? width - r : width, 0), true, false);
                if (tr)
                    ctx.ArcTo(new Point(width, r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                // Правая кромка.
                ctx.LineTo(new Point(width, br ? height - r : height), true, false);
                if (br)
                    ctx.ArcTo(new Point(width - r, height), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                // Нижняя кромка.
                ctx.LineTo(new Point(bl ? r : 0, height), true, false);
                if (bl)
                    ctx.ArcTo(new Point(0, height - r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                // Левая кромка.
                ctx.LineTo(new Point(0, tl ? r : 0), true, false);
                if (tl)
                    ctx.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        /// <summary>
        /// Текущий радиус скруглённого клипа элемента (0, если клипа нет или он не
        /// прямоугольный со скруглением). Нужен для диагностики журнала frame-corner
        /// (issue #195): по нему видно, навешен ли скруглённый клип на самый внешний
        /// непрозрачный слой окна.
        /// </summary>
        private static double GetClipCornerRadius(FrameworkElement element)
            => element.Clip is RectangleGeometry { RadiusX: > 0 } geometry ? geometry.RadiusX : 0;

        /// <summary>
        /// Краткое описание фактического фона окна для диагностики журнала frame-corner
        /// (issue #195): тип кисти и её цвет с альфой. По нему видно, прозрачен ли фон
        /// самого окна — непрозрачный фон за скруглённой рамкой и даёт «белую заливку»
        /// в четырёх углах.
        /// </summary>
        private static string DescribeWindowBackground(Window window)
            => DescribeBrush(window.Background);

        /// <summary>
        /// Issue #195 (уточнение 1.0.1.156): краткое описание кисти (тип + цвет с альфой)
        /// для журнала frame-corner.
        /// </summary>
        private static string DescribeBrush(Brush? brush)
            => brush switch
            {
                SolidColorBrush { Color.A: 0 } => "transparent",
                SolidColorBrush solid =>
                    $"#{solid.Color.A:X2}{solid.Color.R:X2}{solid.Color.G:X2}{solid.Color.B:X2}",
                null => "null",
                var other => other.GetType().Name
            };

        /// <summary>
        /// Issue #195: краткое имя источника скругления для журнала frame-corner
        /// (<c>own</c> — регион HWND + клип внешнего слоя, <c>dwm</c> — системное
        /// скругление DWM, <c>none</c> — прямые углы). Единый источник истины для
        /// главного и дочерних окон.
        /// </summary>
        private static string DescribeRoundingSource(WindowSizeMath.FrameCornerPolicy policy)
            => policy switch
            {
                WindowSizeMath.FrameCornerPolicy.ContentRadius => "own",
                WindowSizeMath.FrameCornerPolicy.DwmRounded => "dwm",
                _ => "none"
            };

        /// <summary>
        /// Issue #195: фактическая толщина системной «стеклянной» рамки
        /// (<c>WindowChrome.GlassFrameThickness</c>) для журнала frame-corner. При
        /// собственном скруглении она должна быть 0 (расширенная рамка снята), иначе
        /// DWM мог бы рисовать белое ребро/подложку за нашим скруглением.
        /// </summary>
        private static double DescribeGlassFrame(Window window)
        {
            try
            {
                return WindowChrome.GetWindowChrome(window)?.GlassFrameThickness.Left ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Issue #195 (регресс 1.0.1.163): строка <c>CornerRadius</c> контейнера
        /// содержимого диалога (<c>contentHost</c>) для журнала frame-corner. По ней
        /// видно, что контейнер скругляет только НИЖНИЕ (внешние) углы окна
        /// (например <c>0,0,10,10</c>), а верхние углы окна даёт полоса заголовка.
        /// Раньше контейнер скруглял все четыре угла «сам по себе»
        /// (<c>10,10,10,10</c>) — это и давало «шов» в нижней части шапки и
        /// разноцветные «заплатки» подложки в углах.
        /// </summary>
        private static string DescribeContentCornerRadius(Window window)
        {
            try
            {
                if (GetContentBorder(window) is { } border)
                {
                    var cr = border.CornerRadius;
                    return $"{cr.TopLeft:0.#},{cr.TopRight:0.#},{cr.BottomRight:0.#},{cr.BottomLeft:0.#}";
                }
            }
            catch
            {
                // Диагностика не должна ломать отрисовку.
            }
            return "-";
        }

        /// <summary>
        /// Issue #195 (уточнение 1.0.1.156): фон контейнера содержимого окна
        /// (<c>contentHost</c> диалога / <c>RootContentHost</c> главного окна) для
        /// журнала frame-corner — по нему видно, лежит ли непрозрачная подложка темы
        /// на обрезанном по скруглению слое или заливает прямоугольник HWND.
        /// </summary>
        private static string DescribeElementBackground(FrameworkElement? element)
            => element switch
            {
                Border border => DescribeBrush(border.Background),
                Panel panel => DescribeBrush(panel.Background),
                Control control => DescribeBrush(control.Background),
                null => "null",
                _ => "n/a"
            };

        /// <summary>
        /// Issue #195 (уточнение 1.0.1.156): читает целочисленный атрибут DWM
        /// (<c>DWMWA_SYSTEMBACKDROP_TYPE</c> / <c>DWMWA_WINDOW_CORNER_PREFERENCE</c>) для
        /// журнала frame-corner. Возвращает -1, если атрибут недоступен — диагностика
        /// не должна ломать отрисовку.
        /// </summary>
        private static int TryReadDwmInt(IntPtr hwnd, int attribute)
        {
            try
            {
                if (hwnd == IntPtr.Zero)
                    return -1;
                return DwmGetWindowAttribute(hwnd, attribute, out int value, sizeof(int)) == 0
                    ? value
                    : -1;
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// Высота полосы заголовка ДОЧЕРНЕГО окна с учётом компактного режима
        /// (issue #179, 1.0.1.134). С 1.0.1.134 равна высоте полосы главного окна,
        /// поэтому шапки всех окон одинаковы. Полоса выше кнопки, поэтому кнопка
        /// центрируется и не обрезается.
        /// </summary>
        public static double ResolveTitleBarHeight(bool compact) => compact
            ? WindowChromeMetrics.CompactChildTitleBarHeight
            : WindowChromeMetrics.ChildTitleBarHeight;

        /// <summary>
        /// Высота полосы заголовка ГЛАВНОГО окна с учётом компактного режима
        /// (issue #179, 1.0.1.134): равна высоте дочерних, чтобы не было разницы
        /// ни в высоте шапки, ни в смещении системных кнопок. WPF-главное окно берёт
        /// значение напрямую из метрики в <c>MainWindow.xaml</c>; метод держит
        /// паритет с Avalonia-слоем.
        /// </summary>
        public static double ResolveMainTitleBarHeight(bool compact) => compact
            ? WindowChromeMetrics.CompactMainTitleBarHeight
            : WindowChromeMetrics.MainTitleBarHeight;

        /// <summary>Левый отступ заголовка (он же боковой отступ полосы) с учётом компактного режима.</summary>
        public static double ResolveTitleBarSideInset(bool compact) => compact
            ? WindowChromeMetrics.CompactTitleBarSideInset
            : WindowChromeMetrics.TitleBarLeftInset;

        /// <summary>Правый зазор группы системных кнопок с учётом компактного режима.</summary>
        public static double ResolveWindowButtonRightInset(bool compact) => compact
            ? WindowChromeMetrics.CompactWindowButtonRightInset
            : WindowChromeMetrics.WindowButtonRightInset;

        /// <summary>
        /// Горизонтальный промежуток между соседними кнопками окна с учётом компактного
        /// режима (issue #179, уточнение 7OH 1.0.1.136). Единый источник для главного
        /// окна и диалогов: 0 — кнопки вплотную, видимый зазор даёт только подложка
        /// (<see cref="WindowChromeMetrics.WindowButtonSideGap"/>).
        /// </summary>
        public static double ResolveWindowButtonSpacing(bool compact) => compact
            ? WindowChromeMetrics.CompactWindowButtonSpacing
            : WindowChromeMetrics.WindowButtonSpacing;

        /// <summary>
        /// Применяет единый горизонтальный промежуток между кнопками окна (issue #179):
        /// у всех дочерних кнопок, кроме последней, задаётся правый <c>Margin</c> из
        /// <see cref="ResolveWindowButtonSpacing"/>. WPF-<c>StackPanel</c> не имеет
        /// свойства <c>Spacing</c>, поэтому зазор задаётся полем — без локальных чисел.
        /// </summary>
        public static void ApplyWindowButtonSpacing(Panel panel, bool compact)
        {
            double spacing = ResolveWindowButtonSpacing(compact);
            for (int i = 0; i < panel.Children.Count; i++)
            {
                if (panel.Children[i] is not FrameworkElement child)
                    continue;
                bool last = i == panel.Children.Count - 1;
                child.Margin = new Thickness(0, 0, last ? 0 : spacing, 0);
            }
        }

        /// <summary>
        /// Приводит полосу заголовка к единым метрикам (issue #179): высота полосы, левый
        /// отступ заголовка, правый зазор группы кнопок и шрифт подписи. Вынесено из
        /// <see cref="BuildTitleBar"/>, чтобы главное окно и диалоги использовали один
        /// набор правил. Отступы задаются <c>Margin</c> элементов, а не <c>Padding</c>
        /// полосы: Padding входит в <c>Height</c> и на части DPI оставлял кнопкам
        /// (высота кнопки = высоте полосы) меньше пикселей — кнопки «обрезались».
        /// </summary>
        public static void ApplyTitleBarMetrics(Border bar, FrameworkElement? leading, TextBlock? title,
            FrameworkElement? buttons, bool compact)
        {
            bar.Height = ResolveTitleBarHeight(compact);
            bar.Padding = new Thickness(0);
            bar.Margin = new Thickness(0);
            bar.BorderThickness = new Thickness(0);
            bar.HorizontalAlignment = HorizontalAlignment.Stretch;
            bar.VerticalAlignment = VerticalAlignment.Top;

            double sideInset = ResolveTitleBarSideInset(compact);
            if (leading is not null)
            {
                leading.Margin = new Thickness(sideInset, 0, 0, 0);
                leading.VerticalAlignment = VerticalAlignment.Center;
            }
            if (title is not null)
            {
                // Если ведущей панели (иконка + заголовок) нет — отступ задаётся тексту.
                if (leading is null)
                    title.Margin = new Thickness(sideInset, 0, 0, 0);
                title.VerticalAlignment = VerticalAlignment.Center;
                title.FontSize = WindowChromeMetrics.TitleBarFontSize;
                title.FontWeight = FontWeights.SemiBold;
            }
            if (buttons is not null)
            {
                buttons.Margin = new Thickness(0, 0, ResolveWindowButtonRightInset(compact), 0);
                buttons.VerticalAlignment = VerticalAlignment.Center;
                // Единый горизонтальный промежуток между кнопками (issue #179,
                // уточнение 7OH 1.0.1.136) — тот же, что у главного окна.
                if (buttons is Panel panel)
                    ApplyWindowButtonSpacing(panel, compact);
            }
        }

        /// <summary>
        /// Размер кнопки управления окном с учётом компактного режима (issue #179,
        /// 1.0.1.133): высота кнопки меньше высоты полосы, поэтому кнопка
        /// центрируется по вертикали и не обрезается на дробных DPI.
        /// </summary>
        public static void ApplyWindowButtonMetrics(Button button, bool compact)
        {
            button.Width = compact
                ? WindowChromeMetrics.CompactWindowButtonWidth
                : WindowChromeMetrics.WindowButtonWidth;
            button.Height = compact
                ? WindowChromeMetrics.CompactWindowButtonHeight
                : WindowChromeMetrics.WindowButtonHeight;
        }

        /// <summary>
        /// Полоса заголовка: слева заголовок окна, справа собственные кнопки управления
        /// (свернуть, закрыть с красным выделением). Пустое место полосы таскает окно.
        /// Метрики (высота, отступы, шрифт) задаёт <see cref="ApplyTitleBarMetrics"/> —
        /// тот же набор, что и у главного окна (issue #179).
        /// </summary>
        private static UIElement BuildTitleBar(Window window)
        {
            // Компактный режим действует глобально (ThemeManager.IsCompactMode): диалоги
            // создаются позже главного окна и не участвуют в обходе ApplyCompact, поэтому
            // иначе всегда рисовали бы обычную шапку 34/46/12 (issue #179/#296).
            bool compact = ThemeManager.IsCompactMode;

            var bar = new Border
            {
                // Скругляем два верхних угла с ЕДИНЫМ радиусом собственного скругления
                // содержимого (issue #195, уточнение 1.0.1.166), а НЕ с системным радиусом
                // DWM (8). В RDP системный радиус DWM не используется вовсе — шапка, рамка,
                // содержимое, клип и регион должны иметь один радиус (10), иначе в углах
                // шапки остаётся «недозалитая» полоса/расхождение радиусов (H4). Полоса
                // Issue #195/#206 (1.0.2.4): форму окна задаёт регион HWND; полоса
                // заголовка прямоугольная (без собственного скругления).
                CornerRadius = new CornerRadius(0)
            };
            // Запоминаем полосу, чтобы ApplyFrameCornerRadius (issue #126) мог
            // обновить её скругление при максимизации/восстановлении окна: у
            // maximized-окна верхние углы прямые — «недозалитые» углы шапки недопустимы.
            SetTitleBarBorder(window, bar);
            bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            bar.MouseLeftButtonDown += (_, e) =>
            {
                // Двойной клик по шапке — развернуть/восстановить (как в MainWindow,
                // issue #368: поведение шапки второстепенных окон должно совпадать
                // с главным). У окон с SuppressMaximizeButton=true (issue #3) двойной
                // клик окно не разворачивает — как и системная максимизация.
                if (e.ClickCount == 2)
                {
                    if (!GetSuppressMaximizeButton(window))
                        ToggleMaximize(window);
                    return;
                }

                if (window.WindowState != WindowState.Maximized)
                {
                    try { window.DragMove(); }
                    catch { /* иногда DWM не даёт начать перетаскивание */ }
                }
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                Text = window.Title
            };
            // Текст заголовка читаемым цветом на акцентной полосе (TextOnAccentBrush
            // даёт белый текст на насыщенных синих/зелёных акцентах macOS/Glass/Синяя).
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextOnAccentBrush");

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            Button? maximizeButton = null;
            if (window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip &&
                !GetSuppressMaximizeButton(window))
            {
                maximizeButton = BuildMaximizeButton(window);
                ApplyWindowButtonMetrics(maximizeButton, compact);
            }
            var closeButton = BuildButton(window);
            ApplyWindowButtonMetrics(closeButton, compact);

            void ApplyDialogTitleBarPlacement()
            {
                var isMac = ThemeManager.CurrentWindowButtonStyle == WindowButtonStyle.MacOS;
                buttons.Children.Clear();
                if (isMac)
                {
                    buttons.Children.Add(closeButton);
                    if (maximizeButton is not null)
                        buttons.Children.Add(maximizeButton);
                    Grid.SetColumn(buttons, 0);
                    buttons.Margin = new Thickness(10, 0, 8, 0);
                }
                else
                {
                    if (maximizeButton is not null)
                        buttons.Children.Add(maximizeButton);
                    buttons.Children.Add(closeButton);
                    Grid.SetColumn(buttons, 2);
                    buttons.Margin = new Thickness(0, 0, ResolveWindowButtonRightInset(ThemeManager.IsCompactMode), 0);
                }
                Grid.SetColumn(title, 1);
            }

            grid.Children.Add(title);
            grid.Children.Add(buttons);

            bar.Child = grid;
            ApplyTitleBarMetrics(bar, null, title, buttons, compact);
            ApplyDialogTitleBarPlacement();

            EventHandler onPlacementThemeChanged = (_, _) =>
                window.Dispatcher.BeginInvoke(new Action(ApplyDialogTitleBarPlacement));
            ThemeManager.ThemeChanged += onPlacementThemeChanged;
            window.Closed += (_, _) => ThemeManager.ThemeChanged -= onPlacementThemeChanged;
            return bar;
        }

        /// <summary>
        /// Переключает окно между развёрнутым и нормальным состоянием (кнопка
        /// «развернуть/восстановить», двойной клик по шапке — issue #368).
        /// </summary>
        private static void ToggleMaximize(Window window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        /// <summary>
        /// Кнопка «развернуть/восстановить» окна (issue #324, 0.3.12.7). Глиф
        /// переключается при смене WindowState (окно разворачивается/восстанавливается).
        /// </summary>
        private static Button BuildMaximizeButton(Window window)
        {
            // Стиль «на акценте»: полоса заголовка диалога всегда акцентная. Для
            // macOS-«светофора» (Задача 3) выбирается отдельный шаблон с зелёным кругом.
            var style = (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: false, onAccent: true))
                        ?? (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: false, onAccent: false));

            var path = new Path
            {
                // Единый видимый размер глифа (14 DIP) — общий с Avalonia и главным окном
                // (issue #194, п.3): промежутки между кнопками одинаковы на обеих платформах.
                Width = WindowChromeMetrics.WindowButtonGlyphSize,
                Height = WindowChromeMetrics.WindowButtonGlyphSize,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round,
                Stroke = new SolidColorBrush(Colors.Transparent)
            };
            // Глиф — ссылка на ресурс набора иконок темы (0.3.12.61): при смене темы
            // кнопка перерисовывается сама (GlyphWindowMaximize/Restore.<Набор>).
            path.SetResourceReference(Path.DataProperty,
                window.WindowState == WindowState.Maximized ? "GlyphWindowRestore" : "GlyphWindowMaximize");
            var button = new Button
            {
                Style = style,
                Content = path,
                ToolTip = LocalizationManager.T("Window.Maximize")
            };
            UiAutomation.SetNameFromTip(button);
            // «Светофор» macOS: зелёный круг «развернуть» задаётся кистью HoverBrush
            // кнопки (шаблон рисует круг всегда видимым, цвет — из этой кисти).
            // Ссылка на ресурс, а не снимок: кисть обновляется при смене темы.
            if (ThemeManager.CurrentWindowButtonStyle == WindowButtonStyle.MacOS)
                button.SetResourceReference(WindowChromeHelper.HoverBrushProperty, "WindowButtonMaximizeHoverBrush");
            path.SetBinding(Shape.StrokeProperty, new Binding(nameof(Button.Foreground)) { Source = button });

            EventHandler onThemeChanged = (_, _) =>
            {
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var s = (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: false, onAccent: true))
                            ?? (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: false, onAccent: false));
                    if (s is not null)
                        button.Style = s;
                    if (ThemeManager.CurrentWindowButtonStyle == WindowButtonStyle.MacOS)
                        button.SetResourceReference(WindowChromeHelper.HoverBrushProperty, "WindowButtonMaximizeHoverBrush");
                    else
                        button.ClearValue(WindowChromeHelper.HoverBrushProperty);
                }));
            };
            ThemeManager.ThemeChanged += onThemeChanged;
            window.Closed += (_, _) => ThemeManager.ThemeChanged -= onThemeChanged;
            button.Click += (_, _) => ToggleMaximize(window);
            window.StateChanged += (_, _) =>
            {
                bool maximized = window.WindowState == WindowState.Maximized;
                button.ToolTip = LocalizationManager.T(maximized ? "Window.RestoreInWindow" : "Window.Maximize");
                UiAutomation.SetNameFromTip(button);
                path.SetResourceReference(Path.DataProperty,
                    maximized ? "GlyphWindowRestore" : "GlyphWindowMaximize");
            };
            return button;
        }

        /// <summary>
        /// Кнопка «закрыть» окна. Стиль WindowControlCloseButton (красное выделение)
        /// лежит в общих ресурсах приложения (App.xaml). В диалоговых окнах показывается
        /// только эта кнопка — без «свернуть» и «развернуть».
        /// </summary>
        private static Button BuildButton(Window window)
        {
            // Стиль «на акценте»: базовый значок ButtonTextBrush (читается на акцентной
            // полосе заголовка), красное hover-выделение и белый значок наследуются из
            // базового шаблона. Задаём цвет сеттером стиля, а не локальным значением —
            // иначе локальное значение (приоритет выше шаблонного триггера) «ломало» бы
            // белое выделение значка при наведении. Для macOS-«светофора» (Задача 3)
            // выбирается отдельный шаблон с красным кругом.
            var style = (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: true, onAccent: true))
                        ?? (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: true, onAccent: false));

            // Значок креста в едином координатном поле WindowButtonGlyphSize = 14 DIP
            // (как в MainWindow.xaml): округлённые концы и толщина 1.7 — выразительнее
            // прежней тонкой обводки. Размер глифа общий для WPF и Avalonia (issue #194, п.3).
            var path = new Path
            {
                Width = WindowChromeMetrics.WindowButtonGlyphSize,
                Height = WindowChromeMetrics.WindowButtonGlyphSize,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            // Глиф «закрыть» из набора иконок темы (0.3.12.61), обновляется при смене темы.
            path.SetResourceReference(Path.DataProperty, "GlyphWindowClose");
            var button = new Button
            {
                Style = style,
                Content = path,
                ToolTip = LocalizationManager.T("Common.Close")
            };
            UiAutomation.SetNameFromTip(button);
            // Значок следует за цветом Foreground кнопки (тема + состояние hover/pressed).
            path.SetBinding(Shape.StrokeProperty, new Binding(nameof(Button.Foreground)) { Source = button });
            EventHandler onThemeChanged = (_, _) =>
            {
                window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var s = (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: true, onAccent: true))
                            ?? (Style?)window.TryFindResource(ThemeManager.WindowButtonStyleKey(close: true, onAccent: false));
                    if (s is not null)
                        button.Style = s;
                }));
            };
            ThemeManager.ThemeChanged += onThemeChanged;
            window.Closed += (_, _) => ThemeManager.ThemeChanged -= onThemeChanged;
            button.Click += (_, _) => window.Close();
            return button;
        }

        /// <summary>
        /// Подложка окна: берём текущий цвет темы из <see cref="ChildWindowSurfacePolicy.BrushKey"/>
        /// (тёмная тема — <c>CardBackgroundColor #1E293B</c>, светлая —
        /// <c>ContentBackgroundColor</c>) и применяем его непрозрачно
        /// (<see cref="ChildWindowSurfacePolicy.Alpha"/> = 255).
        /// <para>
        /// Issue #193: раньше здесь был <c>ContentBackgroundBrush</c> с альфой <c>0xE8</c>.
        /// Поверх белого рабочего стола это давало <c>#252C3D</c> вместо <c>#1E293B</c>
        /// у главного окна; теперь цвет диалога не зависит от рабочего стола.
        /// </para>
        /// <para>
        /// issue #126: подложка переносится на контейнер содержимого (<c>contentHost</c>),
        /// который обрезан по скруглению. Фон самого окна заливал весь прямоугольник HWND,
        /// и на Windows 10/RDP вне скругления оставались «белые углы». Когда скругление
        /// рисуем мы сами (policy=ContentRadius), фон окна становится прозрачным —
        /// страховка на случай, если регион не сработал; на Windows 11 поведение прежнее.
        /// </para>
        /// </summary>
        private static void ApplyGlassBackground(Window window)
        {
            var key = window.TryFindResource(ChildWindowSurfacePolicy.BrushKey) is SolidColorBrush
                ? ChildWindowSurfacePolicy.BrushKey
                : "ContentBackgroundBrush";
            if (window.TryFindResource(key) is not SolidColorBrush brush)
                return;

            var c = brush.Color;
            var glassColor = Color.FromArgb(ChildWindowSurfacePolicy.Alpha, c.R, c.G, c.B);

            // Подложка содержимого: внутри скругления вид не меняется, но вне него
            // больше ничего не заливается (клип контейнера + прозрачный фон окна).
            if (GetContentBorder(window) is { } content)
            {
                if (content.Background is not SolidColorBrush contentBrush || contentBrush.Color != glassColor)
                    content.Background = new SolidColorBrush(glassColor);
            }

            // Issue #195 (H3, исправление 1.0.1.170): решение о прозрачности фона окна
            // принимает ЕДИНАЯ политика WindowContentRoundingPolicy с полным набором
            // флагов среды — ровно как у главного окна. Фон прозрачный ТОЛЬКО там, где
            // пиксели композитятся (локальная Windows 11, Avalonia с композитором); в
            // RDP/системной рамке/непрозрачном режиме фон непрозрачен и равен подложке
            // темы, поэтому рассинхрон региона HWND/клипа невидим (нет чёрных/белых
            // треугольников за скруглением). Раньше здесь после вызова политики стояло
            // безусловное присваивание Transparent — оно перебивало политику и
            // возвращало «заливку» за скруглением у подчинённых окон (регресс 1.0.1.169).
            bool remoteSession = RemoteSessionDetector.IsRemoteSession();
            var desired = WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent(
                    GetFrameTracking(window)?.LastRadius ?? 0,
                    remoteSession,
                    systemFrame: UseSystemTitleBar,
                    opaqueMode: false)
                ? Colors.Transparent
                : glassColor;
            if (window.Background is not SolidColorBrush windowBrush || windowBrush.Color != desired)
                window.Background = new SolidColorBrush(desired);
        }

        /// <summary>
        /// Issue #195 (уточнение 1.0.1.158): <b>нужно ли скруглять окно своими
        /// средствами</b> — у окна есть собственный контейнер содержимого
        /// (<c>contentHost</c> диалога или <c>RootContentHost</c> главного окна), оно
        /// не развёрнуто, без системной рамки И DWM окно само НЕ скругляет
        /// (<see cref="IsDwmRoundingExpected"/> = false: Windows 10/RDP, выключенная
        /// композиция, DWM явно «не скруглять»). Только в этом режиме backdrop DWM
        /// запрещён, а скругление даёт регион HWND (<c>SetWindowRgn</c>). На Windows 11,
        /// где DWM скругляет окно сам, собственное скругление не нужно — доверяем
        /// системе (регресс 1.0.1.156: жёсткий регион давал «белый край» и заливку).
        /// </summary>
        private static bool OwnRoundingActive(Window window)
            => OwnRoundingExpected(window);

        /// <summary>
        /// Issue #195/#206 (1.0.2.2): «окно рисует собственное скругление» —
        /// предикат, который <b>НЕ зависит от момента регистрации</b> собственного
        /// каркаса (<c>FrameBorder</c>/<c>ContentBorder</c>/<c>ContentRoot</c>).
        /// От него зависят DWM-backdrop и системное скругление: если они вычисляются
        /// по признаку «каркас уже зарегистрирован» (<see cref="HasOwnRoundedChrome"/>),
        /// то на первом кадре (элементы ещё не зарегистрированы) включается
        /// прямоугольный backdrop DWM и снимается только на первом
        /// <c>WM_EXITSIZEMOVE</c> — «чёрная заливка» за скруглением главного окна
        /// (H1) «пропадает после первого перетаскивания». Условия:
        /// <list type="bullet">
        /// <item><c>!UseSystemTitleBar</c> — окно без системной рамки;</item>
        /// <item>окно не развёрнуто (углы прямые);</item>
        /// <item><c>ShowWindowFrame=true</c> — окно показывает свой каркас
        /// (регистрационно-независимый opt-out);</item>
        /// <item>DWM окно сам НЕ скругляет (<see cref="IsDwmRoundingExpected"/> = false:
        /// Windows 10/RDP, выключенная композиция).</item>
        /// </list>
        /// На локальной Windows 11 (<c>IsDwmRoundingExpected == true</c>) предикат
        /// ложен — backdrop/acrylic сохраняется, регресса нет.
        /// </summary>
        private static bool OwnRoundingExpected(Window window)
            => !UseSystemTitleBar
               && window.WindowState != WindowState.Maximized
               && GetShowWindowFrame(window);

        /// <summary>
        /// Issue #195: у окна есть наш собственный каркас (видимая рамка
        /// <c>WindowFrameBorder</c>, контейнер содержимого <c>contentHost</c> диалога
        /// либо корневой контейнер <c>RootContentHost</c> главного окна). Признак
        /// устойчив и не зависит от момента регистрации контейнера, поэтому политика
        /// скругления для главного и дочерних окон совпадает в любой момент (в т.ч. в
        /// RDP, где раньше главное окно могло получить <c>contentRadius=0</c>).
        /// Окна с <c>ShowWindowFrame=false</c> (без собственной рамки) каркаса не имеют.
        /// </summary>
        private static bool HasOwnRoundedChrome(Window window)
            => GetFrameBorder(window) is not null
               || GetContentBorder(window) is not null
               || GetContentRoot(window) is not null;

        /// <summary>
        /// Issue #195: синхронизирует системную «стеклянную» рамку
        /// (<c>WindowChrome.GlassFrameThickness</c>) с режимом скругления. При
        /// собственном скруглении (<paramref name="ownRounding"/> = true) расширенную
        /// рамку (<c>-1</c>) убираем (<c>0</c>): DWM не рисует свою прямоугольную
        /// подложку/белое ребро за пределами нашего скругления (в RDP DWM окно не
        /// клипует — это и давало «белый артефакт у рамки»). Когда скругление даёт DWM
        /// (Windows 11 локально), рамку возвращаем (<c>-1</c>) — для acrylic.
        /// Развёрнутое окно не трогаем: его рамкой управляет
        /// <see cref="UpdateGlassFrameForMaximize"/>.
        /// </summary>
        private static void ApplyGlassFrameThicknessForRounding(Window window, bool ownRounding)
        {
            try
            {
                if (window.WindowState == WindowState.Maximized)
                    return;
                var chrome = WindowChrome.GetWindowChrome(window);
                if (chrome is null)
                    return;
                // Issue #195/#206 (1.0.2.4): расширенная «стеклянная» рамка
                // (GlassFrameThickness=-1) выключена всегда — форму окна задаёт регион
                // HWND, а «стекло» на всю клиентскую область давало артефакты у кромки.
                double desired = 0;
                if (Math.Abs(chrome.GlassFrameThickness.Left - desired) > 0.01)
                    chrome.GlassFrameThickness = new Thickness(desired);
            }
            catch
            {
                // Рамка — косметика: при сбое останется прежнее значение.
            }
        }

        /// <summary>
        /// Issue #195 (уточнение 1.0.1.158): скругляет ли окно сам DWM — так, что
        /// собственное скругление (регион HWND, backdrop off) не требуется. Истинно,
        /// когда окно не развёрнуто, ОС скругляет окна (Windows 11, build >= 22000),
        /// композиция включена и DWM не сообщил «не скруглять». Если состояние
        /// <c>DWMWA_WINDOW_CORNER_STATE</c> недоступно (виртуализация), доверяем
        /// системному скруглению Windows 11 — именно этот путь на локальной машине
        /// рисует нормальные скругления с системной рамкой. Единый источник истины и
        /// для главного окна (<c>MainWindow.xaml.cs</c>).
        /// <para>
        /// Issue #195-A (цикл 1.0.2.7): безусловный запрет DWM-скругления в удалённом
        /// сеансе (RDP) УБРАН — решение принимается по фактическому состоянию
        /// <c>DWMWCS_ROUNDED</c> показанного окна (и в RDP тоже). Если хост RDP
        /// фактически скругляет окно, мы не мешаем ему регионом: кромку с
        /// антиалиасингом и системное ребро даёт DWM (лечит X4/X5/J).
        /// </para>
        /// </summary>
        public static bool IsDwmRoundingExpected(Window window)
        {
            try
            {
                if (window.WindowState == WindowState.Maximized)
                    return false;
                if (Environment.OSVersion.Version.Build < 22000)
                    return false;
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return true; // HWND ещё нет, но ОС — Windows 11: рассчитываем на DWM.
                if (!TryGetDwmCompositionEnabled())
                    return false;
                if (TryReadDwmCornerState(hwnd, out bool rounded, out _))
                    return rounded;
                return true; // Windows 11, состояние неизвестно — доверяем системному скруглению.
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Включает системный размытый фон: на Windows 11 — acrylic, при недоступности —
        /// mica; на старых Windows — blur-behind. Если ничего не удалось — полупрозрачный
        /// фон без размытия.
        /// <para>
        /// Issue #195 (уточнение 1.0.1.156): при собственном скруглении окна backdrop
        /// явно выключается (<c>DWMSBT_NONE</c>) — прямоугольная подложка DWM заливает
        /// четыре угла HWND за круглой рамкой («белая заливка»), и её не убирают ни клип
        /// WPF-элемента, ни регион <c>SetWindowRgn</c>.
        /// </para>
        /// </summary>
        private static void ApplySystemBackdrop(Window window)
        {
            // Issue #195/#206 (цикл 1.0.2.5): системный backdrop (acrylic/mica) разрешён
            // только в DWM-среде (локальная Windows 11 с композицией) — там окно
            // фактически скругляет DWM, и прямоугольная подложка обрезается по
            // системному скруглению. При собственном скруглении (регион HWND) backdrop
            // запрещён: прямоугольный слой DWM залил бы углы за регионом (H1/H3) и
            // «растягивался» бы при ресайзе (#206) — явно ставим DWMSBT_NONE.
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                if (Environment.OSVersion.Version.Build >= 22000)
                {
                    var mode = ResolveBackdropMode(window);
                    if (WindowBackdropModePolicy.AllowsSystemBackdrop(mode))
                    {
                        // DWM-среда: acrylic, при недоступности — mica (в пределах
                        // системного скругления; окно непрозрачно — backdrop у кромки).
                        int backdrop = DwmBackdropAcrylic;
                        if (DwmSetWindowAttribute(hwnd, DwmSystemBackdropType, ref backdrop, sizeof(int)) == 0)
                            return;
                        backdrop = DwmBackdropMica;
                        if (DwmSetWindowAttribute(hwnd, DwmSystemBackdropType, ref backdrop, sizeof(int)) == 0)
                            return;
                    }

                    // Собственное скругление/maximized/opt-out: явно снимаем backdrop,
                    // чтобы ранее включённый слой не «растягивался» с окном (#206).
                    int none = DwmBackdropNone;
                    DwmSetWindowAttribute(hwnd, DwmSystemBackdropType, ref none, sizeof(int));
                }
                // Blur-behind не включаем: фон окна непрозрачный.
            }
            catch
            {
                // Не блокируем: останется непрозрачный фон без размытия.
            }
        }

        /// <summary>
        /// Issue #195/#206 (1.0.2.3): ЕДИНАЯ точка применения режима окна — backdrop +
        /// corner preference + glass frame. Режим берётся из чистой политики
        /// <see cref="WindowBackdropModePolicy.Resolve"/> (один «авторитет» скругления и
        /// фона на окно). Фон/регион/клип применяет <see cref="ApplyFrameCornerRadius"/>
        /// (вызывается следом). Заменяет разрозненные <c>ApplySystemBackdrop</c>/
        /// <c>ApplyCornerPreference</c> из <c>OnWindowSourceInitialized</c> главного окна.
        /// </summary>
        public static void ApplyBackdropMode(Window window)
        {
            try
            {
                var mode = ResolveBackdropMode(window);
                // Системное скругление DWM и backdrop согласованы с единым режимом.
                ApplyCornerPreference(window);
                ApplySystemBackdrop(window);
                // Расширенную «стеклянную» рамку оставляем только там, где скругление
                // даёт DWM (DwmRounded); при своём скруглении (OwnRounded) она снята.
                ApplyGlassFrameThicknessForRounding(
                    window, ownRounding: mode == WindowBackdropMode.OwnRounded);
            }
            catch
            {
                // Режим окна — некритичное улучшение: не ломаем показ окна.
            }
        }

        /// <summary>
        /// Issue #195/#206 (1.0.2.3): считывает логические флаги среды и возвращает единый
        /// режим окна из чистой политики <see cref="WindowBackdropModePolicy"/> —
        /// единственный «авторитет» скругления и фона на окно.
        /// </summary>
        private static WindowBackdropMode ResolveBackdropMode(Window window)
            => WindowBackdropModePolicy.Resolve(ResolveBackdropInputs(window));

        /// <summary>
        /// Считывает логические флаги среды окна в единый набор входов политики режима
        /// (issue #195-A, цикл 1.0.2.8): используется и решателем режима
        /// (<see cref="ResolveBackdropMode"/>), и решением о системном скруглении DWM
        /// (<see cref="ApplyCornerPreference"/>) — оба всегда согласованы.
        /// </summary>
        private static WindowBackdropModePolicy.Inputs ResolveBackdropInputs(Window window)
        {
            bool maximized = window.WindowState == WindowState.Maximized;
            bool shown = IsWindowShown(window, out var hwnd);
            bool stateKnown = TryReadDwmCornerState(hwnd, out bool dwmRounded, out _);
            return new WindowBackdropModePolicy.Inputs(
                CompositionEnabled: TryGetDwmCompositionEnabled(),
                RemoteSession: RemoteSessionDetector.IsRemoteSession(),
                OsRoundsWindows: Environment.OSVersion.Version.Build >= 22000,
                Maximized: maximized,
                SystemFrame: UseSystemTitleBar,
                FrameOptOut: !GetShowWindowFrame(window),
                // Issue #195-A: состояние DWM достоверно только у показанного окна — до
                // показа DwmDoNotRound игнорируется политикой (гейт WindowShown).
                DwmDoNotRound: stateKnown && !dwmRounded,
                HasOwnChrome: HasOwnRoundedChrome(window),
                WindowShown: shown);
        }

        /// <summary>
        /// Синхронизирует скругление видимой рамки окна и полосы заголовка с фактическим
        /// системным скруглением углов DWM (issue #126). На Windows 11 DWM скругляет
        /// углы окна, и прямоугольная рамка «срезается» скруглённым клипом окна — линия
        /// по углам обрывается и выглядит неаккуратно. Рамке задаётся CornerRadius,
        /// совпадающий с системным радиусом (<see cref="DwmCornerRadius"/>), поэтому
        /// рамка рисуется ПО скруглению. Состояние читается из
        /// DWMWA_WINDOW_CORNER_STATE (фактическое значение DWM), при недоступности —
        /// оценка по версии ОС. Максимизированное окно DWM рисует с прямыми углами —
        /// радиусы рамки и шапки обнуляются. Если состояние DWM неизвестно (RDP/Windows
        /// 10), но композиция включена, рамка повторяет радиус собственного скруглённого
        /// содержимого (<see cref="WindowSizeMath.DefaultContentCornerRadius"/>), чтобы
        /// не оставаться квадратной вокруг скруглённых углов. Содержимое диалога
        /// (шапка + тело) скругляется и клипуется тем же радиусом, что и рамка, — рамка
        /// и содержимое совпадают. Окна с собственным каркасом (главное окно) и окна с
        /// <c>ShowWindowFrame=false</c> своего скругления не имеют: на Windows 10/RDP их
        /// рамка остаётся прямой (явный opt-out от «фантомного» скругления).
        /// </summary>
        private static void ApplyFrameCornerRadius(Window window)
            => ApplyFrameCornerRadius(window, "apply");

        /// <summary>
        /// Пересчитывает радиус рамки и верхних углов шапки по фактическому состоянию
        /// окна (issue #126). <paramref name="reason"/> попадает в диагностику, чтобы по
        /// журналу было видно, на каком событии радиус изменился (показ окна, смена
        /// темы/композиции, DPI, активация).
        /// <para>
        /// Решение принимает единая чистая политика
        /// <see cref="WindowSizeMath.ResolveFrameCornerRadius"/>: до показа окна состояние
        /// DWM недостоверно (часто DWMWCS_DO_NOT_ROUND) — используется оценка по версии ОС,
        /// а после показа радиус уточняется повторно. В RDP/Windows 10 (DWM не сообщает
        /// состояние) рамка повторяет радиус содержимого. Повторное присваивание
        /// CornerRadius выполняется только при реальном изменении радиуса — иначе рамка
        /// мерцала бы на каждом Activated.
        /// </para>
        /// </summary>
        private static void ApplyFrameCornerRadius(Window window, string reason)
        {
            try
            {
                // Issue #195 (уточнение 1.0.1.161): при КАЖДОМ пересчёте радиуса
                // синхронизируем состояние DWM с фактической политикой скругления.
                // Раньше ApplyCornerPreference/ApplySystemBackdrop вызывались только из
                // Apply и на смене темы/композиции/состояния, поэтому после смены
                // OwnRoundingActive/RemoteSession DWM мог остаться в прежнем режиме —
                // скруглять окно сам (DWMWCP_ROUND, системный радиус 8) и/или держать
                // включённый backdrop, который заливал углы за нашей рамкой 10 (H1:
                // «разные размеры скругления» и цветная заливка за рамкой). Теперь
                // режим DWM (скругление и подложка) всегда совпадает с вычисленным
                // радиусом и не рисуется поверх нашего скругления.
                ApplyCornerPreference(window);
                ApplySystemBackdrop(window);
                // Issue #195/#206 (1.0.2.2): backdrop синхронизирован с текущим
                // «своё скругление» — на WM_SIZE во время ресайза не переустанавливаем
                // атрибут DWM каждый кадр (см. EnsureDwmBackdropForbidden).
                if (GetFrameTracking(window) is { } backdropTracking)
                    backdropTracking.BackdropSyncedForOwnRounding = OwnRoundingExpected(window);

                bool maximized = window.WindowState == WindowState.Maximized;
                bool shown = IsWindowShown(window, out var hwnd);
                bool stateKnown = TryReadDwmCornerState(hwnd, out bool dwmRounded, out int cornerHr);
                bool osRounds = Environment.OSVersion.Version.Build >= 22000;
                bool compositionEnabled = TryGetDwmCompositionEnabled(out int compositionHr);
                // Issue #195: «своё скруглённое содержимое» определяется устойчивым
                // признаком наличия нашего каркаса (видимая рамка WindowFrameBorder,
                // контейнер содержимого contentHost или корневой контейнер ContentRoot),
                // а не моментом регистрации контейнера. Раньше главное окно в RDP могло
                // получить contentRadius=0 (ContentRoot ещё/уже не зарегистрирован в
                // момент пересчёта) и политика давала прямые углы — «основное окно с
                // углом, а дочерние со скруглением». Теперь главное и дочерние окна
                // всегда получают один и тот же радиус.
                double contentRadius = HasOwnRoundedChrome(window) ? FrameContentCornerRadius : 0;
                // Issue #195-A: ЕДИНЫЙ авторитет формы окна (System/OwnRegion/Square) —
                // один решатель на окно. corner preference, backdrop, регион, радиус и
                // рамка производны от него, поэтому два решателя не расходятся на первом
                // кадре (лечит A).
                var mode = ResolveBackdropMode(window);
                // Единая политика скругления (issue #126): чистая функция, покрытая
                // тестами. В RDP/Windows 10 DWM не сообщает состояние — рамка
                // повторяет радиус собственного содержимого, а не остаётся квадратной.
                var policy = WindowSizeMath.ResolveFrameCornerRadius(new WindowSizeMath.FrameRoundingInputs(
                    DwmStateKnown: stateKnown,
                    DwmRounded: dwmRounded,
                    WindowShown: shown,
                    Maximized: maximized,
                    CompositionEnabled: compositionEnabled,
                    OsRoundsWindows: osRounds,
                    ContentCornerRadius: contentRadius,
                    SystemRadius: DwmCornerRadius,
                    RemoteSession: RemoteSessionDetector.IsRemoteSession()));
                var radius = policy.Radius;

                // Issue #195-A/-D: решение о регионе — производная того же авторитета
                // формы. Регион применяется только в OwnRegion-режиме (policy=ContentRadius:
                // RDP/Win10/композиция off/DWM «не скруглять»). На Windows 11, где DWM
                // скругляет окно сам, регион НЕ применяется — жёсткий SetWindowRgn резал
                // сглаженную кромку и ломал системную тень.
                // Issue #195-X5 (1.0.2.11) / X7a (1.0.2.13): ЕДИНЫЙ чистый расчёт
                // геометрии скругления — диаметр региона HWND и радиус ВИДИМОЙ рамки
                // РАЗВЯЗАНЫ. Радиус рамки = радиус политики (НЕ выводится из
                // region.DiameterPixels). Зазор региона (RegionArcInsetPixels) снижен
                // (X7a), поэтому R_региона ≈ R_рамки: кромка региона больше не выходит
                // за дугу видимой рамки (инвариант R_региона ≤ R_рамки), полоса фона за
                // рамкой в верхних углах исчезает; жёсткая GDI-кромка не «резче» рамки —
                // внешняя часть AA-штриха не срезается (X5).
                var geometry = WindowSizeMath.ResolveOwnRoundedGeometry(
                    policy.Policy,
                    radius,
                    frameOptOut: !GetShowWindowFrame(window),
                    dpiScale: GetWindowDpiScale(window).X,
                    regionInsetPixels: RegionArcInsetPixels);

                // Регион остаётся авторитетом ФОРМЫ окна (SetWindowRgn); его диаметр не
                // больше дуги рамки (R_региона ≤ R_рамки) — регион не выступает за рамку.
                var region = new WindowSizeMath.WindowRegionResult(
                    geometry.RegionApply, geometry.RegionDiameterPixels);

                // Issue #195-C/-D/-E: рамка и шапка — производные авторитета формы.
                // В System (DwmRounded) свою рамку скрывает (ребро/тень рисует DWM),
                // в OwnRounded рисует радиусом ПОЛИТИКИ (не производным от региона);
                // рамка утолщена (X7b) — сплошная линия перекрывает кромку региона
                // (C/E в RDP), шапка не скругляется в software.
                double frameRadius = geometry.FrameRadiusDip;
                ApplyLayerCornerRadius(window, mode, frameRadius);

                // Issue #195-C: расширенную «стеклянную» рамку (GlassFrameThickness=-1)
                // выключаем всегда (см. ApplyGlassFrameThicknessForRounding) — форму окна
                // задаёт авторитет (DWM/регион), «стекло» на всю клиентскую область давало
                // артефакты у кромки и прямоугольную подложку за скруглением (H1/F).
                ApplyGlassFrameThicknessForRounding(
                    window, ownRounding: mode == WindowBackdropMode.OwnRounded);

                var tracking = GetFrameTracking(window);

                // Issue #206: запоминаем решение о регионе (Apply + диаметр) — оно
                // используется для пересчёта региона по готовому размеру окна (первый
                // кадр/смена DPI) без повторного опроса DWM/DPI. Диаметр — из единого
                // расчёта выше.
                if (tracking is not null)
                    tracking.LastRegion = region;
                bool ownRoundingActive = region.Apply;
                if (tracking is not null)
                {
                    // Issue #195: смена режима «своё скругление ↔ системное (DWM)» —
                    // сообщаем окну, чтобы оно переключило подложку (непрозрачная подложка
                    // против системной). Иначе после входа/выхода из RDP подложка осталась
                    // бы в прежнем режиме.
                    bool modeChanged = tracking.OwnRounding != ownRoundingActive;
                    tracking.OwnRounding = ownRoundingActive;
                    if (modeChanged)
                        tracking.OnOwnRoundingChanged?.Invoke();
                }
                bool regionApplied = ApplyWindowRegion(window, hwnd, region);
                // Страховка от «белых углов» (issue #126): подложка темы перенесена
                // на контейнер содержимого, а фон окна в режиме собственного
                // скругления прозрачный — даже если регион не сработал.
                if (GetContentBorder(window) is not null)
                    ApplyGlassBackground(window);

                // Issue #195-B (1.0.2.7): пересчёт скруглённого клипа самого внешнего
                // непрозрачного слоя при смене радиуса авторитета (DWM/регион) — углы
                // контента обрезаны тем же радиусом с первого кадра и при
                // перемещении/ресайзе (страховка от заливки за скруглением, X1/X3).
                if (GetContentBorder(window) is { } contentForClip)
                    ApplyContentHostRounding(window, contentForClip);
                if (GetContentRoot(window) is { } rootForClip)
                    ApplyOutermostOpaqueLayerClip(window, rootForClip);

                // outerClipRadius — фактический радиус клипа внешнего слоя (диагностика).
                double outerClipRadius = WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(
                    radius, maximized)
                    ? radius
                    : 0;

                double? previous = tracking?.LastRadius;
                bool changed = previous is null || Math.Abs(previous.Value - radius) > 0.01;
                if (changed)
                {
                    if (tracking != null)
                        tracking.LastRadius = radius;
                }

                // Видимость рамки (issue #126): при отсутствии системного ребра/тени
                // (Windows 10/RDP, выключенная композиция) усиливаем контраст рамки,
                // привязываем её к пикселям и добавляем линию тени. На Windows 11
                // политика возвращает прежнее поведение — привязку к BorderBrushColor.
                var frameVisual = GetFrameBorder(window) is { } visualFrame
                    ? ApplyWindowFrameVisual(window, visualFrame)
                    : default;
                double frameContrast = tracking?.LastFrameContrast ?? 0;

                LogFrameCornerRadius(window, reason, hwnd, shown, stateKnown, dwmRounded,
                    osRounds, compositionEnabled, contentRadius, maximized, radius, policy.Policy,
                    previous, changed, IsRemoteSession(), frameVisual, frameContrast,
                    regionApplied, region, cornerHr, compositionHr,
                    DescribeWindowBackground(window), outerClipRadius);
            }
            catch
            {
                // Скругление — некритичное улучшение: не ломаем показ окна.
            }
        }

        /// <summary>
        /// Issue #195-C/-D/-E: рамка и полоса заголовка — производные авторитета формы
        /// (<paramref name="mode"/>).
        /// <list type="bullet">
        /// <item><see cref="WindowBackdropMode.DwmRounded"/> — форму даёт DWM: собственная
        /// рамка скрывается (ребро/тень рисует система) — лечит B/C/E локально;</item>
        /// <item><see cref="WindowBackdropMode.OwnRounded"/> — рамка рисуется строго ВНУТРИ
        /// формы (без инсета <c>FrameStrokeInset</c>) радиусом фактического региона
        /// (<paramref name="radius"/> = диаметр/2/DPI), поэтому арка рамки совпадает с аркой
        /// региона и линия не «обрывается» на скруглении (C/E в RDP).</item>
        /// </list>
        /// Полоса заголовка НЕ скругляется в software (<c>CornerRadius = 0</c>): верхние углы
        /// окна обрезает сам авторитет, поэтому нет двойного скругления внизу шапки (H2/D).
        /// </summary>
        // В режиме HWND-региона видимый край снаружи дуги должен иметь цвет
        // рамки. GDI обрезает внешний контур, WPF сглаживает внутреннюю дугу.
        private static readonly ConditionalWeakTable<Border, Path> CornerFills = new();

        private static void SyncCornerFill(Border frame, bool enabled)
        {
            if (!enabled)
            {
                if (CornerFills.TryGetValue(frame, out var existing))
                    existing.Visibility = Visibility.Collapsed;
                return;
            }
            if (frame.Parent is not Grid parent)
                return;

            var fill = CornerFills.GetValue(frame, border =>
            {
                var path = new Path { IsHitTestVisible = false, Focusable = false };
                path.SetBinding(Shape.FillProperty, new Binding(nameof(Border.BorderBrush)) { Source = border });
                Panel.SetZIndex(path, Panel.GetZIndex(border));
                parent.Children.Add(path);
                border.SizeChanged += (_, _) => UpdateCornerFill(border, path);
                return path;
            });
            fill.Visibility = frame.Visibility;
            UpdateCornerFill(frame, fill);
        }

        private static void UpdateCornerFill(Border frame, Path fill)
        {
            if (fill.Visibility != Visibility.Visible || frame.ActualWidth <= 0 || frame.ActualHeight <= 0)
                return;
            var bounds = new Rect(frame.RenderSize);
            var radius = frame.CornerRadius.TopLeft;
            var corners = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(bounds), new RectangleGeometry(bounds, radius, radius));
            corners.Freeze();
            fill.Data = corners;
        }

        private static void ApplyLayerCornerRadius(
            Window window, WindowBackdropMode mode, double radius)
        {
            try
            {
                if (GetFrameBorder(window) is { } frame)
                {
                    // Issue #195-C: в System-режиме ребро/тень рисует DWM — своя рамка скрыта.
                    var visibility = mode == WindowBackdropMode.DwmRounded
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                    if (frame.Visibility != visibility)
                        frame.Visibility = visibility;

                    frame.CornerRadius = new CornerRadius(radius);
                    SyncCornerFill(frame, mode == WindowBackdropMode.OwnRounded && radius > 0);
                    // Issue #195-D: рамка строго внутри формы — без инсета FrameStrokeInset
                    // (он сдвигал внешний край штриха внутрь ~на 1 px: «рамка на пиксель
                    // меньше» — E).
                    frame.Margin = new Thickness(0);
                    frame.SnapsToDevicePixels = true;
                }

                // Issue #195-E: шапка не скругляется в software, когда форму задаёт
                // авторитет (DWM/регион) — нет двойного скругления внизу заголовка (H2).
                if (GetTitleBarBorder(window) is { } bar)
                    bar.CornerRadius = new CornerRadius(0);

                // Линия тени (issue #126) следует тому же контуру.
                if (GetFrameBorder(window) is { } frameForShadow)
                    UpdateOuterShadowLine(window, frameForShadow,
                        GetFrameTracking(window)?.LastFrameVisual?.AddOuterShadowLine ?? false);
            }
            catch
            {
                // Рамка — косметика: при сбое останется прежний радиус.
            }
        }

        /// <summary>
        /// Применяет (или снимает) регион окна со скруглёнными углами (issue #126).
        /// Решение принимает чистая политика <see cref="WindowSizeMath.ResolveWindowRegion"/>:
        /// регион нужен только там, где скругление рисуем мы сами (Windows 10/RDP,
        /// выключенная композиция), и снимается на Windows 11 с системным скруглением,
        /// в maximized и при opt-out — иначе пропала бы системная тень DWM.
        /// <para>
        /// Регион задаётся в координатах HWND, поэтому пересоздаётся при изменении
        /// размера/DPI и не пересоздаётся, если диаметр и размер окна не изменились
        /// (иначе окно мигало бы на каждом Activated). Диаметр — в физических
        /// пикселях, <c>CreateRoundRectRgn</c> не включает правую/нижнюю границу,
        /// поэтому ширина/высота увеличены на 1 пиксель.
        /// </para>
        /// </summary>
        /// <param name="redraw">
        /// Issue #206: перерисовывать ли окно после смены региона (<c>bRedraw</c>).
        /// На время перетаскивания размера — <c>false</c> (без мерцания), при обычном
        /// пересчёте и по завершении ресайза — <c>true</c>.
        /// </param>
        /// <param name="force">
        /// Issue #206: применить регион даже если диаметр и размер не изменились
        /// (обойти дедупликацию) — нужно для финальной перерисовки по WM_EXITSIZEMOVE.
        /// </param>
        /// <returns><c>true</c>, если регион фактически применён.</returns>
        private static bool ApplyWindowRegion(
            Window window, IntPtr hwnd, WindowSizeMath.WindowRegionResult region,
            bool redraw = true, bool force = false)
        {
            try
            {
                var tracking = GetFrameTracking(window);
                if (hwnd == IntPtr.Zero)
                    return false;

                if (!region.Apply)
                {
                    // Windows 11 с системным скруглением, maximized, opt-out или
                    // прямые углы: регион снимаем (в т.ч. оставшийся от прежнего
                    // состояния окна), чтобы вернуть системную тень/анимацию.
                    if (tracking is { RegionApplied: true })
                        SetWindowRgn(hwnd, IntPtr.Zero, true);
                    if (tracking is not null)
                    {
                        tracking.RegionApplied = false;
                        tracking.RegionDiameter = 0;
                        tracking.RegionWidth = 0;
                        tracking.RegionHeight = 0;
                    }
                    return false;
                }

                if (!GetWindowRect(hwnd, out var rect))
                    return false;

                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;
                if (width <= 0 || height <= 0)
                    return false;

                // WindowChrome может заменить регион при первой компоновке.
                // Проверяем HWND даже при совпадении размеров с кэшем.
                if (!force && tracking is { RegionApplied: true } &&
                    tracking.RegionDiameter == region.DiameterPixels &&
                    tracking.RegionWidth == width &&
                    tracking.RegionHeight == height &&
                    (region.DiameterPixels < 4 || GetWindowRgnBox(hwnd, out _) == ComplexRegion))
                {
                    return true;
                }

                // +1 по правой/нижней границе: CreateRoundRectRgn не включает её,
                // иначе срезался бы край окна (1 физический пиксель).
                IntPtr hrgn = CreateRoundRectRgn(
                    0, 0, width + 1, height + 1, region.DiameterPixels, region.DiameterPixels);
                if (hrgn == IntPtr.Zero)
                    return false;

                if (SetWindowRgn(hwnd, hrgn, redraw) == 0)
                {
                    // Система не забрала владение регионом — освобождаем сами,
                    // иначе утечка GDI-объекта на каждом пересчёте.
                    DeleteObject(hrgn);
                    return false;
                }

                // После успешного SetWindowRgn регион принадлежит системе —
                // DeleteObject для него не вызывается.
                if (tracking is not null)
                {
                    tracking.RegionApplied = true;
                    tracking.RegionDiameter = region.DiameterPixels;
                    tracking.RegionWidth = width;
                    tracking.RegionHeight = height;
                }
                return true;
            }
            catch
            {
                // Регион — страховка от «белых углов»: при сбое остаётся
                // прозрачный фон окна и клип содержимого.
                return false;
            }
        }

        /// <summary>
        /// Issue #206 «Заливка поплыла»: синхронный пересчёт ТОЛЬКО региона окна при
        /// изменении размера — без повторного опроса DWM/DPI и без пересчёта радиуса.
        /// Диаметр и решение берутся из последнего расчёта
        /// <see cref="WindowSizeMath.ResolveWindowRegion"/> (единый источник радиуса),
        /// сохранённого в <see cref="FrameCornerTracking.LastRegion"/>.
        /// <para>
        /// Вызывается ПРЯМО из WndProc (WM_SIZE/WM_ENTERSIZEMOVE/WM_EXITSIZEMOVE),
        /// поэтому регион соответствует новому размеру в том же сообщении, а не в
        /// следующем кадре. Ранее пересчёт откладывался через
        /// <c>Dispatcher.BeginInvoke</c>, и в модальном цикле перетаскивания размера
        /// регион «отставал» от фактического размера окна — подложка за скруглением
        /// то искажалась, то растягивалась до края (в RDP особенно заметно).
        /// </para>
        /// </summary>
        /// <param name="window">Окно, которому принадлежит регион.</param>
        /// <param name="redraw">
        /// Перерисовывать ли окно после смены региона. На время перетаскивания размера —
        /// <c>false</c> (без мерцания), по завершении — <c>true</c>.
        /// </param>
        /// <param name="force">
        /// Применить регион даже при неизменных размере/диаметре (финальная
        /// перерисовка по WM_EXITSIZEMOVE).
        /// </param>
        private static void ResizeWindowRegion(Window window, bool redraw, bool force = false)
        {
            try
            {
                var tracking = GetFrameTracking(window);
                if (tracking is null || tracking.Closed || tracking.RegionUpdateInProgress)
                    return;
                // Регион нужен только там, где скругление рисуем мы сами
                // (policy=ContentRadius): на Windows 11/maximized/opt-out решение
                // Apply=false — пересчёт не нужен.
                if (!tracking.LastRegion.Apply)
                    return;
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                tracking.RegionUpdateInProgress = true;
                try
                {
                    ApplyWindowRegion(window, hwnd, tracking.LastRegion, redraw, force);
                }
                finally
                {
                    tracking.RegionUpdateInProgress = false;
                }
            }
            catch
            {
                // Регион — страховка от «белых углов»: при сбое остаётся клип
                // содержимого и прозрачный фон окна.
            }
        }

        /// <summary>
        /// Issue #206-A: снимает регион окна на время интерактивного перетаскивания
        /// размера (<c>SetWindowRgn(hwnd, null, false)</c>) — окно прямоугольное, и
        /// регион НЕ пересоздаётся на каждом <c>WM_SIZE</c> (нет «тряски»/jitter, в RDP
        /// особенно). Финальное применение региона — на <c>WM_EXITSIZEMOVE</c>.
        /// </summary>
        private static void RemoveWindowRegion(Window window)
        {
            try
            {
                var tracking = GetFrameTracking(window);
                if (tracking is null || tracking.Closed)
                    return;
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;
                if (tracking.RegionApplied)
                    SetWindowRgn(hwnd, IntPtr.Zero, false);
                tracking.RegionApplied = false;
                tracking.RegionDiameter = 0;
                tracking.RegionWidth = 0;
                tracking.RegionHeight = 0;
            }
            catch
            {
                // Регион — косметика: при сбое окно останется прежней формы.
            }
        }

        /// <summary>
        /// Issue #195/#206 (1.0.2.2): гарантирует, что при собственном скруглении
        /// прямоугольный backdrop DWM снят (<c>DWMSBT_NONE</c>) — пересинхронизирует
        /// системное скругление и подложку с фактической политикой
        /// <see cref="OwnRoundingExpected"/>. Вызывается при входе в интерактивный
        /// ресайз (<c>WM_ENTERSIZEMOVE</c>) и на <c>WM_SIZE</c>: иначе включённый
        /// backdrop «растягивался» бы вместе с окном — дефект #206 «заливка поплыла»
        /// (в RDP особенно заметно). Идемпотентно: повторный вызов для того же режима
        /// не трогает DWM (<see cref="FrameCornerTracking.BackdropSyncedForOwnRounding"/>).
        /// </summary>
        private static void EnsureDwmBackdropForbidden(Window window)
        {
            try
            {
                var tracking = GetFrameTracking(window);
                bool expected = OwnRoundingExpected(window);
                if (tracking is { BackdropSyncedForOwnRounding: var synced } && synced == expected)
                    return;
                ApplyCornerPreference(window);
                ApplySystemBackdrop(window);
                if (tracking is not null)
                    tracking.BackdropSyncedForOwnRounding = expected;
            }
            catch
            {
                // Backdrop — косметика: сбой не должен ломать ресайз.
            }
        }

        /// <summary>
        /// Показано ли окно фактически (есть HWND, WPF-видимость и WS_VISIBLE).
        /// До первого показа состояние DWM недостоверно (issue #126).
        /// </summary>
        private static bool IsWindowShown(Window window, out IntPtr hwnd)
        {
            hwnd = IntPtr.Zero;
            try
            {
                hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return false;
                return window.IsVisible && IsWindowVisible(hwnd);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Читает фактическое состояние скругления углов окна у DWM
        /// (DWMWA_WINDOW_CORNER_STATE). Возвращает <c>true</c>, если DWM ответил
        /// известным состоянием (<c>DWMWCS_ROUNDED</c>/<c>DWMWCS_DO_NOT_ROUND</c>);
        /// иначе состояние неизвестно и решение принимает
        /// <see cref="WindowSizeMath.ResolveFrameCornerRadius"/> (радиус содержимого
        /// на RDP/Windows 10). На Windows 10 (build < 22000) атрибут не
        /// поддерживается — состояние всегда неизвестно, без ложного «do-not-round».
        /// </summary>
        private static bool TryReadDwmCornerState(IntPtr hwnd, out bool rounded, out int hresult)
        {
            rounded = false;
            hresult = 0;
            if (Environment.OSVersion.Version.Build < 22000 || hwnd == IntPtr.Zero)
                return false;
            try
            {
                // Код возврата DwmGetWindowAttribute не глушим: он попадает в строку
                // журнала frame-corner (dwmCornerHr=…), но сбой не ломает отрисовку.
                hresult = DwmGetWindowAttribute(hwnd, DwmWindowCornerState, out int state, sizeof(int));
                if (hresult != 0)
                    return false;
                if (state == DwmStateRounded)
                {
                    rounded = true;
                    return true;
                }
                if (state == DwmStateDoNotRound)
                {
                    rounded = false;
                    return true;
                }
            }
            catch
            {
                // Не удалось прочитать состояние — решение примет оценка по версии ОС.
            }
            return false;
        }

        /// <summary>
        /// Включена ли композиция DWM (issue #126). На Windows 8+ композиция включена
        /// всегда, но в RDP/при отключённых эффектах она может быть недоступна — тогда
        /// системного скругления нет и рамку не нужно скруглять «наугад». Если API
        /// недоступен, считаем композицию включённой (современные ОС).
        /// </summary>
        private static bool TryGetDwmCompositionEnabled()
            => TryGetDwmCompositionEnabled(out _);

        /// <summary>
        /// Включена ли композиция DWM, с кодом возврата API (issue #126): код пишется
        /// в журнал frame-corner (dwmCompositionHr=…), но сбой не ломает отрисовку —
        /// при недоступном API считаем композицию включённой (современные ОС).
        /// </summary>
        private static bool TryGetDwmCompositionEnabled(out int hresult)
        {
            hresult = 0;
            try
            {
                hresult = DwmIsCompositionEnabled(out bool enabled);
                if (hresult == 0)
                    return enabled;
            }
            catch
            {
                // API недоступен — на поддерживаемых ОС композиция включена.
            }
            return true;
        }

        /// <summary>
        /// Пишет в журнал (категория <see cref="LogCategory.Themes"/>) диагностику
        /// скругления рамки: тип окна, наличие HWND, фактическое состояние DWM,
        /// состояние композиции, радиус содержимого, вычисленный радиус, причину
        /// пересчёта и принятую политику (issue #126). При выключенной категории
        /// INFO-запись не пишется; предупреждение — только при реальной проблеме:
        /// показанное окно на Windows 11, но DWM не сообщил состояние, либо поздний
        /// пересчёт изменил радиус (исходный дефект — рамка была рассчитана до показа).
        /// </summary>
        private static void LogFrameCornerRadius(
            Window window, string reason, IntPtr hwnd, bool shown, bool stateKnown, bool dwmRounded,
            bool osRounds, bool compositionEnabled, double contentRadius, bool maximized, double radius,
            WindowSizeMath.FrameCornerPolicy policy, double? previous, bool changed,
            bool remote, WindowFrameVisual frameVisual, double frameContrast,
            bool regionApplied, WindowSizeMath.WindowRegionResult region,
            int cornerHr, int compositionHr, string windowBackground, double outerClipRadius)
        {
            try
            {
                // Issue #195 (1.0.1.161): признак удалённого сеанса для журнала — видно,
                // почему детектор признал сеанс удалённым (sm-remote-session /
                // sm-remote-control / wts-remote-protocol / local).
                RemoteSessionDetector.IsRemoteSession(out var remoteReason);

                // Issue #195: диагностика настоящей причины «белой заливки в углах» —
                // фактический фон окна (тип/альфа), навешен ли скруглённый клип на самый
                // внешний непрозрачный слой (contentHost/ContentRoot) и применён ли
                // регион HWND. По этим полям однозначно видно, какой слой непрозрачен.
                var message =
                    $"frame-corner reason={reason} window={window.GetType().Name} " +
                    $"hwnd=0x{hwnd.ToInt64():X} shown={shown} " +
                    $"dwmState={(stateKnown ? (dwmRounded ? "rounded" : "do-not-round") : "unknown")} " +
                    $"osRounds={osRounds} compositionEnabled={compositionEnabled} " +
                    $"dwmCornerHr=0x{cornerHr:X8} dwmCompositionHr=0x{compositionHr:X8} " +
                    $"contentRadius={contentRadius:0.#} maximized={maximized} " +
                    $"radius={radius:0.#} policy={policy} " +
                    // Issue #195: единый источник скругления (own = регион HWND +
                    // клип внешнего слоя, dwm = системное скругление, none = прямые углы)
                    // и фактическая толщина «стеклянной» рамки DWM — по ним видно, что
                    // при своём скруглении расширенная рамка снята (glassFrame=0).
                    $"roundingSource={DescribeRoundingSource(policy)} " +
                    $"glassFrame={DescribeGlassFrame(window)} " +
                    $"previous={(previous.HasValue ? previous.Value.ToString("0.#") : "-")} " +
                    $"changed={changed} remote={remote} " +
                    // Issue #195 (1.0.1.161): каким признаком сеанс признан удалённым.
                    $"remoteReason={remoteReason} " +
                    $"frameThickness={frameVisual.ThicknessDip:0.#} " +
                    $"frameContrast={frameContrast:0.00} " +
                    // Issue #195/206-0 (1.0.2.5): фактический цвет видимой рамки — по нему
                    // видно, что в светлой теме рамка берётся из темы (BorderBrushColor),
                    // а не «усиленный белый» (R3).
                    $"frameBrush={DescribeBrush(GetFrameBorder(window)?.BorderBrush)} " +
                    $"frameStrengthened={frameVisual.StrengthenContrast} " +
                    $"frameShadowLine={frameVisual.AddOuterShadowLine} " +
                    $"ownRounding={contentRadius > 0} " +
                    // Issue #195 (1.0.1.156): фон самого окна (тип+альфа), прозрачность
                    // окна и фактический backdrop DWM — по ним видно настоящую причину
                    // «белой заливки» в углах (прямоугольная подложка backdrop).
                    $"allowsTransparency={window.AllowsTransparency} " +
                    $"backdropType={TryReadDwmInt(hwnd, DwmSystemBackdropType)} " +
                    $"cornerPreference={TryReadDwmInt(hwnd, DwmWindowCornerPreference)} " +
                    $"regionApplied={regionApplied} " +
                    $"regionRadius={(regionApplied ? radius : 0):0.#} " +
                    $"regionDiameter={(regionApplied ? region.DiameterPixels : 0)} " +
                    $"windowBackground={windowBackground} " +
                    // Issue #195 (1.0.1.156): фон контейнеров содержимого — на них
                    // должна лежать подложка темы (обрезанная по скруглению).
                    $"contentHostBackground={DescribeElementBackground(GetContentBorder(window))} " +
                    $"contentRootBackground={DescribeElementBackground(GetContentRoot(window))} " +
                    // Issue #195 (регресс 1.0.1.163): CornerRadius контейнера содержимого
                    // (только нижние углы, напр. 0,0,10,10) — видно, что верхние углы
                    // окна скругляет шапка, а не контейнер «сам по себе».
                    $"contentCornerRadius={DescribeContentCornerRadius(window)} " +
                    $"contentClipRadius={outerClipRadius:0.#} " +
                    $"contentHostClip={(GetContentBorder(window) is { } cb ? GetClipCornerRadius(cb) : 0):0.#} " +
                    $"contentRootClip={(GetContentRoot(window) is { } cr ? GetClipCornerRadius(cr) : 0):0.#} " +
                    $"frameOptOut={!GetShowWindowFrame(window)}";

                if (Log.Info(LogCategory.Themes, message))
                    return;

                // Диагностика проблемы должна попадать в журнал и при выключенных
                // категориях. Предупреждаем только о реальных аномалиях и не чаще
                // одного раза на окно — иначе Activated/DPI спамили бы журнал:
                //  * показанное окно, но DWM не сообщил состояние (RDP/нет композиции);
                //  * поздний пересчёт изменил радиус (исходный дефект #126 — рамка была
                //    рассчитана до показа окна). Штатные переходы Apply/StateChanged
                //    (максимизация, восстановление) сюда не входят.
                var tracking = GetFrameTracking(window);
                bool lateReason = reason is not "apply" and not "state-changed";
                // На Windows 10 атрибут состояния DWM не поддерживается — это норма,
                // а не аномалия: предупреждаем только на Windows 11 (osRounds).
                bool unknownStateFirstTime = osRounds && shown && !maximized && !stateKnown &&
                                             tracking is { WarnedUnknownState: false };
                if (unknownStateFirstTime)
                    tracking!.WarnedUnknownState = true;
                bool anomaly = unknownStateFirstTime ||
                               (shown && changed && previous.HasValue && lateReason);
                if (anomaly)
                    AppServices.TryGetService<IAppLogger>()?.Warn($"[{LogCategory.Themes}] {message}");
            }
            catch
            {
                // Логирование не должно ломать показ окна.
            }
        }

        /// <summary>
        /// Применяет видимость рамки окна (issue #126). Если DWM рисует собственное
        /// ребро/тень (Windows 11), остаётся прежняя привязка рамки к ресурсу темы
        /// <c>BorderBrushColor</c> — поведение Windows 11 не меняется. Иначе цвет
        /// рамки поднимается до WCAG-контраста ≥ 3:1 к фону содержимого, рамка
        /// привязывается к пикселям, а рядом добавляется полупрозрачная линия тени.
        /// Решение принимает чистая политика <see cref="WindowFramePolicy.Resolve"/>.
        /// </summary>
        private static WindowFrameVisual ApplyWindowFrameVisual(Window window, Border frame)
        {
            try
            {
                // Issue #195-C: в System-режиме (DwmRounded) ребро/тень рисует DWM —
                // собственная рамка скрыта; в регион-режиме/прямых углах — видима.
                var mode = ResolveBackdropMode(window);
                var desiredVisibility = mode == WindowBackdropMode.DwmRounded
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                if (frame.Visibility != desiredVisibility)
                    frame.Visibility = desiredVisibility;

                var (frameColor, backgroundColor) = ReadFrameThemeColors(window);
                var hwnd = TryGetWindowHandle(window);
                bool stateKnown = TryReadDwmCornerState(hwnd, out bool dwmRounded, out _);
                var inputs = new WindowFrameInputs(
                    CompositionEnabled: TryGetDwmCompositionEnabled(),
                    OsRoundsWindows: Environment.OSVersion.Version.Build >= 22000,
                    DwmStateKnown: stateKnown,
                    DwmRounded: dwmRounded,
                    Maximized: window.WindowState == WindowState.Maximized,
                    RemoteSession: IsRemoteSession(),
                    DpiScale: GetWindowDpiScale(window).X,
                    // Issue #195-C (1.0.2.7): видимость/цвет рамки пришпилены к
                    // авторитету формы. В DwmRounded ребро рисует DWM (StrengthenContrast
                    // false, цвет из темы — не белый), в OwnRounded рамка видима внутри
                    // формы. Для Square — прежняя логика по флагам среды (null).
                    AuthorityDwmDrawsEdge: mode == WindowBackdropMode.DwmRounded
                        ? true
                        : mode == WindowBackdropMode.OwnRounded
                            ? false
                            : null);
                var visual = WindowFramePolicy.Resolve(inputs);

                var tracking = GetFrameTracking(window);
                var colors = (Frame: PackColor(frameColor), Background: PackColor(backgroundColor));
                if (tracking is { LastFrameVisual: { } lastVisual, LastFrameColors: { } lastColors } &&
                    lastVisual == visual && lastColors == colors)
                {
                    // Решение и цвета не изменились — не переустанавливаем кисть,
                    // иначе рамка мерцала бы на каждом Activated/DPI.
                    return visual;
                }

                if (visual.StrengthenContrast)
                {
                    var strengthened = WindowFramePolicy.EnsureContrast(
                        frameColor, backgroundColor, WindowFramePolicy.MinContrastRatio);
                    frame.BorderBrush = new SolidColorBrush(
                        Color.FromRgb(strengthened.R, strengthened.G, strengthened.B));
                }
                else
                {
                    // Поведение Windows 11: рамка перекрашивается из темы (issue #126).
                    frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");
                }

                frame.BorderThickness = new Thickness(visual.ThicknessDip);
                frame.SnapsToDevicePixels = visual.SnapToPixels;
                frame.UseLayoutRounding = visual.SnapToPixels;
                UpdateOuterShadowLine(window, frame, visual.AddOuterShadowLine);

                if (tracking is not null)
                {
                    tracking.LastFrameVisual = visual;
                    tracking.LastFrameColors = colors;
                    tracking.LastFrameContrast = WindowFramePolicy.ContrastRatio(
                        visual.StrengthenContrast
                            ? WindowFramePolicy.EnsureContrast(
                                frameColor, backgroundColor, WindowFramePolicy.MinContrastRatio)
                            : frameColor,
                        backgroundColor);
                }

                return visual;
            }
            catch
            {
                // Видимость рамки — некритичное улучшение: не ломаем показ окна.
                return default;
            }
        }

        /// <summary>Фактические цвета рамки и фона содержимого из ресурсов темы (issue #126).</summary>
        private static (WindowFrameColor Frame, WindowFrameColor Background) ReadFrameThemeColors(Window window)
        {
            var frame = ReadColorResource(window, "BorderColor");
            if (frame is null && window.TryFindResource("BorderBrushColor") is SolidColorBrush frameBrush)
                frame = frameBrush.Color;

            var background = ReadColorResource(window, "ContentBackgroundColor");
            if (background is null && window.TryFindResource("ContentBackgroundBrush") is SolidColorBrush backgroundBrush)
                background = backgroundBrush.Color;

            return (
                ToFrameColor(frame ?? Color.FromRgb(0xE2, 0xE8, 0xF0)),
                ToFrameColor(background ?? Color.FromRgb(0xF1, 0xF5, 0xF9)));
        }

        private static Color? ReadColorResource(Window window, string key)
            => window.TryFindResource(key) is Color color ? color : null;

        private static WindowFrameColor ToFrameColor(Color color) => new(color.R, color.G, color.B);

        private static uint PackColor(WindowFrameColor color)
            => ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;

        private static IntPtr TryGetWindowHandle(Window window)
        {
            try
            {
                return new System.Windows.Interop.WindowInteropHelper(window).Handle;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        /// <summary>
        /// Дополнительная полупрозрачная линия тени рядом с рамкой (issue #126):
        /// создаётся один раз и только когда DWM не рисует собственное ребро/тень.
        /// Линия не перехватывает мышь (ZIndex 1999 — под видимой рамкой) и
        /// скрывается в maximized-окне, чтобы не «утолщать» рамку у краёв экрана.
        /// </summary>
        private static void UpdateOuterShadowLine(Window window, Border frame, bool visible)
        {
            try
            {
                var line = GetOuterShadowLine(window);
                if (line is null)
                {
                    if (!visible)
                        return;
                    if (frame.Parent is not Panel host)
                        return;
                    line = new Border
                    {
                        IsHitTestVisible = false,
                        Focusable = false,
                        // Линия рисуется сразу под видимой рамкой (на 1 DIP внутрь),
                        // поэтому остаётся видимой на любом DPI и не обрезается
                        // границей клиентской области окна.
                        BorderThickness = new Thickness(1),
                        Margin = new Thickness(1),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x00, 0x00))
                    };
                    SetOuterShadowLine(window, line);
                    Panel.SetZIndex(line, 1999);
                    host.Children.Add(line);
                }

                line.CornerRadius = frame.CornerRadius;
                line.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
            catch
            {
                // Линия тени — косметика: при сбое остаётся усиленная рамка.
            }
        }

        /// <summary>
        /// Подписывается на события окна, после которых радиус рамки мог устареть
        /// (issue #126): <c>ContentRendered</c> (окно реально показано),
        /// <c>Activated</c>, <c>DpiChanged</c> и сообщения DWM о смене темы/композиции.
        /// Дополнительно ставит отложенный повтор (1 кадр и ~200 мс), чтобы поймать
        /// медленное применение скругления DWM (холодный старт, RDP, виртуализация).
        /// Идемпотентно: повторный вызов не дублирует подписки.
        /// </summary>
        private static void HookFrameCornerTracking(Window window)
        {
            if (GetFrameTracking(window) is not null)
                return;

            var tracking = new FrameCornerTracking();
            SetFrameTracking(window, tracking);

            try
            {
                window.Loaded += (_, _) => RefreshFrameCornerRadius(window, "loaded");
                window.ContentRendered += (_, _) => ScheduleFrameCornerRadiusRefresh(window);
                window.Activated += (_, _) => RefreshFrameCornerRadius(window, "activated");
                window.DpiChanged += (_, _) => RefreshFrameCornerRadius(window, "dpi-changed");
                window.Closed += (_, _) =>
                {
                    tracking.Closed = true;
                    tracking.StopTimer();
                };
            }
            catch
            {
                // Подписки — диагностическое улучшение: сбой не ломает окно.
            }

            if (new System.Windows.Interop.WindowInteropHelper(window).Handle == IntPtr.Zero)
                window.SourceInitialized += (_, _) => HookFrameCornerMessages(window);
            else
                HookFrameCornerMessages(window);

            // Окно могло быть показано до применения стиля (например, главное окно,
            // оформленное собственными средствами): планируем повтор сразу.
            if (window.IsVisible)
                ScheduleFrameCornerRadiusRefresh(window);
        }

        /// <summary>
        /// Ставит хук HwndSource на WM_THEMECHANGED и WM_DWMCOMPOSITIONCHANGED:
        /// после смены системной темы или режима композиции (включение/выключение
        /// эффектов, вход/выход из RDP) DWM может пересоздать скругление — рамка
        /// должна обновиться без перезапуска приложения (issue #126). Обработка
        /// откладывается через Dispatcher, чтобы не трогать визуал внутри WndProc.
        /// </summary>
        private static void HookFrameCornerMessages(Window window)
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;
                System.Windows.Interop.HwndSource.FromHwnd(hwnd)?.AddHook((_, msg, _, _, ref handled) =>
                {
                    // Регион окна (issue #126) задан в координатах HWND: после
                    // изменения размера его нужно пересоздать, иначе углы обрежутся
                    // по прежнему размеру окна.
                    if (msg == WmSize)
                    {
                        // Issue #195-D/-206-A (1.0.2.7): форма окна НЕ переключается на
                        // границах ресайза. Во время интерактивного перетаскивания
                        // размера регион обновляется ТИХО (bRedraw=false, без записей
                        // DWM-атрибутов) — окно остаётся скруглённым, нет «тряски».
                        // Вне ресайза регион подтверждается по готовому размеру окна
                        // (первый кадр/смена DPI) с перерисовкой.
                        var resizing = GetFrameTracking(window)?.Resizing == true;
                        ResizeWindowRegion(window, redraw: !resizing);
                        return IntPtr.Zero;
                    }

                    // Issue #195-D (1.0.2.7): начало интерактивного перетаскивания
                    // размера — регион НЕ снимается (форма окна остаётся скруглённой при
                    // перемещении/ресайзе, нет «прыжков» прямоугольник↔скругление). Записи
                    // DWM-атрибутов не делаем (backdrop уже NONE всегда) — нет
                    // рекомпозиции DWM (лечит J).
                    if (msg == WmEnterSizeMove)
                    {
                        if (GetFrameTracking(window) is { } enterTracking)
                            enterTracking.Resizing = true;
                        return IntPtr.Zero;
                    }

                    // Issue #195-D/-206-A (1.0.2.7): завершение перетаскивания размера —
                    // ОДНО финальное применение региона через полный пересчёт
                    // (радиус/рамка/регион). Отдельного ResizeWindowRegion(force) больше
                    // нет — не дублируем (лечит J).
                    if (msg == WmExitSizeMove)
                    {
                        if (GetFrameTracking(window) is { } exitTracking)
                            exitTracking.Resizing = false;
                        RefreshFrameCornerRadius(window, "resize-end");
                        return IntPtr.Zero;
                    }

                    if (msg == WmThemeChanged || msg == WmDwmCompositionChanged)
                    {
                        var reason = msg == WmThemeChanged ? "theme-changed" : "composition-changed";
                        try
                        {
                            window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                            {
                                ApplyCornerPreference(window);
                                RefreshFrameCornerRadius(window, reason);
                                // Смена темы/композиции влияет и на видимость рамки
                                // (issue #126): пересчитываем контраст вместе с радиусом.
                                if (GetFrameBorder(window) is { } reasonFrame)
                                    ApplyWindowFrameVisual(window, reasonFrame);
                            }));
                        }
                        catch
                        {
                            // Окно уже закрывается — пересчёт не нужен.
                        }
                    }
                    return IntPtr.Zero;
                });
            }
            catch
            {
                // Хук недоступен — останутся пересчёты по ContentRendered/Activated.
            }
        }

        /// <summary>
        /// Планирует отложенный пересчёт радиуса после показа окна (issue #126):
        /// один кадр (Dispatcher) и повтор через ~200 мс. Повтор одноразовый и
        /// выполняется только если окно ещё открыто.
        /// </summary>
        private static void ScheduleFrameCornerRadiusRefresh(Window window)
        {
            try
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                    RefreshFrameCornerRadius(window, "content-rendered")));
            }
            catch
            {
                // Dispatcher недоступен (окно закрывается) — не критично.
            }

            try
            {
                var tracking = GetFrameTracking(window);
                if (tracking is null || tracking.Closed)
                    return;
                tracking.StopTimer();
                var timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(FrameCornerDeferredDelayMs)
                };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    if (tracking.PendingTimer == timer)
                        tracking.PendingTimer = null;
                    RefreshFrameCornerRadius(window, "deferred");
                };
                tracking.PendingTimer = timer;
                timer.Start();
            }
            catch
            {
                // Таймер — страховка: без него останется пересчёт по ContentRendered.
            }
        }

        /// <summary>
        /// Пересчитывает радиус рамки, если окно ещё открыто (issue #126).
        /// </summary>
        private static void RefreshFrameCornerRadius(Window window, string reason)
        {
            try
            {
                if (GetFrameTracking(window) is { Closed: true })
                    return;
                ApplyFrameCornerRadius(window, reason);
            }
            catch
            {
                // Скругление — некритичное улучшение.
            }
        }

        /// <summary>
        /// Подключает синхронизацию скругления рамки для окна, оформленного
        /// собственными средствами (главное окно: <see cref="Apply"/> для него не
        /// вызывается). Задаёт элементы рамки и запускает тот же механизм
        /// пересчёта после показа/смены темы/композиции (issue #126).
        /// Идемпотентно: повторный вызов только обновляет ссылки на элементы.
        /// </summary>
        /// <param name="window">Окно, которому принадлежит рамка.</param>
        /// <param name="frame">Видимый оверлей-рамка окна (Border поверх содержимого).</param>
        /// <param name="titleBar">Полоса заголовка (необязательно) — скругляются верхние углы.</param>
        public static void AttachFrameCornerTracking(Window window, Border frame, Border? titleBar = null)
        {
            if (window is null || frame is null)
                return;
            SetFrameBorder(window, frame);
            if (titleBar is not null)
                SetTitleBarBorder(window, titleBar);

            bool firstHook = GetFrameTracking(window) is null;
            HookFrameCornerTracking(window);
            if (firstHook)
            {
                try
                {
                    // У окон вне Apply нет общего StateChanged-хука: при максимизации
                    // DWM рисует прямые углы — радиус должен обнулиться (issue #126).
                    window.StateChanged += (_, _) => RefreshFrameCornerRadius(window, "state-changed");
                }
                catch
                {
                    // Подписка — улучшение: сбой не ломает окно.
                }
            }

            ApplyFrameCornerRadius(window, "attach");
            // Видимость рамки главного окна (issue #126): та же политика, что у диалогов.
            ApplyWindowFrameVisual(window, frame);
        }

        /// <summary>
        /// Issue #195: подключает скругление содержимого окна, оформленного
        /// собственными средствами (главное окно: <see cref="Apply"/> и
        /// <see cref="BuildChrome"/> для него не вызываются). Регистрирует корневой
        /// контейнер содержимого как <c>ContentRoot</c>: его клип и радиус рамки
        /// синхронизируются с фактическим состоянием DWM тем же механизмом, что и у
        /// дочерних окон, поэтому главное окно скругляется одинаково с диалогами —
        /// в том числе на Windows 10/RDP, где DWM окно не скругляет.
        /// Идемпотентно: повторный вызов только обновляет ссылку на контейнер.
        /// </summary>
        /// <param name="window">Окно, которому принадлежит содержимое.</param>
        /// <param name="contentRoot">Корневой контейнер содержимого окна.</param>
        /// <param name="onOwnRoundingChanged">
        /// Issue #195: необязательный обратный вызов при смене режима скругления
        /// («своё ↔ системное DWM»). Главное окно переключает по нему подложку
        /// (прозрачный фон + непрозрачный обрезанный слой против acrylic).
        /// </param>
        public static void AttachOwnContentRounding(
            Window window, FrameworkElement contentRoot, Action? onOwnRoundingChanged = null)
        {
            if (window is null || contentRoot is null)
                return;

            bool firstHook = GetContentRoot(window) is null;
            SetContentRoot(window, contentRoot);
            if (GetFrameTracking(window) is { } trackingForCallback)
                trackingForCallback.OnOwnRoundingChanged = onOwnRoundingChanged;
            if (firstHook)
            {
                try
                {
                    // Клип зависит от фактического размера контейнера: пересчитываем
                    // при изменении размера тем же радиусом, что и видимая рамка
                    // (issue #195 — скруглённый клип на самом внешнем слое окна).
                    contentRoot.SizeChanged += (_, _) => ApplyOutermostOpaqueLayerClip(window, contentRoot);
                }
                catch
                {
                    // Подписка — улучшение: сбой не ломает окно.
                }
            }

            ApplyOutermostOpaqueLayerClip(window, contentRoot);
            // Issue #195: корневой контейнер зарегистрирован как ContentRoot — теперь
            // политика видит собственное скругление главного окна (contentRadius > 0).
            // Пересчитываем сразу, не дожидаясь отложенного повтора: на Windows 10/RDP
            // это своевременно применяет скруглённый регион HWND и клип внешнего слоя,
            // а на Windows 11 — согласует радиус рамки/клипа с системным скруглением
            // DWM (1.0.1.153: у главного окна contentRadius был 0 в момент attach).
            ApplyFrameCornerRadius(window, "attach-content");
        }

        /// <summary>
        /// Обрезает самый внешний непрозрачный слой окна (корневой контейнер
        /// содержимого, зарегистрированный как <c>ContentRoot</c>) по скруглённому
        /// контуру текущим радиусом рамки (issue #195). Радиус берётся из состояния
        /// слежения; при прямых углах (0) клип снимается. Единый предикат
        /// <see cref="WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer"/>
        /// гарантирует то же решение, что и у Avalonia-слоя.
        /// </summary>
        private static void ApplyOutermostOpaqueLayerClip(Window window, FrameworkElement contentRoot)
        {
            // Issue #195-B (1.0.2.7): скруглённый клип самого внешнего непрозрачного
            // слоя окна (RootContentHost главного окна / contentHost диалогов) — тем же
            // радиусом, что авторитет формы (DWM — системный радиус 8; регион — радиус
            // содержимого 10). Единый предикат WindowContentRoundingPolicy гарантирует то
            // же решение, что у Avalonia-слоя. В прямых углах/maximized — клип снят.
            try
            {
                double radius = GetFrameTracking(window)?.LastRadius ?? 0;
                bool maximized = window.WindowState == WindowState.Maximized;
                if (WindowContentRoundingPolicy.ShouldClipOutermostOpaqueLayer(radius, maximized))
                {
                    // Issue #195-X6 (1.0.2.12): охватывающий непрозрачный слой окна
                    // скругляет ВСЕ ЧЕТЫРЕ угла (контур рамки) — набор из единой политики
                    // (Outermost → All). Причина X4 (1.0.2.10) устранена ещё и выносом
                    // рамки СИБЛИНГОМ (WindowFrameBorder у главного окна, frame у диалогов):
                    // клип охватывающего слоя рамку больше не задевает. Клип «только низ»
                    // оставлял ВЕРХНИЕ углы на единственном авторитете — жёстком GDI-регионе
                    // (радиус региона = радиус политики − зазор). В верхнем углу акцентная
                    // шапка (AccentBrush) доходила до края региона, ВЫХОДЯ наружу видимой
                    // рамки («цвет идёт дальше, чем надо»), и линия рамки терялась под
                    // заливкой. Клип по всем четырём углам останавливает заливку точно на
                    // дуге рамки и делает линию видимой. Issue #195-X7a (1.0.2.13): зазор
                    // снижен (регион ≈ дуга рамки) — фон окна за рамкой тоже больше не
                    // выглядывает; клип Outermost сохранён как страховка от утечки акцента.
                    ApplyWindowLayerRounding(
                        window, contentRoot,
                        WindowContentRoundingPolicy.WindowRoundingLayer.Outermost);
                }
                else
                {
                    contentRoot.Clip = null;
                    if (contentRoot is Border border)
                        border.CornerRadius = new CornerRadius(0);
                }
            }
            catch
            {
                // Клип — косметика: при сбое содержимое просто останется прямоугольным.
                contentRoot.Clip = null;
            }
        }

        /// <summary>
        /// Скруглённые углы окна на уровне DWM (Windows 11). В развёрнутом состоянии углы
        /// обнуляются, чтобы в углах окна не просвечивал рабочий стол.
        /// <para>
        /// Issue #195 (уточнение 1.0.1.156): при собственном скруглении окно НЕ скругляет
        /// DWM (<c>DWMWCP_DONOTROUND</c>) — скругление даёт регион HWND (<c>SetWindowRgn</c>),
        /// иначе DWM рисовал бы своё скругление поверх нашей прямоугольной подложки и в
        /// углах оставалась бы заливка.
        /// </para>
        /// </summary>
        private static void ApplyCornerPreference(Window window)
        {
            try
            {
                if (Environment.OSVersion.Version.Build < 22000)
                    return;

                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero)
                    return;

                // Issue #195-C/-D (цикл 1.0.2.8): системное скругление DWM включается
                // ровно там, где оно помогает: локально в DwmRounded (форму даёт DWM) и
                // best-effort в удалённом сеансе на Windows 11 (AA кромки региона). В
                // остальных случаях — DWMWCP_DONOTROUND: DWM не дорисовывает второй арк
                // поверх региона (нет «лишнего скругления в заголовке» — X4). Решение
                // берётся из единой политики по тем же входам, что и режим окна.
                var inputs = ResolveBackdropInputs(window);
                int pref = WindowBackdropModePolicy.RequiresDwmCornerRounding(inputs)
                    ? DwmCornerRound
                    : DwmCornerDoNotRound;
                // Код возврата DwmSetWindowAttribute не глушим (issue #126): он пишется
                // в журнал, чтобы по диагностике было видно, применилось ли скругление.
                int hresult = DwmSetWindowAttribute(hwnd, DwmWindowCornerPreference, ref pref, sizeof(int));
                Log.Info(LogCategory.Themes,
                    $"frame-corner dwm-set window={window.GetType().Name} " +
                    $"hwnd=0x{hwnd.ToInt64():X} cornerPreference={pref} hr=0x{hresult:X8}");
            }
            catch
            {
                // Игнорируем: скругление — некритичное улучшение.
            }
        }

        /// <summary>
        /// Полная геометрия рамки по фактическому положению окна и его DPI — та же
        /// политика, что у главного окна (issue #172, дефект «пустое поле внизу
        /// программы» 1.0.1.122). Развёрнутое окно при любом масштабе (100%, 125%, 150%)
        /// получает нулевую стеклянную рамку, нулевую рамку ресайза и прямые углы —
        /// иначе на HiDPI <c>ResizeBorderThickness</c> (6 DIP) пересчитывался в
        /// физические пиксели, и вокруг максимизированного окна оставалась прозрачная
        /// полоса. Окно, низ которого прижат к нижней границе рабочей области (на всю
        /// её высоту), — тоже 0; иначе — -1 (acrylic сохраняется). Прижатие только
        /// к верхней границе рамку НЕ обнуляет (регрессия #170). Расчёт — в чистой
        /// <see cref="WindowGlassFramePolicy.ResolveState"/>.
        /// </summary>
        private static void UpdateGlassFrameForMaximize(Window window, bool applyGlassThickness)
        {
            try
            {
                var chrome = WindowChrome.GetWindowChrome(window);
                if (chrome is null)
                    return;

                var workArea = WindowWorkAreaLimiter.GetWorkAreaDip(window);
                var work = workArea is { } area
                    ? (area.Left, area.Top, area.Width, area.Height)
                    : (double.NaN, double.NaN, double.NaN, double.NaN);

                var state = WindowGlassFramePolicy.ResolveState(
                    window.WindowState == WindowState.Maximized,
                    (window.Left, window.Top, window.ActualWidth, window.ActualHeight),
                    work,
                    GetWindowDpiScale(window).X);

                if (applyGlassThickness)
                {
                    // Issue #195: при собственном скруглении расширенная «стеклянная»
                    // рамка снята (0) — иначе DWM рисовал бы белое ребро/подложку за
                    // нашим скруглением в RDP. Политика стеклянной рамки (issue #172)
                    // про это не знает, поэтому переопределяем здесь.
                    double glassThickness = GetFrameTracking(window)?.OwnRounding == true
                        ? 0
                        : state.GlassFrameThickness;
                    var glass = new Thickness(glassThickness);
                    if (chrome.GlassFrameThickness != glass)
                        chrome.GlassFrameThickness = glass;
                }

                var resize = new Thickness(state.ResizeBorderThickness);
                if (chrome.ResizeBorderThickness != resize)
                    chrome.ResizeBorderThickness = resize;

                if (state.CornerRadiusOverride is { } corner)
                {
                    var radius = new CornerRadius(corner);
                    if (chrome.CornerRadius != radius)
                        chrome.CornerRadius = radius;
                }
            }
            catch
            {
                // Игнорируем: если рамку не удалось поправить, окно всё равно работает.
            }
        }
    }
}
#endif
