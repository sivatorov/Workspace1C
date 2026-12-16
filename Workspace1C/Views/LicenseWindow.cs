#if WINDOWS
using System;
using System.Windows;
using System.Windows.Controls;
using Workspace1C.Services.Licensing;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>Окно «Лицензия» (редакция ПРО 2.x, Windows/WPF). См. docs/pro/PRO-EDITION.md.</summary>
    public sealed class LicenseWindow : Window
    {
        private readonly LicenseViewModel _vm;
        private readonly Button _buyButton;

        public LicenseWindow(ProFeature? requested = null)
        {
            _vm = new LicenseViewModel(requested);
            DataContext = _vm;
            WpfUi.SetupWindow(this, "Pro.Title", 640, 620);

            // Issue #119 (T6): метка ★ и список функций обновляются без перезапуска
            // после активации/удаления ключа (общее событие EditionService.Changed).
            UpdateTitle();
            EditionService.Changed += OnEditionChanged;
            Closed += OnClosed;

            // Issue #214: прокручиваемое содержимое — отдельно от фиксированного футера с
            // кнопками (ниже). Строки — Auto: при малом размере окна содержимое прокручивается,
            // а ряд кнопок всегда остаётся видимым.
            var root = WpfUi.Rows(0, 0, 0, 0, 0);
            root.Margin = new Thickness(16, 16, 16, 0);

            var head = new StackPanel();
            if (!string.IsNullOrEmpty(_vm.RequestedText))
                head.Children.Add(WpfUi.Text(_vm.RequestedText, 14, bold: true));
            head.Children.Add(WpfUi.BoundText(nameof(LicenseViewModel.EditionText), 13, secondary: false));
            head.Children.Add(WpfUi.BoundText(nameof(LicenseViewModel.OwnerText)));
            if (!string.IsNullOrEmpty(_vm.CommunityBuildText))
                head.Children.Add(WpfUi.Text(_vm.CommunityBuildText, 12, secondary: true));

            // Понятное пояснение: что даёт ПРО и что остаётся бесплатным.
            var explanation = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            explanation.Children.Add(WpfUi.Section("Pro.License.WhatProHeader"));
            explanation.Children.Add(WpfUi.Text(Localization.LocalizationManager.T("Pro.License.WhatPro"), 12));
            var whatFreeHeader = WpfUi.Section("Pro.License.WhatFreeHeader");
            whatFreeHeader.Margin = new Thickness(0, 6, 0, 0);
            explanation.Children.Add(whatFreeHeader);
            explanation.Children.Add(WpfUi.Text(Localization.LocalizationManager.T("Pro.License.WhatFree"), 12, secondary: true));
            head.Children.Add(explanation);

            head.Margin = new Thickness(0, 0, 0, 10);
            WpfUi.Place(root, head, 0);

            var machine = new StackPanel();
            machine.Children.Add(WpfUi.Label("Pro.MachineCode"));
            var codeBox = new TextBox
            {
                Text = _vm.MachineCodeText,
                IsReadOnly = true,
                FontSize = 18,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Width = 260,
                Margin = new Thickness(0, 4, 8, 0)
            };
            var copy = WpfUi.Button("Pro.CopyCode", (_, _) =>
            {
                try { Clipboard.SetText(_vm.MachineCode); _vm.StatusText = Localization.LocalizationManager.T("Pro.CodeCopied"); }
                catch { /* буфер обмена занят другим приложением */ }
            }, 150);
            _buyButton = WpfUi.Button("Pro.Buy", (_, _) =>
            {
                // Пошаговая инструкция покупки (цена, контакты, активация) вместо GitHub.
                new HowToBuyWindow().ShowDialog();
            }, 110);
            // «Купить» нужна только без ключа (после активации скрывается без перезапуска).
            _buyButton.Visibility = _vm.IsPro ? Visibility.Collapsed : Visibility.Visible;
            machine.Children.Add(WpfUi.Wrap(codeBox, copy, _buyButton));
            machine.Children.Add(WpfUi.Label("Pro.HowToBuy"));
            WpfUi.Place(root, WpfUi.Card(machine), 1);

            var keyPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 10) };
            keyPanel.Children.Add(WpfUi.Label("Pro.KeyLabel"));
            var keyBox = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 70,
                Margin = new Thickness(0, 4, 0, 6)
            };
            var editMenu = new ContextMenu();
            editMenu.SetResourceReference(StyleProperty, "ModernContextMenu");
            foreach (var command in new[] { System.Windows.Input.ApplicationCommands.Cut,
                         System.Windows.Input.ApplicationCommands.Copy, System.Windows.Input.ApplicationCommands.Paste,
                         System.Windows.Input.ApplicationCommands.SelectAll })
            {
                var item = new MenuItem { Header = command.Text, Command = command, CommandTarget = keyBox };
                item.SetResourceReference(StyleProperty, "ModernMenuItem");
                editMenu.Items.Add(item);
            }
            keyBox.ContextMenu = editMenu;
            keyBox.SetBinding(TextBox.TextProperty, new System.Windows.Data.Binding(nameof(LicenseViewModel.KeyText))
            {
                Mode = System.Windows.Data.BindingMode.TwoWay,
                UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged
            });
            keyPanel.Children.Add(keyBox);
            // Issue #214: кнопки «Активировать»/«Удалить ключ» перенесены в общий футер
            // (в одном ряду с «Закрыть»), создаются ниже.
            WpfUi.Place(root, keyPanel, 2);

            var features = new TextBox
            {
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                // Issue #214: собственная полоса прокрутки у блока ПРО убрана — прокрутку
                // ведёт внешний ScrollViewer окна (иначе при развёрнутом блоке их две).
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(8),
                FontFamily = new System.Windows.Media.FontFamily("Consolas")
            };
            features.SetBinding(TextBox.TextProperty, new System.Windows.Data.Binding(nameof(LicenseViewModel.FeaturesText)) { Mode = System.Windows.Data.BindingMode.OneWay });
            features.SetResourceReference(Control.BackgroundProperty, "CardBackgroundBrush");
            features.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
            // Issue #214: блок функций ПРО сворачивается (по умолчанию свёрнут) — при
            // минимальном размере окна содержимое остаётся компактным.
            features.Visibility = Visibility.Collapsed;
            var featuresPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            var featuresToggle = WpfUi.Button("Pro.FeaturesHeader", (_, _) =>
            {
                features.Visibility = features.Visibility == Visibility.Visible
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }, 200);
            featuresToggle.HorizontalAlignment = HorizontalAlignment.Left;
            featuresPanel.Children.Add(featuresToggle);
            featuresPanel.Children.Add(features);
            WpfUi.Place(root, featuresPanel, 3);

            WpfUi.Place(root, WpfUi.BoundText(nameof(LicenseViewModel.StatusText), 12, secondary: false), 4);

            // Issue #214: без MaxHeight блок ПРО растёт по содержимому — единая прокрутка
            // остаётся у внешнего ScrollViewer (две полосы прокрутки устранены).
            features.MinHeight = 90;

            // Issue #214: фиксированный футер вне ScrollViewer — «Активировать», «Удалить
            // ключ» и «Закрыть» в одном ряду, всегда видны при любом размере окна.
            var activate = WpfUi.Button("Pro.Activate", (_, _) => _vm.Activate(), 140, accent: true);
            var deactivate = WpfUi.Button("Pro.Deactivate", (_, _) =>
            {
                if (MessageBox.Show(this, Localization.LocalizationManager.T("Pro.DeactivateConfirm"),
                        Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    _vm.Deactivate();
            }, 160);
            var close = WpfUi.Button("Common.Close", (_, _) => Close(), 110);
            close.IsCancel = true;
            close.Margin = new Thickness(24, 0, 0, 0);

            var footer = WpfUi.ButtonRow(activate, deactivate, close);
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Margin = new Thickness(16, 0, 16, 16);

            var outer = WpfUi.Rows(-1, 0);
            WpfUi.Place(outer, new ScrollViewer
            {
                Content = root,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            }, 0);
            WpfUi.Place(outer, footer, 1);
            Content = outer;
        }

        /// <summary>
        /// Заголовок окна с меткой ★ при действительном ключе (LicenseSummary.ProMark).
        /// </summary>
        private void UpdateTitle()
        {
            Title = (_vm.IsPro ? LicenseSummary.ProMark + " " : string.Empty)
                + Localization.LocalizationManager.T("Pro.Title");
        }

        /// <summary>
        /// Ключ активировали/удалили — обновляет редакцию, список функций, видимость
        /// «Купить» и метку ★ в заголовке без перезапуска окна.
        /// </summary>
        private void OnEditionChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.CheckAccess())
                RefreshEdition();
            else
                Dispatcher.BeginInvoke(new Action(RefreshEdition));
        }

        private void RefreshEdition()
        {
            _vm.Refresh();
            _buyButton.Visibility = _vm.IsPro ? Visibility.Collapsed : Visibility.Visible;
            UpdateTitle();
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            EditionService.Changed -= OnEditionChanged;
            Closed -= OnClosed;
        }

        /// <summary>Регистрирует показ окна для <see cref="ProGate"/> (вызывается при старте WPF).</summary>
        public static void RegisterGate()
        {
            ProGate.ShowLicenseDialog = feature =>
            {
                var app = Application.Current;
                if (app is null)
                    return;
                app.Dispatcher.Invoke(() => new LicenseWindow(feature).ShowDialog());
            };
        }
    }
}
#endif
