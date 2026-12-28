#if WINDOWS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Workspace1C.Services;

namespace Workspace1C;

/// <summary>
/// Ненавязчивые всплывающие уведомления (toast/snackbar) в правом нижнем углу главного окна (WPF).
/// </summary>
public partial class MainWindow
{
    private DispatcherTimer? _toastTimer;

    private void InitializeToastOverlay()
    {
        ToastService.Shown -= OnToastShown;
        ToastService.Shown += OnToastShown;
        Closed += (_, _) => ToastService.Shown -= OnToastShown;
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.T && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                OpenToolsHubWindow();
                args.Handled = true;
            }
        };
    }

    private void OnToastShown(ToastNotification toast)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => ShowToastOnUi(toast));
            return;
        }
        ShowToastOnUi(toast);
    }

    private void ShowToastOnUi(ToastNotification toast)
    {
        if (ToastOverlayBorder is null || ToastMessageText is null || ToastAccentBar is null)
            return;

        ToastMessageText.Text = toast.Message;
        var accentKey = toast.Kind switch
        {
            ToastKind.Success => "SuccessBrush",
            ToastKind.Warning => "WarningBrush",
            ToastKind.Error => "ErrorBrush",
            _ => "AccentBrush"
        };
        ToastAccentBar.SetResourceReference(Border.BackgroundProperty, accentKey);

        ToastOverlayBorder.Visibility = Visibility.Visible;
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
        ToastOverlayBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);

        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(toast.DurationMs) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            HideToastOnUi();
        };
        _toastTimer.Start();
    }

    private void HideToastOnUi()
    {
        if (ToastOverlayBorder is null)
            return;
        var fadeOut = new DoubleAnimation(ToastOverlayBorder.Opacity, 0, TimeSpan.FromMilliseconds(180));
        fadeOut.Completed += (_, _) =>
        {
            if (ToastOverlayBorder.Opacity <= 0.01)
                ToastOverlayBorder.Visibility = Visibility.Collapsed;
        };
        ToastOverlayBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);
    }

    private void OnToastOverlay_Click(object sender, MouseButtonEventArgs e)
    {
        _toastTimer?.Stop();
        HideToastOnUi();
    }
}
#endif
