#if LINUX
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Themes;
using Workspace1C.Models;
using Workspace1C.Services;

namespace Workspace1C
{
    /// <summary>
    /// Окно выбора учётной записи (профиля) по аналогии со списком пользователей 1С.
    /// Показывается при запуске, если в приложении создано несколько профилей.
    /// Для профиля с паролем запрашивается пароль; для незащищённого — вход сразу.
    /// </summary>
    public class LoginWindow : ModalWindowBase
    {
        private readonly IProfileService _profileService;
        private readonly ListBox _profilesList;
        private readonly StackPanel _passwordPanel;
        private readonly TextBlock _passwordLabel;
        private readonly PasswordBox _passwordInput;
        private readonly TextBlock _errorLabel;

        /// <summary>Идентификатор выбранного профиля (null, если вход не выполнен).</summary>
        public string? SelectedProfileId { get; private set; }

        /// <summary>
        /// true, если вход выполнен с верным паролем защищённого профиля — приватные
        /// базы разблокируются автоматически (0.3.9.85). Для профиля без пароля false.
        /// </summary>
        public bool PasswordEntered { get; private set; }

        /// <summary>
        /// Показывает окно авторизации и, если пользователь вошёл, возвращает идентификатор
        /// выбранного профиля и признак входа с паролем; иначе — (null, false) — приложение
        /// завершает работу. При входе с паролем вызывающий код после
        /// <see cref="IProfileService.SetCurrentProfile"/> должен взвести флаг разблокировки
        /// приватных баз (MarkPrivateBasesUnlocked), так как SetCurrentProfile его сбрасывает.
        /// </summary>
        public static (string? ProfileId, bool PasswordEntered) ShowLogin(IProfileService profileService)
        {
            ApplyActiveTheme();

            var window = new LoginWindow(profileService);
            window.ShowDialogSync();
            return (window.SelectedProfileId, window.PasswordEntered);
        }

        /// <summary>
        /// Применяет сохранённую цветовую схему и вариант темы, чтобы окно входа выглядело так же,
        /// как остальные окна приложения. При запуске тема ещё не применена (она загружается позже,
        /// после выбора профиля), поэтому скиним её здесь (issue #200). При смене пользователя в
        /// работающем приложении повторное применение безвредно — схема уже актуальна.
        /// </summary>
        private static void ApplyActiveTheme()
        {
            try
            {
                var settings = AppServices.GetRequiredService<IInfobaseRepository>().LoadSettings();
                var mergedScheme = Models.ColorScheme.FromLegacy(
                    settings.ActiveColorScheme, settings.LightColorScheme, settings.DarkColorScheme);
                // Полноценная тема (FullTheme с миграцией из устаревшего Theme), поверх
                // неё — пользовательская цветовая схема (порядок: сначала тема, затем схема).
                var fullTheme = settings.NormalizeThemeSelection();
                ThemeManager.SetOverrides(settings.IconSetOverride, settings.WindowButtonStyleOverride);
                ThemeManager.ApplyFullTheme(fullTheme);
                // Сохранённый базовый вариант (Theme="Dark") применяем поверх полноценной
                // темы: тумблер «Светлая/Тёмная» не меняет FullTheme, и без этого выбора
                // вариант терялся при перезапуске (в т.ч. после автообновления). Вариант
                // задаётся до ApplyScheme — тот выбирает палитру по CurrentTheme.
                // Issue #184: при включённом следовании за режимом ОС окно входа тоже
                // берёт текущий режим ОС (на Linux детектор возвращает null — действует
                // сохранённая тема); сохранённый выбор — фолбэк.
                if (StartupThemeResolver.ResolveStartupDarkVariant(settings) is bool darkVariant)
                    ThemeManager.ApplyTheme(darkVariant);
                // Оптимизация старта (аудит производительности): ApplyFullTheme/ApplyTheme
                // уже наложили палитру — идентичную схему повторно не накладываем
                // (иначе все DynamicResource-потребители перерисовывались дважды).
                if (!ThemeManager.CurrentScheme.SamePaletteAs(mergedScheme))
                    ThemeManager.ApplyScheme(mergedScheme);
            }
            catch (Exception ex)
            {
                // Тема не должна блокировать вход: без неё используется тема по умолчанию,
                // но причина фиксируется в журнале — тема при входе бывает «виновата»
                // в пустых окнах/нечитаемых формах, диагностика полезна.
                try { AppServices.GetRequiredService<IAppLogger>().Warn($"LoginWindow: не удалось применить тему при старте: {ex.Message}"); }
                catch { /* журнал недоступен — не блокируем вход */ }
            }
        }

