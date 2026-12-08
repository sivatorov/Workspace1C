#if WINDOWS
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Workspace1C.Localization;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Модальное блокирующее окно прогресса удаления базы из кластера (issue #205):
    /// показывает текущее действие («Снятие активных сеансов…», «Установка блокировки
    /// регламентных заданий…», «Удаление базы из кластера…», «Обновление данных
    /// кластера…») и блокирует интерфейс окна-владельца на время операции. Образец —
    /// <see cref="CloneServerProgressWindow"/> / <see cref="ConfigDiffProgressWindow"/>,
    /// но окно НЕЛЬЗЯ закрыть вручную (крестик/Esc/Alt+F4) — оно закрывается только
    /// по завершении операции, когда ViewModel вызывает
    /// <see cref="IInfobaseDropProgress.Close"/>. Реализует
    /// <see cref="IInfobaseDropProgress"/>, чтобы VM сообщала шаги и закрывала окно.
    /// </summary>
    internal sealed class InfobaseDropProgressWindow : Window, IInfobaseDropProgress
    {
        private readonly Window _owner;
        private readonly TextBlock _stageText;
        private bool _allowClose;

        /// <param name="owner">Окно монитора, интерфейс которого блокируется на время
        /// операции и разблокируется при закрытии окна прогресса.</param>
        public InfobaseDropProgressWindow(Window owner)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
            Title = LocalizationManager.T("ServerMonitor.Infobase.Drop.Progress.Title");
            Width = 420;
            Height = 140;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Owner = owner;

            var bar = new ProgressBar
            {
                IsIndeterminate = true,
                Height = 6,
                Margin = new Thickness(20, 16, 20, 10)
            };
            _stageText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(20, 0, 20, 12)
            };
            // Цвет текста — из темы (TextPrimaryBrush), как у остальных окон прогресса:
            // DynamicResource обновляет цвет при смене светлой/тёмной темы (issue #316).
            _stageText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            var panel = new StackPanel();
            panel.Children.Add(bar);
            panel.Children.Add(_stageText);
            Content = panel;
        }

        /// <summary>Обновляет текст текущего этапа. Можно вызывать из фонового потока.</summary>
        void IInfobaseDropProgress.Report(string step)
        {
            if (Dispatcher.CheckAccess())
                _stageText.Text = step;
            else
                Dispatcher.Invoke(() => _stageText.Text = step);
        }

        /// <summary>
        /// Закрытие окна по завершении операции (issue #205): снимает блокировку с
        /// окна-владельца и закрывает окно прогресса.
        /// </summary>
        void IInfobaseDropProgress.Close()
        {
            // Разрешаем закрытие до Close(): иначе OnClosing отменит его.
            _allowClose = true;
            if (Dispatcher.CheckAccess())
                CloseCore();
            else
                Dispatcher.Invoke(CloseCore);
        }

        private void CloseCore()
        {
            _owner.IsEnabled = true;
            Close();
        }

        /// <summary>
        /// Пока операция идёт, окно прогресса закрыть вручную нельзя (крестик/Esc/
        /// Alt+F4): закрытие отменяется, пока ViewModel не вызовет Close().
        /// </summary>
        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_allowClose)
                e.Cancel = true;
            base.OnClosing(e);
        }
    }
}
#endif
