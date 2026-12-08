#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Модальное блокирующее окно прогресса удаления базы из кластера (issue #205,
    /// Avalonia/Linux): показывает текущее действие («Снятие активных сеансов…»,
    /// «Установка блокировки регламентных заданий…», «Удаление базы из кластера…»,
    /// «Обновление данных кластера…») и блокирует интерфейс окна-владельца на время
    /// операции. Образец — <see cref="CloneServerProgressWindow.Avalonia.cs"/>, но окно
    /// НЕЛЬЗЯ закрыть вручную (крестик/Esc) — оно закрывается только по завершении
    /// операции, когда ViewModel вызывает <see cref="IInfobaseDropProgress.Close"/>.
    /// Реализует <see cref="IInfobaseDropProgress"/>, чтобы VM сообщала шаги и
    /// закрывала окно.
    /// </summary>
    internal sealed class InfobaseDropProgressWindow : ModalWindowBase, IInfobaseDropProgress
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
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;

            // Индетерминантный индикатор держит рендер-цикл занятым и на программном
            // рендере/в виртуализации даёт постоянную перерисовку (issue #153). Там
            // рисуем статичную заполненную полосу, как в остальных окнах прогресса.
            var disableAnimations = LinuxRendering.DisableAnimations;
            var bar = new ProgressBar
            {
                IsIndeterminate = !disableAnimations,
                Value = disableAnimations ? 100 : 0,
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

            var panel = new StackPanel();
            panel.Children.Add(bar);
            panel.Children.Add(_stageText);
            Content = panel;
        }

        /// <summary>Обновляет текст текущего этапа. Можно вызывать из фонового потока.</summary>
        void IInfobaseDropProgress.Report(string step)
        {
            Dispatcher.UIThread.Post(() => _stageText.Text = step);
        }

        /// <summary>
        /// Закрытие окна по завершении операции (issue #205): снимает блокировку с
        /// окна-владельца и закрывает окно прогресса.
        /// </summary>
        void IInfobaseDropProgress.Close()
        {
            Dispatcher.UIThread.Post(() =>
            {
                // Разрешаем закрытие до Close(): иначе OnClosing отменит его.
                _allowClose = true;
                _owner.IsEnabled = true;
                Close();
            });
        }

        /// <summary>
        /// Пока операция идёт, окно прогресса закрыть вручную нельзя (крестик/Esc):
        /// закрытие отменяется, пока ViewModel не вызовет Close().
        /// </summary>
        protected override void OnClosing(WindowClosingEventArgs e)
        {
            if (!_allowClose)
                e.Cancel = true;
            base.OnClosing(e);
        }
    }
}
#endif
