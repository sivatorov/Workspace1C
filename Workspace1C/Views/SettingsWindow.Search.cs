#if WINDOWS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workspace1C.Services;

namespace Workspace1C
{
    /// <summary>
    /// Поиск по настройкам (issue #201) для версии под Windows: поле ввода,
    /// всплывающий список совпадений и навигация к найденной настройке.
    ///
    /// Логика каталога и фильтра — в общем чистом сервисе
    /// <see cref="SettingsSearchIndex"/>/<see cref="SettingsSearchFilter"/>.
    /// Здесь — только платформенная часть: переключение вкладок и фокус.
    /// </summary>
    public partial class SettingsWindow
    {
        /// <summary>
        /// Реакция на ввод в поле поиска: пересобирает плоский список совпадений
        /// (заголовок + путь-раздел) и открывает/закрывает всплывающий список.
        /// </summary>
        private void OnSettingsSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateSettingsSearchResults();
        }

        /// <summary>
        /// Сброс поиска по настройкам (issue #207): очищает поле и возвращает фокус.
        /// Пустой текст пересобирает результаты — попап и «ничего не найдено»
        /// закрываются существующей логикой <see cref="UpdateSettingsSearchResults"/>.
        /// </summary>
        private void OnSettingsSearchClear(object sender, RoutedEventArgs e)
        {
            if (SettingsSearchBox == null)
                return;

            SettingsSearchBox.Text = string.Empty;
            SettingsSearchBox.Focus();
        }

        /// <summary>
        /// Очистка поиска по настройкам по Esc (issue #207): если фокус в поле поиска и
        /// текст непустой — очищаем запрос (пустой текст закрывает попап результатов
        /// существующей логикой <see cref="UpdateSettingsSearchResults"/>) и помечаем Esc
        /// обработанным, чтобы окно не закрылось кнопкой «Отмена» (IsCancel). Возвращает
        /// <c>true</c>, если клавиша поглощена и окно закрывать не нужно.
        /// </summary>
        private bool TryClearSettingsSearchOnEscape(KeyEventArgs e)
        {
            if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None)
                return false;

            if (SettingsSearchBox is not null &&
                SettingsSearchBox.IsKeyboardFocusWithin &&
                !string.IsNullOrEmpty(SettingsSearchBox.Text))
            {
                SettingsSearchBox.Text = string.Empty;
                e.Handled = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Обновляет результаты поиска по текущему запросу. Пустой запрос очищает
        /// список и прячет попап (issue #201: «пустой запрос → пусто»).
        /// </summary>
        private void UpdateSettingsSearchResults()
        {
            var query = SettingsSearchBox?.Text;
            var hasQuery = !string.IsNullOrWhiteSpace(query);

            if (SettingsSearchPlaceholder != null)
                SettingsSearchPlaceholder.Visibility = hasQuery ? Visibility.Collapsed : Visibility.Visible;

            // Кнопка очистки видна только при непустом запросе (issue #207).
            if (SettingsSearchClearButton != null)
                SettingsSearchClearButton.Visibility = hasQuery ? Visibility.Visible : Visibility.Collapsed;

            if (!hasQuery)
            {
                if (SettingsSearchResultsList != null)
                    SettingsSearchResultsList.ItemsSource = null;
                if (SettingsSearchPopup != null)
                    SettingsSearchPopup.IsOpen = false;
                if (SettingsSearchNoResults != null)
                    SettingsSearchNoResults.Visibility = Visibility.Collapsed;
                return;
            }

            var matches = SettingsSearchFilter.Search(query, SettingsSearchIndex.Entries);
            var results = SettingsSearchIndex.ToResults(matches);

            if (SettingsSearchResultsList != null)
                SettingsSearchResultsList.ItemsSource = results;
            if (SettingsSearchPopup != null)
                SettingsSearchPopup.IsOpen = results.Count > 0;
            if (SettingsSearchNoResults != null)
                SettingsSearchNoResults.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Выбор совпадения: переход на нужную верхнюю и под-вкладку и фокус
        /// соответствующего контрола (по имени из каталога).
        /// </summary>
        private void OnSettingsSearchResultSelected(object sender, SelectionChangedEventArgs e)
        {
            if (SettingsSearchResultsList?.SelectedItem is not SettingsSearchResult result)
                return;

            NavigateToSearchTarget(result.TargetTabKey, result.ControlName);

            if (SettingsSearchPopup != null)
                SettingsSearchPopup.IsOpen = false;
        }

        /// <summary>
        /// Переходит к целевой верхней вкладке, под-вкладке и (при наличии)
        /// вложенной под-вкладке (issue #201, например <c>BehaviorSubTabs</c>),
        /// затем фокусирует контрол настройки. Навигация описывается картой
        /// <see cref="SettingsSearchIndex.Targets"/>, имена вкладок совпадают с
        /// <c>x:Name</c> в разметке.
        /// </summary>
        private void NavigateToSearchTarget(string targetKey, string? controlName)
        {
            if (!SettingsSearchIndex.Targets.TryGetValue(targetKey, out var target))
                return;

            if (SettingsTabs != null && FindName(target.TopTabName) is TabItem topTab)
                SettingsTabs.SelectedItem = topTab;

            if (target.SubTabControlName != null &&
                FindName(target.SubTabControlName) is TabControl subTabs &&
                target.SubTabIndex >= 0 && target.SubTabIndex < subTabs.Items.Count)
            {
                subTabs.SelectedIndex = target.SubTabIndex;
            }

            // Третий уровень: вложенная под-вкладка (например, BehaviorSubTabs
            // внутри «Поведение и язык») — «Запуск и трей» / «Поведение приложения».
            if (target.NestedSubTabControlName != null &&
                FindName(target.NestedSubTabControlName) is TabControl nestedTabs &&
                target.NestedSubTabIndex >= 0 && target.NestedSubTabIndex < nestedTabs.Items.Count)
            {
                nestedTabs.SelectedIndex = target.NestedSubTabIndex;
            }

            if (string.IsNullOrEmpty(controlName))
                return;

            // Фокус — после раскладки выбранной вкладки (контент вкладки может
            // быть создан лишь при переключении).
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (FindName(controlName) is FrameworkElement element)
                {
                    element.BringIntoView();
                    element.Focus();
                }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }
}
#endif
