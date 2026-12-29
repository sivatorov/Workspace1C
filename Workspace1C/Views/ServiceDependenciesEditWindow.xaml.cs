using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using Workspace1C.Localization;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Окно редактирования зависимостей службы (issue #221, Windows/WPF).
    /// Выполнено по образцу <see cref="ServiceGroupEditWindow"/>: вся логика в чистой
    /// <see cref="ServiceDependenciesEditViewModel"/>; окно модальное, по «Сохранить»
    /// возвращает <see cref="Result"/>, по «Отмена» — null.
    /// </summary>
    public partial class ServiceDependenciesEditWindow : Window
    {
        private readonly ServiceDependenciesEditViewModel _vm;

        public ServiceDependenciesEditWindow(
            string serviceName,
            string displayName,
            IReadOnlyList<string> currentDependencies,
            IReadOnlyList<string> allServices,
            IReadOnlyDictionary<string, List<string>>? allDependencies,
            string? currentAlias = null)
        {
            InitializeComponent();

            _vm = new ServiceDependenciesEditViewModel(
                serviceName, displayName, currentDependencies, allServices, allDependencies, currentAlias);
            DataContext = _vm;

            Title = LocalizationManager.T("Services.Dependencies.Title");
            _vm.CloseRequested += OnVmCloseRequested;
            PreviewKeyDown += OnWindowPreviewKeyDown;
        }

        /// <summary>Результат «Сохранить»: список зависимостей в порядке запуска или null.</summary>
        public IReadOnlyList<string>? Result => _vm.Result;

        /// <summary>Заданный пользователем псевдоним службы (пусто — использовать системное имя).</summary>
        public string Alias => _vm.Alias.Trim();

        private void OnVmCloseRequested() => DialogResult = _vm.IsSaved;

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                DialogResult = false;
                e.Handled = true;
            }
        }
    }
}
