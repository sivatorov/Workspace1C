using System;

namespace Workspace1C.Services;

/// <summary>Тип ненавязчивого всплывающего уведомления (toast/snackbar).</summary>
public enum ToastKind
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>Полезная нагрузка всплывающего уведомления.</summary>
public sealed record ToastNotification(string Message, ToastKind Kind = ToastKind.Info, int DurationMs = 3000);

/// <summary>
/// Единая шина ненавязчивых всплывающих уведомлений (toast/snackbar) в правом нижнем углу
/// главного окна для Windows (WPF) и Linux (Avalonia). Заменяет лишние модальные
/// окна с кнопкой «ОК» для неразрушающих действий («Скопировано», «Кэш очищен» и т.п.).
/// </summary>
public static class ToastService
{
    public static event Action<ToastNotification>? Shown;

    public static void Show(string message, ToastKind kind = ToastKind.Info, int durationMs = 3000)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;
        Shown?.Invoke(new ToastNotification(message.Trim(), kind, Math.Clamp(durationMs, 1200, 10000)));
    }

    public static void Success(string message, int durationMs = 2800) =>
        Show(message, ToastKind.Success, durationMs);

    public static void Info(string message, int durationMs = 3000) =>
        Show(message, ToastKind.Info, durationMs);

    public static void Warning(string message, int durationMs = 3600) =>
        Show(message, ToastKind.Warning, durationMs);
}
