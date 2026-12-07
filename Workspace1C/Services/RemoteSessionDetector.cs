#if WINDOWS
using System.Runtime.InteropServices;
#endif

namespace Workspace1C;

/// <summary>
/// Единый детектор сеанса удалённого рабочего стола (RDP/Remote Desktop) для обеих
/// платформ — WPF и Avalonia (issue #195 «Края окна 2», уточнение 1.0.1.160).
/// <para>
/// В удалённом сеансе DWM на стороне клиента фактически не клипует окно по системному
/// скруглению (и может не рисовать собственное ребро/тень), хотя атрибуты Windows 11
/// (<c>build ≥ 22000</c>, включённая композиция) формально «обещают» скругление.
/// Поэтому политики скругления и видимости рамки не должны доверять системному DWM в
/// RDP: скругление рисуется своими средствами (регион HWND), а рамка усиливается по
/// контрасту — как на Windows 10.
/// </para>
/// <para>
/// Класс не зависит от UI-платформы и не бросает исключений: на не-Windows всегда
/// <c>false</c>, при недоступности Win32 API — тоже <c>false</c> (сеанс считается
/// локальным). Это позволяет использовать один детектор и в WPF
/// (<see cref="WindowChromeHelper"/>), и в Avalonia-окнах
/// (<c>MainWindow.Avalonia.cs</c>, <c>ModalWindowBase.cs</c>).
/// </para>
/// </summary>
public static class RemoteSessionDetector
{
#if WINDOWS
    // SM_REMOTESESSION: сеанс удалённого рабочего стола (RDP) — ненулевое значение,
    // если текущий сеанс запущен через Remote Desktop Services.
    private const int SmRemoteSession = 0x1000;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
#endif

    /// <summary>
    /// <c>true</c> — текущий сеанс удалённый (RDP/Remote Desktop Services); иначе
    /// <c>false</c>. На не-Windows всегда <c>false</c>. Не бросает исключений: при
    /// недоступности Win32 API считает сеанс локальным (безопасный фолбэк — поведение
    /// как на локальной машине).
    /// </summary>
    public static bool IsRemoteSession()
    {
#if WINDOWS
        try
        {
            return GetSystemMetrics(SmRemoteSession) != 0;
        }
        catch
        {
            // API недоступен — считаем сеанс локальным.
            return false;
        }
#else
        return false;
#endif
    }
}
