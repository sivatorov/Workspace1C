#if WINDOWS
using System.Runtime.InteropServices;
#endif

namespace Workspace1C;

/// <summary>
/// Единый детектор сеанса удалённого рабочего стола (RDP/Remote Desktop) для обеих
/// платформ — WPF и Avalonia (issue #195 «Края окна 2», уточнение 1.0.1.161).
/// <para>
/// В удалённом сеансе DWM на стороне клиента фактически не клипует окно по системному
/// скруглению (и может не рисовать собственное ребро/тень), хотя атрибуты Windows 11
/// (<c>build ≥ 22000</c>, включённая композиция) формально «обещают» скругление.
/// Поэтому политики скругления и видимости рамки не должны доверять системному DWM в
/// RDP: скругление рисуется своими средствами (регион HWND), а рамка усиливается по
/// контрасту — как на Windows 10.
/// </para>
/// <para>
/// Уточнение 1.0.1.161 (корневая причина повторного дефекта в RDP): детекция по одному
/// <c>SM_REMOTESESSION</c> ненадёжна. Значение кэшируется системой на время жизни
/// процесса, поэтому если приложение было запущено ЛОКАЛЬНО, а затем пользователь
/// подключился к тому же сеансу по RDP, <c>SM_REMOTESESSION</c> продолжает возвращать 0,
/// ветка «собственного скругления» не активируется, и окно остаётся с непрозрачной
/// подложкой в четырёх углах («цветная заливка за скруглением»). Поэтому добавлена
/// динамическая проверка фактического протокола сеанса
/// (<c>WTSQuerySessionInformation(WTSClientProtocolType)</c>): 0 — консоль, иначе RDP/ICA.
/// Значение читается на каждый вызов и корректно отражает подключение/отключение по RDP.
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
    // SM_REMOTESESSION (0x1000): быстрый путь — сеанс запущен через Remote Desktop.
    // ВАЖНО: значение кэшируется системой на время жизни процесса, поэтому оно не
    // отражает подключение по RDP ПОСЛЕ старта приложения (см. комментарий класса).
    private const int SmRemoteSession = 0x1000;

    // SM_REMOTECONTROL (0x2001): сеанс удалённо управляется (Remote Assistance /
    // удалённое управление) — тоже считаем удалённым для целей скругления.
    private const int SmRemoteControl = 0x2001;

    // WTSQuerySessionInformation(WTS_CURRENT_SESSION, WTSClientProtocolType): фактический
    // протокол текущего сеанса — 0 = консоль, 1 = RDP, 2 = ICA. В отличие от
    // SM_REMOTESESSION читается динамически (issue #195, уточнение 1.0.1.161).
    private const int WtsCurrentSession = -1; // WTS_CURRENT_SESSION (0xFFFFFFFF)
    private const int WtsClientProtocolType = 16;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQuerySessionInformation(
        IntPtr hServer, int sessionId, int wtsInfoClass, out IntPtr ppBuffer, out int pBytesReturned);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr pMemory);
#endif

    /// <summary>
    /// Issue #195 (диагностика): принудительное значение детекции для локального
    /// воспроизведения ветки «собственного скругления» без реального RDP.
    /// Задаётся переменной окружения <c>WS1C_FORCE_REMOTE_SESSION</c>
    /// (<c>1</c>/<c>true</c> — как удалённый сеанс, <c>0</c>/<c>false</c> — как локальный;
    /// пусто/не задано — обычная детекция). Нужно, чтобы снять и сравнить
    /// frame-corner-диагностику и скриншоты углов в RDP-режиме на локальной машине.
    /// </summary>
    private static readonly bool? ForcedOverride = ReadForcedOverride();

    private static bool? ReadForcedOverride()
    {
        try
        {
            var raw = Environment.GetEnvironmentVariable("WS1C_FORCE_REMOTE_SESSION");
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            raw = raw.Trim();
            if (raw is "0" or "false" or "False" or "FALSE")
                return false;
            return true;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// <c>true</c> — текущий сеанс удалённый (RDP/Remote Desktop Services); иначе
    /// <c>false</c>. На не-Windows всегда <c>false</c>. Не бросает исключений: при
    /// недоступности Win32 API считает сеанс локальным (безопасный фолбэк — поведение
    /// как на локальной машине).
    /// </summary>
    public static bool IsRemoteSession() => IsRemoteSession(out _);

    /// <summary>
    /// Детекция с причиной решения (issue #195, уточнение 1.0.1.161). <paramref name="reason"/>
    /// попадает в журнал frame-corner (<c>remoteReason=…</c>), чтобы по диагностике было
    /// видно, каким признаком сеанс признан удалённым
    /// (<c>sm-remote-session</c>/<c>sm-remote-control</c>/<c>wts-remote-protocol</c>).
    /// </summary>
    /// <param name="reason">Признак, по которому принято решение (для журнала).</param>
    public static bool IsRemoteSession(out string reason)
    {
#if WINDOWS
        // Issue #195 (диагностика): принудительный режим для локального
        // воспроизведения RDP-ветки (переменная окружения WS1C_FORCE_REMOTE_SESSION).
        if (ForcedOverride is { } forced)
        {
            reason = forced ? "forced-remote" : "forced-local";
            return forced;
        }
        reason = "local";
        try
        {
            // Быстрый путь: сеанс изначально запущен через Remote Desktop.
            if (GetSystemMetrics(SmRemoteSession) != 0)
            {
                reason = "sm-remote-session";
                return true;
            }
            // Сеанс удалённо управляется (Remote Assistance / удалённое управление).
            if (GetSystemMetrics(SmRemoteControl) != 0)
            {
                reason = "sm-remote-control";
                return true;
            }
            // Динамическая проверка протокола: ловит подключение по RDP ПОСЛЕ старта
            // приложения, когда SM_REMOTESESSION остался закэширован как локальный.
            if (IsRemoteProtocol())
            {
                reason = "wts-remote-protocol";
                return true;
            }
            return false;
        }
        catch
        {
            // API недоступен — считаем сеанс локальным.
            reason = "error";
            return false;
        }
#else
        reason = "non-windows";
        return false;
#endif
    }

#if WINDOWS
    /// <summary>
    /// Протокол текущего сеанса отличен от консольного (RDP/ICA):
    /// <c>WTSQuerySessionInformation(WTS_CURRENT_SESSION, WTSClientProtocolType)</c>.
    /// Возвращает USHORT: 0 — консоль, 1 — RDP, 2 — ICA. Читается динамически, поэтому
    /// корректно ловит подключение по RDP после старта приложения (issue #195).
    /// При недоступности API возвращает <c>false</c> (безопасный фолбэк).
    /// </summary>
    private static bool IsRemoteProtocol()
    {
        if (!WTSQuerySessionInformation(
                IntPtr.Zero, WtsCurrentSession, WtsClientProtocolType,
                out var buffer, out var bytes) || buffer == IntPtr.Zero)
            return false;

        try
        {
            if (bytes < sizeof(short))
                return false;
            // WTSClientProtocolType — USHORT: 0 = консоль, иначе — удалённый сеанс.
            return Marshal.ReadInt16(buffer) != 0;
        }
        finally
        {
            // Буфер выделяет WTS API — освобождаем сами, иначе утечка на каждом вызове.
            WTSFreeMemory(buffer);
        }
    }
#endif
}
