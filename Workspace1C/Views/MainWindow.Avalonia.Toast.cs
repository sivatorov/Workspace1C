#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C;

/// <summary>
/// Ненавязчивые всплывающие уведомления (toast/snackbar) в правом нижнем углу главного окна (Avalonia/Linux).
/// </summary>
public partial class MainWindow
{
    private Border? _avaloniaToastBorder;
    private Border? _avaloniaToastAccent;
    private TextBlock? _avaloniaToastText;
    private DispatcherTimer? _avaloniaToastTimer;
    private bool _avaloniaToastSubscribed;

    private Border BuildAvaloniaToastOverlay()
    {
        _avaloniaToastAccent = new Border
        {
            Width = 4,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 0, 10, 0)
        };
        ThemeBrushes.Bind(_avaloniaToastAccent, Border.BackgroundProperty, "AccentBrush");

        _avaloniaToastText = new TextBlock
        {
            FontSize = 12.5,
            FontWeight = FontWeight.Medium,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 340,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(_avaloniaToastText, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");

        var contentGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*")
        };
        Grid.SetColumn(_avaloniaToastAccent, 0);
        Grid.SetColumn(_avaloniaToastText, 1);
        contentGrid.Children.Add(_avaloniaToastAccent);
        contentGrid.Children.Add(_avaloniaToastText);

        _avaloniaToastBorder = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9),
            Margin = new Thickness(0, 0, 18, 42),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = false,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = contentGrid
        };
        ThemeBrushes.Bind(_avaloniaToastBorder, Border.BackgroundProperty, "CardBackgroundBrush");
        ThemeBrushes.Bind(_avaloniaToastBorder, Border.BorderBrushProperty, "BorderColorBrush");
        _avaloniaToastBorder.PointerPressed += (_, _) =>
        {
            _avaloniaToastTimer?.Stop();
            if (_avaloniaToastBorder is not null)
                _avaloniaToastBorder.IsVisible = false;
        };

        if (!_avaloniaToastSubscribed)
        {
            _avaloniaToastSubscribed = true;
            ToastService.Shown += OnAvaloniaToastShown;
            Closed += (_, _) => ToastService.Shown -= OnAvaloniaToastShown;
            KeyDown += (_, args) =>
            {
                if (args.Key == Key.T && args.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
                {
                    OpenAvaloniaToolsHubWindow();
                    args.Handled = true;
                }
            };
        }

        return _avaloniaToastBorder;
    }

    private void OnAvaloniaToastShown(ToastNotification toast)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_avaloniaToastBorder is null || _avaloniaToastText is null || _avaloniaToastAccent is null)
                return;

            _avaloniaToastText.Text = toast.Message;
            var accentKey = toast.Kind switch
            {
                ToastKind.Success => "SuccessBrush",
                ToastKind.Warning => "WarningBrush",
                ToastKind.Error => "ErrorBrush",
                _ => "AccentBrush"
            };
            ThemeBrushes.Bind(_avaloniaToastAccent, Border.BackgroundProperty, accentKey);
            _avaloniaToastBorder.IsVisible = true;

            _avaloniaToastTimer?.Stop();
            _avaloniaToastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(toast.DurationMs) };
            _avaloniaToastTimer.Tick += (_, _) =>
            {
                _avaloniaToastTimer.Stop();
                if (_avaloniaToastBorder is not null)
                    _avaloniaToastBorder.IsVisible = false;
            };
            _avaloniaToastTimer.Start();
        });
    }
}
#endif