        public LoginWindow(IProfileService profileService)
        {
            _profileService = profileService;
            Title = LocalizationManager.T("Auth.Title");
            // Кегль окна из разметки: подписи без явного размера берут его по наследству.
            FontSize = 13;
            Width = 460;
            // Авторазмер по контенту (аудит UI): фиксированная высота сжимала список при
            // 4+ профилях. NaN (Height) — авторасчёт по контенту; границы высоты — из
            // общей политики (issue #164, 1.0.1.121): MinHeight 220, MaxHeight 560.
            Height = double.NaN;
            MinHeight = DialogWorkAreaPolicy.Login.MinHeight;
            MaxHeight = DialogWorkAreaPolicy.Login.MaxHeight;
            MinWidth = 400;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var grid = new Grid { Margin = new Thickness(16) };
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            // Issue #164 (1.0.1.121): строка списка — Auto, а не Star. В окне с
            // авторазмером (Height = NaN) Star-строка резервировала пустое место над
            // полем пароля даже при скрытом списке (одна учётная запись).
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var hint = new TextBlock
            {
                Text = LocalizationManager.T("Auth.SelectAccountHint"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
                Opacity = 0.85
            };
            Grid.SetRow(hint, 0);

            // Одна учётная запись (issue #164): окно показывается только ради пароля,
            // список выбора из одной строки не нужен — скрываем его и поясняем, что
            // требуется пароль именно этой записи.
            if (profileService.Profiles.Count <= 1)
            {
                hint.Text = LocalizationManager.T("Auth.EnterPasswordHint");
            }

            _profilesList = new ListBox
            {
                Margin = new Thickness(0, 0, 0, 12),
                ItemsSource = profileService.Profiles,
                DisplayMemberBinding = new Avalonia.Data.Binding("Name"),
                // Аудит UI P3a: порядок табуляции совпадает с визуальным.
                TabIndex = 0,
                // Issue #164 (1.0.1.121): при многих профилях прокрутка остаётся внутри
                // списка, а окно (Height = NaN) не выходит за экран.
                MaxHeight = 280,
                IsVisible = profileService.Profiles.Count > 1
            };
            _profilesList.SelectionChanged += (_, _) => OnSelectionChanged();
            Grid.SetRow(_profilesList, 1);

            _passwordPanel = new StackPanel
            {
                Spacing = 4,
                Margin = new Thickness(0, 0, 0, 12),
                IsVisible = false
            };
            // Подпись показывает, в какую запись входим (issue #164): префикс из локализации,
            // имя активной записи — жирным. Текст собирается в ApplySelectionState по формату
            // Auth.PasswordForAccountFormat («Пароль учётной записи {0}»).
            _passwordLabel = new TextBlock();
            ThemeBrushes.Bind(_passwordLabel, TextBlock.ForegroundProperty, "FormLabelBrush");
            _passwordPanel.Children.Add(_passwordLabel);
            _passwordInput = new PasswordBox { TabIndex = 1 };
            _passwordInput.Styled(ControlThemes.ModernPasswordBox);
            // Отступ из разметки (LoginWindow.xaml), общая тема даёт 10,6.
            _passwordInput.Padding = new Thickness(8, 6);
            _passwordInput.KeyDown += OnPasswordInput_KeyDown;
            _passwordPanel.Children.Add(_passwordInput);
            Grid.SetRow(_passwordPanel, 2);

            // Ошибка на семантической кисти темы (аудит UI, п. 2.2) вместо Brushes.IndianRed.
            _errorLabel = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
                IsVisible = false
            };
            ThemeBrushes.Bind(_errorLabel, TextBlock.ForegroundProperty, "ErrorBrush");
            Grid.SetRow(_errorLabel, 3);

            var buttons = BuildLoginButtons();
            Grid.SetRow(buttons, 4);

            grid.Children.Add(hint);
            grid.Children.Add(_profilesList);
            grid.Children.Add(_passwordPanel);
            grid.Children.Add(_errorLabel);
            grid.Children.Add(buttons);

            Content = grid;

            // Issue #164 (1.0.1.121): верхняя граница высоты клампится по рабочей
            // области текущего монитора (общая политика размеров).
            ApplyWorkAreaLimits();

            Opened += (_, _) =>
            {
                if (_profilesList.Items.Count > 0)
                    _profilesList.SelectedIndex = 0;
                ApplySelectionState();
            };
        }

