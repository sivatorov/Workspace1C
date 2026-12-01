#if LINUX
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Workspace1C.Themes;

namespace Workspace1C;

/// <summary>
/// Issue #179: Avalonia-путь применения цветов системного заголовка.
/// <para>
/// На Windows используется тот же помощник, что и в WPF: HWND берётся через
/// <see cref="TopLevel.TryGetPlatformHandle"/>, после чего DWM получает
/// <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c> и (Windows 11 22000+) цвета заголовка,
/// текста и рамки из темы.
/// </para>
/// <para>
/// На Linux DWM отсутствует: метод является no-op. Тёмный системный заголовок
/// зависит от окружения рабочего стола (оконного менеджера/композитора) и его
/// темы; приложение не может перекрасить caption через X11/Wayland. Это
/// документированное ограничение, а не дефект.
/// </para>
/// </summary>
public static class AvaloniaWindowCaptionTheme
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeLegacy = 19;
    private const int DwmBorderColor = 34;
    private const int DwmCaptionColor = 35;
    private const int DwmTextColor = 36;
    private const int Windows11Build = 22000;

    /// <summary>
    /// Issue #179: состояние подписок и гейтинга первого кадра для конкретного окна.
    /// Хранится в слабой таблице, поэтому подписки живут вместе с окном.
    /// </summary>
    private sealed class CaptionSubscription
    {
        public bool EventsHooked { get; set; }

        /// <summary>Подписка на <c>Opened</c> (самый ранний доступный момент handle) выполнена.</summary>
        public bool OpenedHooked { get; set; }

        /// <summary>Фон окна уже привязан к кисти темы (issue #179, 1.0.1.141).</summary>
        public bool BackgroundBound { get; set; }

        public bool RevealPending { get; set; }
        public double PreviousOpacity { get; set; } = 1;
    }

    private static readonly ConditionalWeakTable<Window, CaptionSubscription> Subscriptions = new();

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    /// <summary>
    /// Issue #179 (1.0.1.141): единая точка подготовки окна к показу — фон из темы
    /// до первого кадра, ранний гейтинг и переустановка caption-темы. Вызывается
    /// базой диалогов (<c>ModalWindowBase</c>) и сервисом показа окон
    /// (<c>AvaloniaDialogService</c>), поэтому покрывает и окна, собранные кодом
    /// напрямую (сообщения, прогресс обновления, ручное обновление). Идемпотентно.
    /// </summary>
    public static void Attach(Window window, bool systemFrameEnabled)
    {
        if (window is null)
            return;
        PrepareEarlyApply(window, systemFrameEnabled);
        EnsureApplied(window);
    }

    /// <summary>
    /// Issue #179: подписывает окно на переустановку caption-темы при активации и
    /// смене состояния (паритет с WPF), а также на самое раннее доступное событие
    /// с созданным платформенным handle (<c>Opened</c>; отдельного <c>HandleCreated</c>
    /// в Avalonia 11.3 нет). Идемпотентно: повторный вызов для того же окна подписки
    /// не дублирует.
    /// </summary>
    public static void EnsureApplied(Window window)
    {
        if (window is null)
            return;
        try
        {
            // Фон из темы до показа: у окон без локального Background до применения
            // темы оставался системный белый прямоугольник (issue #179, 1.0.1.141).
            EnsureThemeBackground(window);

            var state = Subscriptions.GetValue(window, _ => new CaptionSubscription());

            // Самый ранний доступный момент, когда платформенный handle уже создан:
            // в Avalonia 11.3 нет HandleCreated, поэтому используем Opened и
            // применяем атрибуты сразу — до первой отрисовки клиентской области.
            if (!state.OpenedHooked)
            {
                state.OpenedHooked = true;
                window.Opened += (_, _) => ApplyAndReveal(window);
            }

            if (state.EventsHooked)
                return;
            state.EventsHooked = true;
            window.Activated += (_, _) => Apply(window);
            // В Avalonia нет события Window.StateChanged — состояние отслеживаем
            // по изменению свойства WindowState.
            window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Window.WindowStateProperty)
                    Apply(window);
            };
        }
        catch
        {
            // Подписка — оформление; сбой не должен мешать окну.
        }
    }

    /// <summary>
    /// Issue #179 (1.0.1.141): выставляет фон окна из темы до показа, если окно не
    /// задало его само (например, <c>Background = Brushes.Black</c> у просмотрщика
    /// картинки не перетирается). На Linux это единственная часть «оформления
    /// заголовка», доступная приложению: сам системный caption рисует оконный
    /// менеджер, перекрасить его через X11/Wayland нельзя.
    /// </summary>
    private static void EnsureThemeBackground(Window window)
    {
        try
        {
            // Главное окно оформляет фон собственными средствами (собственный chrome
            // и «стеклянная» подложка) — не перетираем его фон.
            if (window is MainWindow)
                return;

            var state = Subscriptions.GetValue(window, _ => new CaptionSubscription());
            if (state.BackgroundBound)
                return;
            if (window.IsSet(TemplatedControl.BackgroundProperty))
                return;
            state.BackgroundBound = true;
            ThemeBrushes.Bind(window, TemplatedControl.BackgroundProperty, "ContentBackgroundColorBrush");
        }
        catch
        {
            // Фон — оформление: сбой не должен мешать открытию окна.
        }
    }

    /// <summary>
    /// Issue #179: гейтинг первого кадра. На Windows в тёмной теме окно с системной
    /// рамкой показывается прозрачным, пока <see cref="ApplyAndReveal"/> в
    /// <c>OnOpened</c> не применит DWM-атрибуты: белая системная рамка не успевает
    /// мелькнуть. На Linux (и для светлой темы/собственной шапки) — no-op.
    /// </summary>
    public static void PrepareEarlyApply(Window window, bool systemFrameEnabled)
    {
        if (window is null)
            return;
        try
        {
            if (!OperatingSystem.IsWindows() || !systemFrameEnabled)
                return;
            if (ThemeManager.CurrentTheme != ThemeManager.DarkThemeName)
                return;
            var state = Subscriptions.GetValue(window, _ => new CaptionSubscription());
            if (state.RevealPending)
                return;
            state.PreviousOpacity = window.Opacity;
            state.RevealPending = true;
            window.Opacity = 0;
        }
        catch
        {
            // Прозрачность не критична: окно покажется обычным.
        }
    }

    /// <summary>
    /// Issue #179: применяет caption-тему в <c>OnOpened</c> (платформенный handle уже
    /// создан) и снимает гейтинг прозрачности после того, как кадр с тёмным заголовком
    /// будет собран. Если гейтинг не включался — только применяет тему.
    /// </summary>
    public static void ApplyAndReveal(Window window)
    {
        if (window is null)
            return;

        Apply(window);

        CaptionSubscription? state = null;
        try
        {
            Subscriptions.TryGetValue(window, out state);
        }
        catch
        {
            // Таблица недоступна — просто применяем тему.
        }
        if (state is null || !state.RevealPending)
            return;

        state.RevealPending = false;
        double opacity = state.PreviousOpacity;
        try
        {
            // Следующий кадр: DWM уже получил атрибуты — показываем окно.
            Dispatcher.UIThread.Post(() =>
            {
                try { window.Opacity = opacity; } catch { /* окно закрывается */ }
            }, DispatcherPriority.Render);
        }
        catch
        {
            try { window.Opacity = opacity; } catch { /* окно закрывается */ }
        }
    }

    /// <summary>
    /// Применяет цвета системного заголовка к окну Avalonia. На Linux — no-op
    /// (тёмный caption зависит от DE); на Windows — те же DWM-атрибуты, что в WPF.
    /// </summary>
    public static void Apply(Window window)
    {
        try
        {
            // Linux: DWM нет, перекраска системного caption зависит от DE/оконного
            // менеджера. Ограничение документировано в сводке класса.
            if (!OperatingSystem.IsWindows())
                return;

            var handle = window.TryGetPlatformHandle();
            var hwnd = handle?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero)
                return;

            bool dark = ThemeManager.CurrentTheme == ThemeManager.DarkThemeName;
            int value = WindowCaptionTheme.ResolveAttributeValue(
                dark, systemFrameEnabled: true);
            int size = sizeof(int);
            if (DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, ref value, size) != 0)
                DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkModeLegacy, ref value, size);

            if (Environment.OSVersion.Version.Build < Windows11Build)
                return;

            SetColor(hwnd, DwmCaptionColor,
                WindowCaptionTheme.ResolveCaptionColor(dark, systemFrameEnabled: true));
            SetColor(hwnd, DwmTextColor,
                WindowCaptionTheme.ResolveTextColor(dark, systemFrameEnabled: true));
            SetColor(hwnd, DwmBorderColor,
                WindowCaptionTheme.ResolveBorderColor(dark, systemFrameEnabled: true));
        }
        catch
        {
            // Оформление заголовка не должно ронять окно.
        }
    }

    private static void SetColor(IntPtr hwnd, int attribute, WindowCaptionColor color)
    {
        if (!color.HasValue)
            return;
        try
        {
            int value = unchecked((int)color.ToColorRef());
            DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        }
        catch
        {
            // Цвет заголовка — косметика.
        }
    }
}
#endif
