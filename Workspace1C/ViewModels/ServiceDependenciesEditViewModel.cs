using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// ViewModel окна редактирования зависимостей службы (issue #221).
/// Выполнена в стиле <see cref="ServiceGroupEditViewModel"/>: отображает имя службы
/// (<see cref="DisplayName"/> и <see cref="ServiceName"/>), два списка —
/// <see cref="Dependencies"/> (выбранные зависимости в порядке запуска) и
/// <see cref="AvailableServices"/> (доступные службы, отфильтрованные через
/// <see cref="ServiceDependencyResolver.GetAvailableDependencies"/> с защитой от циклов),
/// кнопки переноса и порядка (MoveLeft/MoveRight/MoveUp/MoveDown), «Сохранить» (всегда
/// активна, 0 зависимостей допустимо) и «Отмена».
/// Чистый .NET без платформенных зависимостей — используется обеими платформами (WPF и Avalonia).
/// </summary>
public sealed class ServiceDependenciesEditViewModel : ViewModelBase
{
    private string? _selectedAvailable;
    private string? _selectedDependency;
    private string _alias = string.Empty;

    private RelayCommand? _moveLeftCommand;
    private RelayCommand? _moveRightCommand;
    private RelayCommand? _moveUpCommand;
    private RelayCommand? _moveDownCommand;
    private RelayCommand? _saveCommand;
    private RelayCommand? _cancelCommand;