        /// <summary>
        /// Issue #164 (1.0.1.121): окно входа растягивается по содержимому
        /// (<c>Height = NaN</c>), поэтому <c>MinHeight</c>/<c>MaxHeight</c> берутся из
        /// профиля <see cref="DialogWorkAreaPolicy.Login"/> и клампятся по рабочей
        /// области текущего монитора (как в редакторе «Утилит»). Длинный список
        /// профилей не растянет окно на весь экран — прокрутка остаётся в списке.
        /// </summary>
        private void ApplyWorkAreaLimits()
        {
            try
            {
                var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                if (screen is null || screen.Scaling <= 0)
                    return;
                var dipHeight = screen.WorkingArea.Height / screen.Scaling;
                var size = DialogWorkAreaPolicy.Recommend(
                    DialogWorkAreaPolicy.Login,
                    dipHeight);
                MinHeight = size.MinHeight;
                MaxHeight = size.MaxHeight;
            }
            catch
            {
                // Геометрия — вспомогательная возможность: окно откроется с размерами
                // профиля (MinHeight 220, MaxHeight 560) и не заблокирует вход.
            }
        }

        private UserProfile? SelectedProfile =>
            _profilesList.SelectedItem as UserProfile;

        private void OnSelectionChanged()
        {
            _errorLabel.IsVisible = false;
            ApplySelectionState();
        }

        private void ApplySelectionState()
        {
            var profile = SelectedProfile;
            var hasPassword = profile?.HasPassword == true;
            _passwordPanel.IsVisible = hasPassword;

            // Формат локализации содержит подстановку {0}; имя выносим в отдельный Run
            // с полужирным начертанием, остальной текст формата остаётся обычным.
            var format = LocalizationManager.T("Auth.PasswordForAccountFormat");
            var placeholder = format.IndexOf("{0}", StringComparison.Ordinal);
            string prefix, account, suffix;
            if (placeholder < 0)
            {
                prefix = format;
                account = string.Empty;
                suffix = string.Empty;
            }
            else
            {
                prefix = format.Substring(0, placeholder);
                account = profile?.Name ?? string.Empty;
                suffix = format.Substring(placeholder + 3);
            }

            _passwordLabel.Inlines.Clear();
            _passwordLabel.Inlines.Add(new Avalonia.Controls.Documents.Run { Text = prefix });
            _passwordLabel.Inlines.Add(new Avalonia.Controls.Documents.Run
            {
                Text = account,
                FontWeight = FontWeight.Bold
            });
            _passwordLabel.Inlines.Add(new Avalonia.Controls.Documents.Run { Text = suffix });

            if (hasPassword)
            {
                _passwordInput.Focus();
                _passwordInput.Clear();
            }
        }

        private void OnPasswordInput_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                TryLogin();
                e.Handled = true;
            }
        }

        private StackPanel BuildLoginButtons()
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8
            };

            // Оформление по разметке (LoginWindow.xaml): обе кнопки в стиле
            // основной, у отмены заливка мягкая, у входа акцентная. Порядок кнопок —
            // по конвенции проекта (issue #98): главная кнопка слева, «Отмена» справа.
            var cancel = BuildCancelButton(110);

            var loginCaption = new TextBlock
            {
                Text = LocalizationManager.T("Auth.Login"),
                VerticalAlignment = VerticalAlignment.Center
            };
            var login = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    // Акцентная кнопка входа: значок — TextOnAccentBrush (аудит UI P0-1).
                    Children = { IconHelper.MakeIcon("IconOk", UiMetrics.IconControl, "TextOnAccentBrush"), loginCaption }
                },
                Width = 130,
                IsDefault = true,
                // Аудит UI P3a: кнопки идут после полей формы.
                TabIndex = 900
            };
            login.Styled(ControlThemes.DialogConfirmButton);
            RegisterConfirmCaption(loginCaption, "Auth.Login");
            login.Click += (_, _) => TryLogin();
            panel.Children.Add(login);
            panel.Children.Add(cancel);

            return panel;
        }

        private void TryLogin()
        {
            // Любой сбой при входе (например, ошибка проверки пароля) показываем понятным
            // сообщением в самом окне, а не роняем приложение необработанным исключением.
            try
            {
                var profile = SelectedProfile;
                if (profile == null)
                {
                    ShowError(LocalizationManager.T("Auth.EmptySelection"));
                    return;
                }

                if (profile.HasPassword && !_profileService.VerifyPassword(profile.Id, _passwordInput.Password))
                {
                    ShowError(LocalizationManager.T("Auth.WrongPassword"));
                    _passwordInput.Clear();
                    _passwordInput.Focus();
                    return;
                }

                SelectedProfileId = profile.Id;
                // Вход с паролем защищённого профиля автоматически разблокирует
                // приватные базы (0.3.9.85). Флаг взводит вызывающий код ПОСЛЕ
                // SetCurrentProfile, который сбрасывает его для нового профиля.
                PasswordEntered = profile.HasPassword;
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                ShowError(string.Format(LocalizationManager.T("Auth.LoginError"), ex.Message));
            }
        }

        private void ShowError(string message)
        {
            _errorLabel.Text = message;
            _errorLabel.IsVisible = true;
        }
    }
}
#endif