#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Workspace1C.Localization;
using Workspace1C.Themes;

namespace Workspace1C.Services;

/// <summary>
/// Окно хода скачивания обновления (Linux/Avalonia). Показывается на время загрузки
/// нового исполняемого файла, как этап прогресса единого диалога обновления в
/// Windows-версии (<c>UpdateAvailableWindow</c>): без него между ответом «Скачать»
/// и вопросом о перезапуске приложение молчит несколько минут, и со стороны
/// пользователя загрузка десятков МБ неотличима от зависания (issue #225).
/// </summary>
internal sealed class UpdateProgressWindowAvalonia : Window
{
    private readonly ProgressBar _bar;
    private readonly TextBlock _caption;

    public UpdateProgressWindowAvalonia()
    {
        Title = LocalizationManager.T("Update.NewVersionAvailable");
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        // Владельца окну не назначают намеренно: дочернее окно уходит в трей вместе
        // с главным (Window.Hide прячет детей и снимает владельца) и обратно уже
        // не возвращается, то есть загрузка снова шла бы без единого признака работы.
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Отдельной кнопки в панели задач нет ни у одного окна продукта.
        ShowInTaskbar = false;
        SystemDecorations = SystemDecorations.Full;

        // Issue #179 (1.0.1.141): фон/заголовок из темы до показа (окно вне ModalWindowBase).
        AvaloniaWindowCaptionTheme.Attach(this, systemFrameEnabled: true);

        ThemeBrushes.Bind(this, TemplatedControl.BackgroundProperty, "ContentBackgroundColorBrush");

        _caption = new TextBlock
        {
            Text = LocalizationManager.T("Update.Downloading"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13
        };
        ThemeBrushes.Bind(_caption, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");

        _bar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            IsIndeterminate = true,
            Height = 8,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        Content = new StackPanel
        {
            Spacing = 16,
            Margin = new Thickness(16),
            Children = { _caption, _bar }
        };
    }

    /// <summary>
    /// Показывает долю скачанного. Отрицательное значение означает, что размер файла
    /// сервер не сообщил: полоса остаётся бегущей, процент не выводится. Вызывается
    /// из потока загрузки, поэтому переход в поток интерфейса выполняется здесь.
    /// </summary>
    public void SetProgress(double percent)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (percent < 0)
            {
                _bar.IsIndeterminate = true;
                _caption.Text = LocalizationManager.T("Update.Downloading");
                return;
            }

            var shown = Math.Clamp(percent, 0, 100);
            _bar.IsIndeterminate = false;
            _bar.Value = shown;
            _caption.Text = string.Format(
                LocalizationManager.T("Update.DownloadProgressFormat"), (int)shown);
        });
    }
}
#endif