    /// <param name="serviceName">Системное имя редактируемой службы.</param>
    /// <param name="displayName">Отображаемое имя службы (fallback — <paramref name="serviceName"/>).</param>
    /// <param name="currentDependencies">Текущие прямые зависимости службы (в порядке запуска).</param>
    /// <param name="allServices">Все службы, добавленные в окно управления службами.</param>
    /// <param name="allDependencies">Текущий граф зависимостей всех служб (для фильтрации циклов).</param>
    public ServiceDependenciesEditViewModel(
        string serviceName,
        string? displayName,
        IReadOnlyList<string>? currentDependencies,
        IReadOnlyList<string>? allServices,
        IReadOnlyDictionary<string, List<string>>? allDependencies = null,
        string? currentAlias = null)
    {
        ServiceName = (serviceName ?? string.Empty).Trim();
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? ServiceName : displayName.Trim();
        _alias = (currentAlias ?? string.Empty).Trim();

        // Текущие прямые зависимости службы (с сохранением порядка, без дубликатов и самозависимости).
        var seenDeps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (currentDependencies is not null)
        {
            foreach (var raw in currentDependencies)
            {
                var name = (raw ?? string.Empty).Trim();
                if (name.Length == 0 || string.Equals(name, ServiceName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seenDeps.Add(name))
                    Dependencies.Add(name);
            }
        }

        // Доступные службы: фильтруем через ServiceDependencyResolver.GetAvailableDependencies
        // (исключаем саму службу, службы, создающие цикл, и уже выбранные зависимости).
        var available = ServiceDependencyResolver.GetAvailableDependencies(
            ServiceName,
            allServices ?? Array.Empty<string>(),
            allDependencies);
        foreach (var name in available)
        {
            if (!seenDeps.Contains(name))
                AvailableServices.Add(name);
        }
    }

    /// <summary>Системное имя редактируемой службы.</summary>
    public string ServiceName { get; }

    /// <summary>Отображаемое имя редактируемой службы.</summary>
    public string DisplayName { get; }

    /// <summary>Пользовательский псевдоним службы (issue #241; пусто — использовать системное имя).</summary>
    public string Alias
    {
        get => _alias;
        set => SetProperty(ref _alias, value ?? string.Empty);
    }

    /// <summary>Выбранные зависимости службы (порядок запуска задаёт пользователь) — левый список.</summary>
    public ObservableCollection<string> Dependencies { get; } = new();

    /// <summary>Доступные службы (без циклов и самой службы) — правый список.</summary>
    public ObservableCollection<string> AvailableServices { get; } = new();

    /// <summary>Выбранная служба в «Доступные службы» (перенос кнопкой «Влево»).</summary>
    public string? SelectedAvailable
    {
        get => _selectedAvailable;
        set
        {
            if (SetProperty(ref _selectedAvailable, value))
                RaiseMoveCommandsCanExecuteChanged();
        }
    }

    /// <summary>Выбранная зависимость в списке «Зависит от служб» (кнопки «Вправо/Вверх/Вниз»).</summary>
    public string? SelectedDependency
    {
        get => _selectedDependency;
        set
        {
            if (SetProperty(ref _selectedDependency, value))
                RaiseMoveCommandsCanExecuteChanged();
        }
    }

    /// <summary>«Сохранить» всегда доступно (0 зависимостей допустимо).</summary>
    public bool CanSave => true;

    /// <summary>«Влево»: перенос выбранной службы из «Доступные службы» в «Зависит от служб».</summary>
    public ICommand MoveLeftCommand => _moveLeftCommand ??=
        new RelayCommand(MoveLeft, () => SelectedAvailable is not null);

    /// <summary>«Вправо»: удаление выбранной зависимости обратно в «Доступные службы».</summary>
    public ICommand MoveRightCommand => _moveRightCommand ??=
        new RelayCommand(MoveRight, () => SelectedDependency is not null);

    /// <summary>«Вверх»: переместить выбранную зависимость выше в порядке запуска.</summary>
    public ICommand MoveUpCommand => _moveUpCommand ??=
        new RelayCommand(MoveUp, CanMoveUp);

    /// <summary>«Вниз»: переместить выбранную зависимость ниже в порядке запуска.</summary>
    public ICommand MoveDownCommand => _moveDownCommand ??=
        new RelayCommand(MoveDown, CanMoveDown);

    /// <summary>«Сохранить»: зафиксировать список зависимостей и закрыть окно.</summary>
    public ICommand SaveCommand => _saveCommand ??=
        new RelayCommand(Save, () => CanSave);

    /// <summary>«Отмена»: закрыть окно без сохранения.</summary>
    public ICommand CancelCommand => _cancelCommand ??= new RelayCommand(Cancel);

    /// <summary>Запрос на закрытие окна (WPF/Avalonia подписываются и закрывают диалог).</summary>
    public event Action? CloseRequested;

    /// <summary>Признак сохранения («Сохранить» → true; «Отмена» → false).</summary>
    public bool IsSaved { get; private set; }

    /// <summary>Результат сохранения: список зависимостей в порядке запуска или null при отмене.</summary>
    public IReadOnlyList<string>? Result { get; private set; }

    private void MoveLeft()
    {
        var name = SelectedAvailable;
        if (name is null)
            return;
        AvailableServices.Remove(name);
        Dependencies.Add(name);
        SelectedAvailable = null;
        SelectedDependency = name;
    }

    private void MoveRight()
    {
        var name = SelectedDependency;
        if (name is null)
            return;
        Dependencies.Remove(name);
        AvailableServices.Add(name);
        SelectedDependency = null;
        SelectedAvailable = name;
    }

    private bool CanMoveUp()
    {
        var index = IndexOfDependency();
        return index > 0;
    }

    private bool CanMoveDown()
    {
        var index = IndexOfDependency();
        return index >= 0 && index < Dependencies.Count - 1;
    }

    private int IndexOfDependency()
    {
        var name = SelectedDependency;
        if (name is null)
            return -1;
        return Dependencies.IndexOf(name);
    }

    private void MoveUp()
    {
        var index = IndexOfDependency();
        if (index <= 0)
            return;
        Dependencies.Move(index, index - 1);
        RaiseMoveCommandsCanExecuteChanged();
    }

    private void MoveDown()
    {
        var index = IndexOfDependency();
        if (index < 0 || index >= Dependencies.Count - 1)
            return;
        Dependencies.Move(index, index + 1);
        RaiseMoveCommandsCanExecuteChanged();
    }

    private void Save()
    {
        Result = Dependencies.ToList();
        IsSaved = true;
        CloseRequested?.Invoke();
    }

    private void Cancel()
    {
        IsSaved = false;
        CloseRequested?.Invoke();
    }

    private void RaiseMoveCommandsCanExecuteChanged()
    {
        _moveLeftCommand?.RaiseCanExecuteChanged();
        _moveRightCommand?.RaiseCanExecuteChanged();
        _moveUpCommand?.RaiseCanExecuteChanged();
        _moveDownCommand?.RaiseCanExecuteChanged();
    }
}
