#if WINDOWS
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>Main ViewModel (partial class split by feature blocks, see MainViewModel.*.cs).</summary>
public partial class MainViewModel : ViewModelBase
{
    private void SelectInfobase(object? parameter)
    {
        if (parameter is Infobase infobase)
        {
            SelectedInfobase = infobase;
        }
    }

    private void Refresh(object? parameter)
    {
        Infobases.Clear();
        foreach (var infobase in _repository.Load())
        {
            Infobases.Add(infobase);
        }
        SelectedInfobase = null;
        // Состав блока «Информация о подключении» пересобирается и при обновлении
        // списка (issue #138, 1.0.1.84).
        RebuildConnectionInfoFields();
        Save();
        RebuildGroupTree();
        RefreshFileMetadata();

        // Фоновое дочитывание свойств конфигурации здесь НЕ запускается (issue #174):
        // при импорте/обновлении списка оно было лишним, а на недоступном сервере
        // занимало ~8 с на базу. Только явная команда «Обновить информацию» читает свойства.
    }

    /// <summary>
    /// Открывает мастер добавления (выбор типа: информационная база или группа).
    /// </summary>
    private void AddInfobase(object? parameter)
    {
        var addDialog = new AddEditWindow
        {
            Owner = Application.Current.MainWindow
        };
        if (addDialog.ShowDialog() != true)
            return;

        var defaultGroupPath = SelectedGroupNode?.Group is not null
            ? SelectedGroupNode.FullPath
            : (SelectedInfobase?.Group ?? string.Empty);

        switch (addDialog.SelectedType)
        {
            case "Group":
                AddGroup();
                break;

            case "CreateEmpty":
            case "CreateFromTemplate":
            {
                var createDlg = new CreateInfobaseWindow(
                    fromTemplate: addDialog.SelectedType == "CreateFromTemplate",
                    platformVersions: _installedPlatformVersions,
                    defaultGroupPath: defaultGroupPath,
                    groups: Groups,
                    availableServers: GetCreateServers())
                {
                    Owner = Application.Current.MainWindow
                };
                if (createDlg.ShowDialog() == true && createDlg.Result is not null)
                {
                    Infobases.Add(createDlg.Result);
                    Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseAdd, createDlg.Result.Name, true);
                    SelectedInfobase = createDlg.Result;
                    Save();
                    RebuildGroupTree();
                    ExportToIbasesAfterLocalChange();
                    _dialogs.ShowInfo(
                        string.Format(LocalizationManager.T("Main.DlgBaseCreated"), createDlg.Result.Name),
                        LocalizationManager.T("Main.DlgBaseCreatedTitle"));
                }
                break;
            }

            default:
            {
                // Существующая база — только регистрация в списке.
                var dialog = new ConnectionSettingsWindow(null, Groups, _installedPlatformVersions, defaultGroupPath,
                    availableServers: GetAvailableServers(), availablePorts: GetAvailablePorts(),
                    availableConfigurations: GetAvailableConfigurations(),
                    customLaunchParameters: CustomLaunchParameters, onCustomLaunchParametersChanged: SetCustomLaunchParameters,
                    availableRepositoryServers: GetAvailableRepositoryServers(),
                    availableTags: AvailableTags)
                {
                    Owner = Application.Current.MainWindow
                };
                if (dialog.ShowDialog() == true)
                {
                    Infobases.Add(dialog.Result);
                    Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseAdd, dialog.Result.Name, true);
                    SelectedInfobase = dialog.Result;
                    Save();
                    RebuildGroupTree();
                    ExportToIbasesAfterLocalChange();
                }
                break;
            }
        }
    }

    /// <summary>
    /// Открывает диалог создания новой группы. Если выбрана группа — создаётся подгруппа внутри неё.
    /// Если выбрана база — родитель = группа этой базы.
    /// </summary>
    private void AddGroup()
    {
        Group? parent = SelectedGroupNode?.Group;
        if (parent is null && !string.IsNullOrWhiteSpace(SelectedInfobase?.Group))
            parent = GroupHierarchyHelper.FindByFullPath(SelectedInfobase!.Group, Groups);

        var dialog = new GroupEditWindow(Groups, parent)
        {
            Owner = Application.Current.MainWindow
        };
        if (dialog.ShowDialog() == true)
        {
            Groups.Add(dialog.Result);
            SaveGroups();
            RebuildGroupTree();
        }
    }

    /// <summary>
    /// Возвращает список серверов 1С из клиент-серверных баз списка (без дублей, по алфавиту).
    /// Используется для выпадающего списка «Сервер» в окне настройки подключения.
    /// </summary>
    private IEnumerable<string> GetAvailableServers()
    {
        return Infobases
            .Where(b => b?.Connection?.Type == ConnectionType.ClientServer)
            .Select(b => b.Connection!.Server?.Trim() ?? string.Empty)
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Имена конфигураций из всех баз списка и из «Имени конфигурации» типовых конфигураций
    /// (без дублей, по алфавиту) для выпадающего списка поля «Конфигурация» в окне настройки
    /// подключения (issue #338). Правило объединения — <see cref="ConnectionSettingsViewModel.MergeAvailableConfigurations"/>.
    /// </summary>
    private IEnumerable<string> GetAvailableConfigurations()
    {
        return ConnectionSettingsViewModel.MergeAvailableConfigurations(
            Infobases.Select(b => b?.ConfigurationName ?? string.Empty),
            AppServices.GetRequiredService<ICustomConfigTypesStore>().LoadAll());
    }

    /// <summary>
    /// Серверы 1С для выпадающего списка окна создания ИБ (issue #305): строки вида
    /// «server:port», когда у базы задан порт сервера, — как в окне правки свойств базы,
    /// где сервер выбирается вместе с портом. Отдельный метод: окно правки свойств
    /// использует сервер и порт отдельными полями и остаётся на <see cref="GetAvailableServers"/>.
    /// </summary>
    private IEnumerable<string> GetCreateServers()
    {
        return Infobases
            .Where(b => b?.Connection?.Type == ConnectionType.ClientServer)
            .Select(b => CreateInfobaseService.Format1CServer(b.Connection!.Server, b.Connection!.Port))
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Возвращает список портов серверов 1С из клиент-серверных баз списка
    /// (без дублей, по возрастанию). Используется для выпадающего списка
    /// «Порт сервера» в окне настройки подключения.
    /// </summary>
    private IEnumerable<int> GetAvailablePorts()
    {
        return Infobases
            .Where(b => b?.Connection?.Type == ConnectionType.ClientServer)
            .Select(b => b.Connection!.Port)
            .Where(p => p > 0)
            .Distinct()
            .OrderBy(p => p);
    }

    /// <summary>
    /// Возвращает список серверов хранилища конфигурации из настроек других баз списка
    /// (без дублей, по алфавиту). Используется для выпадающего списка «Сервер хранилища»
    /// в окне настройки подключения (issue #140).
    /// </summary>
    private IEnumerable<string> GetAvailableRepositoryServers()
    {
        return Infobases
            .Where(b => b?.Repository != null && !string.IsNullOrWhiteSpace(b.Repository.Server))
            .Select(b => b!.Repository!.Server.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Возвращает информационную базу для команд действия строки: если команда вызвана с
    /// параметром-Infobase (кнопка в колонке «Действия»), используется она, иначе — выбранная база.
    /// </summary>
    private Infobase? ResolveActionTarget(object? parameter) =>
        parameter as Infobase ?? SelectedInfobase;

    /// <summary>
    /// Возвращает группу из параметра команды (кнопка в колонке «Действия» строки группы):
    /// параметром служит либо сам узел группы, либо модель группы.
    /// </summary>
    private static Group? ResolveGroup(object? parameter) =>
        parameter is Group g ? g : (parameter as GroupNodeViewModel)?.Group;

    /// <summary>
    /// Редактирует выбранный элемент: базу — через окно подключения, группу — через окно группы.
    /// Тип элемента при редактировании изменить нельзя (база не станет группой и наоборот).
    /// </summary>
    private void EditInfobase(object? parameter) => EditInfobase(parameter, InfobasePropertiesTab.Default);

    /// <summary>
    /// Issue #355: открывает окно свойств базы сразу на вкладке «Платформа».
    /// Вызывается при двойном клике по колонкам «Конфигурация»/«№ релиза».
    /// </summary>
    public void OpenPropertiesOnPlatformTab(Infobase infobase) =>
        EditInfobase(infobase, InfobasePropertiesTab.Platform);

    private void EditInfobase(object? parameter, InfobasePropertiesTab initialTab)
    {
        // Если выбран узел группы — редактируем группу.
        if (SelectedGroupNode?.Group is Group group)
        {
            EditGroup(group);
            return;
        }

        // Служебный узел «Без группы» — меняем его цвет и иконку, как у обычной группы.
        if (IsNoGroupNodeSelected())
        {
            EditNoGroupNode();
            return;
        }

        // Узел «Закреплённые» (без модели группы) — открываем редактор оформления узла
        // (цвет и иконку), как для «Без группы».
        // Если при этом вызвана команда с конкретной базой (кнопка строки базы внутри
        // узла), такую базу редактируем как обычно.
        if (IsPinnedNodeSelected() && parameter is not Infobase)
        {
            EditPinnedNode();
            return;
        }

        var ib = parameter as Infobase ?? SelectedInfobase;
        if (ib is null)
            return;

        var dialog = new ConnectionSettingsWindow(ib, Groups, _installedPlatformVersions,
            availableServers: GetAvailableServers(), availablePorts: GetAvailablePorts(),
            availableConfigurations: GetAvailableConfigurations(),
            customLaunchParameters: CustomLaunchParameters, onCustomLaunchParametersChanged: SetCustomLaunchParameters,
            availableRepositoryServers: GetAvailableRepositoryServers(),
            availableTags: AvailableTags,
            // Issue #355: вкладка «Платформа» при открытии из конфигурационных колонок.
            initialTab: initialTab)
        {
            Owner = Application.Current.MainWindow
        };

        // Перед показом модального окна запоминаем позицию прокрутки списка: даже если
        // пользователь закроет окно без сохранения («Нет») и пересборки не будет, мы сможем
        // вернуть прежнюю позицию — иначе при закрытии модального окна WPF подтягивает
        // выбранную строку в видимую область и список «уезжает» (issue #252).
        TreeModalOpening?.Invoke();

        if (dialog.ShowDialog() == true)
        {
            // Применяем изменения к существующему объекту, а не заменяем его новым.
            // Это важно, потому что на объект могут ссылаться и основной список, и представление.
            // Перенос редактируемых полей вынесен в общий помощник InfobaseEditor.ApplyEdits
            // (один источник для WPF и Avalonia); он же поднимает NotifyAllPropertiesChanged —
            // иначе при активном отборе контейнер строки не пересоздаётся и привязки не
            // перечитывали бы обновлённые значения (issue #35).
            var target = ib;
            InfobaseEditor.ApplyEdits(target, dialog.Result);

            // Правка могла снять или поставить звезду — пересчитываем слоты
            // Alt+1…9, чтобы вкладка, счётчик и список горячих клавиш не
            // разъезжались (issue #194). Как в версии для Avalonia.
            SyncFavoriteHotkeys();

            InfobasesView.Refresh();
            Save();
            RebuildGroupTree();
            // Теги могли измениться (добавлены/удалены/переименованы) —
            // обновляем панель отборов и убираем из фильтра теги, которых больше нет ни на одной базе.
            PruneActiveTagFilters();
            RefreshTagFilterItems();
            // Только выгрузка: импорт сразу после правки затирал режим запуска из ibases.v8i.
            ExportToIbasesAfterLocalChange();

            // Восстанавливаем выделение отредактированной базы ПОСЛЕ пересборки. Во время
            // RebuildGroupTree WPF сбрасывает выбранный элемент дерева, и обработчик
            // SelectedItemChanged(null) очищает SelectedInfobase, поэтому цель, выставленная до
            // пересборки, была бы потеряна. Это нужно и для правки из кнопки «Действия» строки
            // (кнопка строку не выделяет), где SelectedInfobase иначе остался бы пустым.
            SelectedInfobase = target;
            // Ссылка на базу та же, поэтому сеттер молчит — пересобираем строки блока
            // «Информация о подключении» явно после редактирования (issue #138, 1.0.1.84).
            RebuildConnectionInfoFields();
        }
        else
        {
            // Окно закрыто без сохранения («Нет») — пересборки дерева не было, поэтому
            // события TreeRebuilding/TreeRebuilt не сработали и позиция не восстановилась.
            // Возвращаем прежнюю позицию прокрутки явно (issue #252).
            TreeModalClosed?.Invoke();
        }
    }

    /// <summary>
    /// Открывает диалог редактирования выбранной группы.
    /// </summary>
    private void EditGroup(Group group)
    {
        var dialog = new GroupEditWindow(Groups, group.ParentId, group)
        {
            Owner = Application.Current.MainWindow
        };
        if (dialog.ShowDialog() == true)
        {
            // Старые полные пути группы и её потомков фиксируются ДО применения изменений:
            // по ним пересчитываются пути баз (issue #171). Иначе после переименования базы
            // остаются на старом пути, уезжают в «Без группы», а сама группа становится
            // пустой и скрывается из дерева.
            var oldPathsById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var subtreeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { group.Id };
            CollectGroupDescendants(group.Id, subtreeIds);
            foreach (var id in subtreeIds)
            {
                var g = Groups.FirstOrDefault(x =>
                    string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
                if (g is not null)
                    oldPathsById[id] = GroupHierarchyHelper.GetFullPath(g, Groups);
            }
            var oldRootPath = oldPathsById.TryGetValue(group.Id, out var orp) ? orp : string.Empty;

            // Обновляем поля существующего объекта группы (сохраняем ссылку),
            // чтобы иерархия по ParentId и все привязки остались валидными.
            group.Name = dialog.Result.Name;
            group.Description = dialog.Result.Description;
            group.Color = dialog.Result.Color;
            group.IconColor = dialog.Result.IconColor ?? string.Empty;
            group.Icon = dialog.Result.Icon ?? string.Empty;
            group.ParentId = dialog.Result.ParentId;

            var newRootPath = GroupHierarchyHelper.GetFullPath(group, Groups);

            // Пересчитываем Infobase.Group у всех баз подветки на новый полный путь группы,
            // чтобы группа осталась видимой вместе со своими базами после переименования.
            RemapSubtreeInfobasePaths(oldPathsById, oldRootPath, newRootPath);

            SaveGroups();
            Save();
            RebuildGroupTree();

            // Узлы групп пересоздаются при пересборке, поэтому восстанавливаем выделение
            // отредактированной группы на новом узле (по идентификатору модели). Это нужно и для
            // правки из кнопки «Действия» строки группы, где SelectedGroupNode мог быть не выставлен.
            if (!string.IsNullOrEmpty(group.Id) && FindGroupNodeById(GroupNodes, group.Id) is { } editedNode)
                SelectedGroupNode = editedNode;
        }
    }

    /// <summary>
    /// Признак того, что выбран служебный узел «Без группы» (базы без группы).
    /// </summary>
    private bool IsNoGroupNodeSelected() =>
        SelectedGroupNode is { Group: null } node &&
        string.Equals(node.Marker, GroupNodeViewModel.NoGroupMarker, StringComparison.Ordinal);

    /// <summary>
    /// Признак того, что выбран служебный узел «Закреплённые» (закреплённые базы).
    /// Его настройки не редактируются.
    /// </summary>
    private bool IsPinnedNodeSelected() =>
        SelectedGroupNode is { Group: null } node &&
        string.Equals(node.Marker, GroupNodeViewModel.PinnedMarker, StringComparison.Ordinal);

    /// <summary>
    /// Редактирует оформление служебного узла «Без группы» (цвет и иконку)
    /// по аналогии с обычной группой. Изменения сохраняются в настройках приложения.
    /// </summary>
    private void EditNoGroupNode()
    {
        var dialog = new GroupEditWindow(Groups, _noGroupColor, _noGroupIconColor, _noGroupIcon)
        {
            Owner = Application.Current.MainWindow
        };
        if (dialog.ShowDialog() != true)
            return;

        _noGroupColor = string.IsNullOrWhiteSpace(dialog.Result.Color) ? "#6B7280" : dialog.Result.Color;
        _noGroupIconColor = string.IsNullOrWhiteSpace(dialog.Result.IconColor) ? "#FFFFFF" : dialog.Result.IconColor;
        _noGroupIcon = dialog.Result.Icon ?? string.Empty;

        RebuildGroupTree();
        ScheduleSaveSettings();
    }

    /// <summary>
    /// Редактирует оформление служебного узла «Закреплённые» (цвет и иконку)
    /// по аналогии с «Без группы». Изменения сохраняются в настройках приложения.
    /// </summary>
    private void EditPinnedNode()
    {
        var dialog = new GroupEditWindow(Groups, _pinnedColor, _pinnedIconColor, _pinnedIcon)
        {
            Owner = Application.Current.MainWindow
        };
        if (dialog.ShowDialog() != true)
            return;

        _pinnedColor = string.IsNullOrWhiteSpace(dialog.Result.Color) ? "#8B5CF6" : dialog.Result.Color;
        _pinnedIconColor = string.IsNullOrWhiteSpace(dialog.Result.IconColor) ? "#FFFFFF" : dialog.Result.IconColor;
        _pinnedIcon = dialog.Result.Icon ?? string.Empty;

        RebuildGroupTree();
        ScheduleSaveSettings();
    }

    /// <summary>
    /// Удаляет выбранный элемент: базу или группу (с учётом потомков).
    /// </summary>
    private void DeleteSelected(object? parameter)
    {
        // Удаление группы (если выбран узел группы).
        if (SelectedGroupNode?.Group is Group group)
        {
            DeleteGroup(group);
            return;
        }

        var ib = parameter as Infobase ?? SelectedInfobase;
        if (ib is null)
            return;
        var dlg = new Workspace1C.DeleteInfobaseWindow(ib)
        {
            Owner = Application.Current?.MainWindow
        };
        if (dlg.ShowDialog() != true || !dlg.Confirmed)
            return;

        // Единая точка проверки опасных операций (G1/G2): права роли и согласование.
        var gate = Workspace1C.Services.Governance.DangerousOperationGate.Check(
            Workspace1C.Services.Governance.DangerousOperationKind.DeleteInfobase, ib.Name, "delete");
        if (gate.IsBlocked)
        {
            _dialogs.ShowInfo(gate.Message);
            return;
        }

        if (dlg.DeletePhysically)
        {
            var err = InfobaseMaintenanceService.TryDeleteFileBasePhysically(ib);
            if (err is not null)
            {
                _dialogs.ShowError(err, LocalizationManager.T("DeleteInfobase.PhysicalDeleteTitle"));
                // Даже при ошибке на диске продолжаем удаление из списка по запросу пользователя
                if (!_dialogs.Confirm(
                        LocalizationManager.T("Main.ConfirmDeleteFromList"),
                        LocalizationManager.T("Main.DeleteFromListTitle")))
                    return;
            }
        }

        // Issue #119: очистка локального кэша базы при удалении из списка (по флагу
        // диалога, включён по умолчанию). Junction-safe: ссылки не удаляются —
        // очищается только содержимое цели. Ошибки кэша не блокируют удаление базы.
        if (dlg.DeleteCache)
        {
            var cacheRemoved = OneCCacheCleaner.Clear(ib, OneCCacheKind.All);
            Log.Info(LogCategory.Cache,
                $"CACHE cleared on delete «{ib.Name}»: удалено каталогов={cacheRemoved}");
        }

        Infobases.Remove(ib);
        Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseRemove, ib.Name, true);
        if (ReferenceEquals(SelectedInfobase, ib))
            SelectedInfobase = null;
        Save();
        RebuildGroupTree();
        ExportToIbasesAfterLocalChange();
    }

    /// <summary>
    /// Удаляет группу. Если внутри группы есть дочерние группы или информационные базы,
    /// удаление запрещается: сначала нужно очистить содержимое группы.
    /// </summary>
    private void DeleteGroup(Group group)
    {
        // Проверяем наличие дочерних групп.
        var subgroupCount = Groups.Count(g =>
            string.Equals(g.ParentId, group.Id, StringComparison.OrdinalIgnoreCase));

        // Проверяем наличие баз в группе и всех её подгруппах (по полному пути группы).
        var groupPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectGroupPaths(group.Id, groupPaths);
        var infobaseCount = Infobases.Count(ib =>
            !string.IsNullOrWhiteSpace(ib.Group) &&
            groupPaths.Contains(ib.Group.Trim()));

        // Удаление группы, содержащей подгруппы или базы, запрещено.
        if (subgroupCount > 0 || infobaseCount > 0)
        {
            var reasons = new List<string>();
            if (subgroupCount > 0)
                reasons.Add(string.Format(LocalizationManager.T("Main.SubgroupsCount"), subgroupCount));
            if (infobaseCount > 0)
                reasons.Add(string.Format(LocalizationManager.T("Main.InfobasesCount"), infobaseCount));

            _dialogs.ShowWarning(
                string.Format(LocalizationManager.T("Main.DeleteGroupImpossible"), group.Name) + "\n\n" +
                LocalizationManager.T("Main.DeleteGroupContains") + "\n" +
                string.Join("\n", reasons.Select(r => "• " + r)) + ".\n\n" +
                LocalizationManager.T("Main.DeleteGroupFirstMove"),
                LocalizationManager.T("Main.DeleteGroupImpossibleTitle"));
            return;
        }

        if (!_dialogs.Confirm(
            string.Format(LocalizationManager.T("Main.DeleteGroupConfirm"), group.Name),
            LocalizationManager.T("Main.DeleteGroupConfirmTitle")))
            return;

        // Полный путь удаляемой пустой группы запоминаем ДО удаления из коллекции:
        // после Groups.Remove путь уже не построить. Список защищает группу от
        // возвращения при синхронизации с ibases.v8i (issue #327).
        var deletedGroupPath = GroupHierarchyHelper.GetFullPath(group, Groups);

        Groups.Remove(group);
        if (!string.IsNullOrWhiteSpace(deletedGroupPath))
        {
            try { _deletedGroupPaths.Add(deletedGroupPath); }
            catch { /* хранение не должно ломать удаление группы */ }
        }

        SelectedGroupNode = null;
        SaveGroups();
        RebuildGroupTree();
    }

    /// <summary>
    /// Собирает полные пути указанной группы и всех её потомков в иерархии.
    /// Используется для проверки наличия баз внутри группы перед её удалением.
    /// </summary>
    private void CollectGroupPaths(string groupId, ISet<string> result)
    {
        var descendants = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { groupId };
        CollectGroupDescendants(groupId, descendants);

        foreach (var id in descendants)
        {
            var g = Groups.FirstOrDefault(x =>
                string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (g is not null)
            {
                result.Add(GroupHierarchyHelper.GetFullPath(g, Groups));
            }
        }
    }

    /// <summary>
    /// Собирает идентификаторы всех групп-потомков указанной группы.
    /// </summary>
    private void CollectGroupDescendants(string parentId, ISet<string> result)
    {
        var children = Groups
            .Where(g => string.Equals(g.ParentId, parentId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var child in children)
        {
            if (result.Add(child.Id))
            {
                CollectGroupDescendants(child.Id, result);
            }
        }
    }

    private void ToggleFavorite(object? parameter)
    {
        if (SelectedInfobase is null)
            return;
        ApplyFavoriteToggle(SelectedInfobase);
    }

    private void ToggleFavoriteFor(object? parameter)
    {
        if (parameter is not Infobase infobase)
            return;
        ApplyFavoriteToggle(infobase);
    }

    /// <summary>
    /// Переключает избранное без полной перестройки дерева, если фильтр не скрывает базу.
    /// Иконка обновляется через INotifyPropertyChanged; сохранение — отложенное.
    /// При добавлении в избранное назначается свободный слот Alt+1…9.
    /// </summary>
    private void ApplyFavoriteToggle(Infobase infobase)
    {
        infobase.IsFavorite = !infobase.IsFavorite;
        // Кэш «Избранное»/«Недавние» (issue #21): сбрасываем всегда — ниже пересборка
        // идёт только при активном фильтре, а без него кэш остался бы устаревшим.
        _listFilter.Invalidate();

        var key = FavoriteKey(infobase);
        if (infobase.IsFavorite)
        {
            if (!_favoriteHotkeyIds.Contains(key) && _favoriteHotkeyIds.Count < 9)
                _favoriteHotkeyIds.Add(key);
        }
        else
        {
            _favoriteHotkeyIds.Remove(key);
        }

        SyncFavoriteHotkeys();

        // Перестройка нужна только если список/дерево должны изменить состав
        // (фильтр «Только избранные», поиск, отбор по тегу).
        if (ShowFavoritesOnly
            || !string.IsNullOrWhiteSpace(SearchText)
            || HasActiveTagFilter)
        {
            InfobasesView.Refresh();
            RebuildGroupTree();
        }

        ScheduleSave();
        ScheduleSaveSettings();
    }

    /// <summary>Запускает избранную базу по номеру горячей клавиши (1–9 → Alt+N).</summary>

    /// <summary>
    /// Недавние базы по дате последнего запуска (для меню трея).
    /// Приватные базы заблокированного профиля не показываются (0.3.9.85).
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<Models.Infobase> GetRecentInfobases(int count = 7)
    {
        return Infobases
            .Where(i => i.LastLaunchDate.HasValue && IsVisibleForPrivateFilter(i))
            .OrderByDescending(i => i.LastLaunchDate)
            .Take(Math.Max(1, count))
            .ToList();
    }

    /// <summary>Запуск базы по Id из меню трея (без активации окна).</summary>
    public void LaunchInfobaseById(string id, bool isConfigurator)
    {
        var ib = Infobases.FirstOrDefault(i => i.Id == id);
        if (ib is null) return;

        // Пользовательские скрипты (функция №8, 0.3.9.98) выполняются и при
        // запуске из трея: pre-команда может ждать до 30 секунд, поэтому
        // фактический запуск уходит в асинхронное ядро.
        _ = LaunchInfobaseByIdCoreAsync(ib, isConfigurator);
    }

    /// <summary>Асинхронное ядро запуска из трея: pre → запуск → post.</summary>
    private async Task LaunchInfobaseByIdCoreAsync(Infobase ib, bool isConfigurator)
    {
        try
        {
            await RunPreLaunchScriptAsync(ib);

            bool ok;
            if (isConfigurator)
            {
                // Issue #120: активируем открытое окно Конфигуратора этой базы вместо
                // запуска нового экземпляра; при неудаче — обычный запуск.
                if (await Task.Run(() => TryActivateConfiguratorWindow(ib)))
                {
                    _logger.Info($"[tray] Активировано окно Конфигуратора базы «{ib.Name}» вместо запуска нового (issue #120)");
                    return;
                }
                ok = _launcher.Launch(ib, Services.OneCLaunchMode.Configurator);
            }
            else
                ok = LaunchEnterpriseWithSessionOverrides(ib);

            if (ok)
            {
                RunPostLaunchScript(ib);
                ib.LastLaunchDate = DateTime.Now;
                // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                _listFilter.Invalidate();
                ib.AddLaunchHistory(isConfigurator ? "Configurator" : "Enterprise", BuildLaunchDetails("tray", ib));
                InfobasesView.Refresh();
                Save();
                _logger.Info($"[tray] Запущена «{ib.Name}» ({(isConfigurator ? "Конфигуратор" : "Предприятие")})");
                NotifyAfterLaunch();
                // Внеплановый опрос процессов: точка «база запущена» появляется сразу.
                RefreshRunningFlags();
            }
            else
            {
                _logger.Warn($"[tray] Не удалось запустить «{ib.Name}»");
                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"[tray] Ошибка запуска «{ib.Name}»", ex);
            ShowLaunchFailed(ib);
        }
    }

    public void LaunchFavoriteByHotkey(int number)
    {
        if (number < 1 || number > 9 || number > _favoriteHotkeyIds.Count)
            return;
        var key = _favoriteHotkeyIds[number - 1];
        var ib = FindByFavoriteKey(key);
        if (ib is null)
            return;

        SelectedInfobase = ib;
        // Запуск напрямую через лаунчер — не зависит от CanExecute команд UI.
        // Пользовательские скрипты (функция №8) выполняются и здесь.
        _ = LaunchFavoriteByHotkeyCoreAsync(ib, number);
    }

    /// <summary>
    /// Асинхронное ядро запуска избранной базы по Alt+N: pre → запуск → post.
    /// <para>
    /// Issue #156: запуск идёт напрямую через лаунчер, без переопределений
    /// «Текущей сессии», — поэтому разовый override здесь не применяется и
    /// не расходуется (сброс не нужен). Переключатели «Текущей сессии» влияют
    /// на запуск из меню/контекстного меню/трея (см. <see cref="LaunchEnterpriseWithSessionOverrides"/>).
    /// </para>
    /// </summary>
    private async Task LaunchFavoriteByHotkeyCoreAsync(Infobase ib, int number)
    {
        try
        {
            await RunPreLaunchScriptAsync(ib);
            var ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise);
            if (ok)
            {
                RunPostLaunchScript(ib);
                ib.LastLaunchDate = DateTime.Now;
                // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                _listFilter.Invalidate();
                ScheduleSave();
                _logger.Info($"Запущена избранная база «{ib.Name}» по Alt+{number}");
                NotifyAfterLaunch();
            }
            else
            {
                _logger.Warn($"Не удалось запустить избранную базу «{ib.Name}» по Alt+{number}");
                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Ошибка запуска избранной базы «{ib.Name}» по Alt+{number}", ex);
            ShowLaunchFailed(ib);
        }
    }

    // ======================= Закладки (горячие клавиши 1–9) =======================

    /// <summary>
    /// Избранные базы в порядке слотов 1…9 (для меню трея и командной палитры):
    /// ключи слотов разворачиваются в экземпляры баз, пустые слоты пропускаются.
    /// </summary>
    public System.Collections.Generic.List<(Models.Infobase Base, int Slot)> GetFavoriteInfobasesOrdered()
    {
        var result = new System.Collections.Generic.List<(Models.Infobase, int)>();
        for (var i = 0; i < _favoriteHotkeyIds.Count; i++)
        {
            var ib = FindByFavoriteKey(_favoriteHotkeyIds[i]);
            if (ib is not null)
                result.Add((ib, i + 1));
        }
        return result;
    }

    /// <summary>
    /// Ставит/снимает закладку для выбранной базы (Ctrl+Shift+P, Ctrl+щелчок).
    /// Если у базы уже есть номер — снимает его, иначе назначает первый свободный слот.
    /// </summary>
    public void ToggleBookmarkForCurrent()
    {
        if (SelectedInfobase is { } ib)
            ToggleBookmark(ib);
    }

    /// <summary>Ставит/снимает закладку для указанной базы (Ctrl+щелчок по строке).</summary>
    public void ToggleBookmark(Infobase ib)
    {
        if (GetFavoriteHotkeyNumber(ib) >= 1)
            RemoveBookmark(ib);
        else
            AssignNextBookmarkSlot(ib);
    }

    /// <summary>
    /// Назначает базе явный номер закладки 1..9 (Ctrl+Shift+N). При конфликте
    /// занимающий слот ключ смещается; лимит — 9 слотов.
    /// </summary>
    public void AssignBookmarkSlot(Infobase? ib, int number)
    {
        if (ib is null)
            return;
        ib.IsFavorite = true;
        BookmarkSlotHelper.AssignSlot(_favoriteHotkeyIds, FavoriteKey(ib), number);
        SyncFavoriteHotkeys();
        ScheduleSaveSettings();
    }

    /// <summary>Назначает базе первый свободный слот закладки (Ctrl+Shift+P, Ctrl+щелчок).</summary>
    private void AssignNextBookmarkSlot(Infobase ib)
    {
        ib.IsFavorite = true;
        if (!BookmarkSlotHelper.AssignNextFreeSlot(_favoriteHotkeyIds, FavoriteKey(ib)))
        {
            _dialogs.ShowInfo(
                LocalizationManager.T("Main.BookmarksAllSlotsFull"),
                LocalizationManager.T("Main.Bookmarks"));
            return;
        }
        SyncFavoriteHotkeys();
        ScheduleSaveSettings();
    }

    /// <summary>Снимает закладку с базы: номер уходит, избранность («звезда») сохраняется.</summary>
    public void RemoveBookmark(Infobase? ib)
    {
        if (ib is null)
            return;
        BookmarkSlotHelper.RemoveFromSlot(_favoriteHotkeyIds, FavoriteKey(ib));
        SyncFavoriteHotkeys();
        ScheduleSaveSettings();
    }

    /// <summary>Очищает все закладки (Ctrl+Alt+X). Избранность баз сохраняется.</summary>
    public void ClearAllBookmarks()
    {
        BookmarkSlotHelper.ClearAllSlots(_favoriteHotkeyIds);
        SyncFavoriteHotkeys();
        ScheduleSaveSettings();
    }

    /// <summary>
    /// Переходит к базе по номеру закладки (Ctrl+N), раскрывая свёрнутую ветку группы,
    /// чтобы контейнер строки был сгенерирован до установки выделения.
    /// </summary>
    public void NavigateToBookmark(int number)
    {
        var key = BookmarkSlotHelper.FindKeyBySlot(_favoriteHotkeyIds, number);
        if (key is null)
            return;
        var ib = FindByFavoriteKey(key);
        if (ib is null)
            return;

        // Целевая навигация (issue #31): пока идёт серия пересборок команды, окно не
        // планирует промежуточное восстановление выделения — единственный reveal выполнит
        // запрос RevealFindInListRequested по окончании операции (см. OnFindInListRequested).
        IsRevealNavigationInProgress = true;
        try
        {
            // Раскрываем группы-предки цели и снимаем их ключи из набора свёрнутых
            // (тот же приём, что в ExecuteFindInList): без этого ApplyExpandedState внутри
            // RebuildGroupTree применил бы сохранённую свёрнутость, группа осталась бы
            // свёрнутой, контейнер базы не создался бы и переход не нашёл бы строку
            // (issue #31). Первый проход — по текущему дереву; в плоском режиме
            // (Избранное/Недавние/поиск/теги) цепочка здесь не находится — её снимает
            // второй проход ниже, уже по пересобранному дереву.
            ExpandPathTo(ib);

            // Пересобираем дерево, чтобы контейнер строки создался (issue #31).
            RebuildGroupTree();

            // Второй проход после пересборки: цепочка групп найдена, ключи свёрнутых
            // снимаются на новых узлах — иначе ApplyExpandedState снова свернул бы группу
            // и RevealAndSelectAfterRebuild не нашёл бы строку (параллель с ExecuteFindInList).
            ExpandPathTo(ib);

            // Цель ставим ПОСЛЕ пересборки: RebuildGroupTree сбрасывает выбранный элемент
            // дерева (обработчик SelectedItemChanged(null) очищает SelectedInfobase). Окно
            // по RevealFindInListRequested выделит целевую строку и прокрутит к ней.
            SelectedInfobase = ib;
            RevealFindInListRequested?.Invoke();
        }
        finally
        {
            IsRevealNavigationInProgress = false;
        }
    }

    /// <summary>
    /// Запускает базу по номеру закладки: Предприятие (Alt+N) или Конфигуратор (Ctrl+Alt+N).
    /// </summary>
    public void LaunchBookmark(int number, bool configurator)
    {
        if (number < 1 || number > _favoriteHotkeyIds.Count)
            return;
        var ib = FindByFavoriteKey(_favoriteHotkeyIds[number - 1]);
        if (ib is null)
            return;

        SelectedInfobase = ib;
        // Пользовательские скрипты (функция №8, 0.3.9.98) выполняются и здесь.
        _ = LaunchBookmarkCoreAsync(ib, number, configurator);
    }

    /// <summary>Асинхронное ядро запуска закладки: pre → запуск → post.</summary>
    private async Task LaunchBookmarkCoreAsync(Infobase ib, int number, bool configurator)
    {
        try
        {
            await RunPreLaunchScriptAsync(ib);
            var ok = _launcher.Launch(ib, configurator ? OneCLaunchMode.Configurator : OneCLaunchMode.Enterprise);
            if (ok)
            {
                RunPostLaunchScript(ib);
                ib.LastLaunchDate = DateTime.Now;
                // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                _listFilter.Invalidate();
                ScheduleSave();
                _logger.Info(configurator
                    ? $"Запущен Конфигуратор избранной базы «{ib.Name}» по Ctrl+Alt+{number}"
                    : $"Запущена избранная база «{ib.Name}» по Alt+{number}");
                NotifyAfterLaunch();
            }
            else
            {
                _logger.Warn($"Не удалось запустить избранную базу «{ib.Name}» (номер {number})");
                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Ошибка запуска закладки «{ib.Name}» (номер {number})", ex);
            ShowLaunchFailed(ib);
        }
    }

    /// <summary>Запускает Предприятие для всех баз с закладками (Alt+E).</summary>
    public void LaunchAllBookmarks()
    {
        _ = LaunchAllBookmarksCoreAsync();
    }

    /// <summary>Асинхронное ядро массового запуска: для каждой базы — pre → запуск → post.</summary>
    private async Task LaunchAllBookmarksCoreAsync()
    {
        try
        {
            foreach (var key in BookmarkSlotHelper.GetAllKeys(_favoriteHotkeyIds))
            {
                var ib = FindByFavoriteKey(key);
                if (ib is null)
                    continue;
                await RunPreLaunchScriptAsync(ib);
                var ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise);
                if (ok)
                {
                    RunPostLaunchScript(ib);
                    ib.LastLaunchDate = DateTime.Now;
                    // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                    _listFilter.Invalidate();
                    ScheduleSave();
                    _logger.Info($"Запущена избранная база «{ib.Name}» по Alt+E");
                }
                else
                {
                    _logger.Warn($"Не удалось запустить избранную базу «{ib.Name}» по Alt+E");
                    ShowLaunchFailed(ib);
                }
            }
            NotifyAfterLaunch();
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка массового запуска закладок (Alt+E)", ex);
        }
    }

    /// <summary>Занятые слоты с базами в порядке нумерации (для меню Ctrl+B).</summary>
    public IReadOnlyList<(int Number, Infobase Base)> GetBookmarks()
    {
        var result = new List<(int Number, Infobase Base)>();
        for (var i = 0; i < _favoriteHotkeyIds.Count && i < 9; i++)
        {
            var ib = FindByFavoriteKey(_favoriteHotkeyIds[i]);
            if (ib is not null)
                result.Add((i + 1, ib));
        }
        return result;
    }

    /// <summary>Возвращает номер горячей клавиши (1–9) для базы или 0, если не назначен.</summary>
    public int GetFavoriteHotkeyNumber(Infobase infobase)
    {
        var key = FavoriteKey(infobase);
        var idx = _favoriteHotkeyIds.IndexOf(key);
        return idx >= 0 ? idx + 1 : 0;
    }

    /// <summary>
    /// Устанавливает поле сортировки. Повторный клик по тому же полю меняет направление.
    /// </summary>
    public void SetSortField(string field)
    {
        if (string.Equals(_sortField, field, StringComparison.OrdinalIgnoreCase))
            _sortAscending = !_sortAscending;
        else
        {
            _sortField = field;
            _sortAscending = field != "LastLaunchDate"; // дату удобнее сначала по убыванию
        }
        ApplySortDescriptions();
        InfobasesView.Refresh();
        RebuildGroupTree();
        OnPropertyChanged(nameof(SortField));
        OnPropertyChanged(nameof(SortAscending));
        ScheduleSaveSettings();
    }

    private void ApplySortDescriptions()
    {
        InfobasesView.SortDescriptions.Clear();
        // Закреплённые всегда сверху.
        InfobasesView.SortDescriptions.Add(new SortDescription(nameof(Infobase.GroupSortOrder), ListSortDirection.Ascending));
        var dir = _sortAscending ? ListSortDirection.Ascending : ListSortDirection.Descending;
        switch (_sortField)
        {
            case "LastLaunchDate":
                InfobasesView.SortDescriptions.Add(new SortDescription(nameof(Infobase.LastLaunchDate), dir));
                InfobasesView.SortDescriptions.Add(new SortDescription(nameof(Infobase.Name), ListSortDirection.Ascending));
                break;
            case "SortOrder":
                InfobasesView.SortDescriptions.Add(new SortDescription(nameof(Infobase.SortOrder), dir));
                InfobasesView.SortDescriptions.Add(new SortDescription(nameof(Infobase.Name), ListSortDirection.Ascending));
                break;
            default:
                InfobasesView.SortDescriptions.Add(new SortDescription(nameof(Infobase.Name), dir));
                break;
        }
    }

    /// <summary>
    /// Сортирует базы согласно текущему полю (_sortField) и направлению.
    /// Закреплённые (GroupSortOrder) всегда идут первыми.
    /// </summary>
    private IEnumerable<Infobase> ApplyCurrentSort(IEnumerable<Infobase> source)
    {
        var query = source.OrderBy(i => i.GroupSortOrder);
        query = _sortField switch
        {
            "LastLaunchDate" when _sortAscending =>
                query.ThenBy(i => i.LastLaunchDate ?? DateTime.MinValue)
                     .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            "LastLaunchDate" =>
                query.ThenByDescending(i => i.LastLaunchDate ?? DateTime.MinValue)
                     .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            "SortOrder" when _sortAscending =>
                query.ThenBy(i => i.SortOrder)
                     .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            "SortOrder" =>
                query.ThenByDescending(i => i.SortOrder)
                     .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            _ when _sortAscending =>
                query.ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
            _ =>
                query.ThenByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
        };
        return query;
    }

    /// <summary>Стабильный ключ базы для слотов горячих клавиш.</summary>
    private static string FavoriteKey(Infobase ib) =>
        !string.IsNullOrEmpty(ib.Id) ? ib.Id : "name:" + ib.Name;

    /// <summary>
    /// Назначает слоты Alt+1…9 существующим избранным и обновляет номера на карточках.
    /// </summary>
    private void SyncFavoriteHotkeys()
    {
        try
        {
            if (Infobases is null)
                return;

            // Удаляем ключи, которых больше нет среди избранных: слот должен
            // соответствовать только текущим избранным базам, иначе вкладка,
            // счётчик и список горячих клавиш разъезжаются (issue #194).
            _favoriteHotkeyIds.RemoveAll(key =>
                !Infobases.Any(ib => ib.IsFavorite && FavoriteKey(ib) == key));

            // Добавляем избранные без слота (в порядке имени).
            foreach (var ib in Infobases.Where(i => i.IsFavorite).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
            {
                var key = FavoriteKey(ib);
                if (!_favoriteHotkeyIds.Contains(key) && _favoriteHotkeyIds.Count < 9)
                    _favoriteHotkeyIds.Add(key);
            }

            // Проставляем номера на объектах Infobase для UI.
            foreach (var ib in Infobases)
            {
                var key = FavoriteKey(ib);
                var idx = _favoriteHotkeyIds.IndexOf(key);
                ib.FavoriteHotkeyNumber = idx >= 0 ? idx + 1 : 0;
            }

            FavoriteHotkeysChanged?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // не роняем приложение из‑за избранного
        }
    }

    /// <summary>Публичный доступ к упорядоченному списку ключей избранного (для настроек).</summary>
    public IReadOnlyList<string> FavoriteHotkeyIds => _favoriteHotkeyIds;

    /// <summary>
    /// Возвращает базу по ключу слота избранного. Приватная база заблокированного
    /// профиля не возвращается: она не должна запускаться ни горячей клавишей,
    /// ни из трея, ни из палитры (0.3.9.85).
    /// </summary>
    public Infobase? FindByFavoriteKey(string key) =>
        Infobases.FirstOrDefault(ib => FavoriteKey(ib) == key && IsVisibleForPrivateFilter(ib));

    /// <summary>
    /// Заменяет порядок слотов горячих клавиш (из окна настроек).
    /// </summary>
    public void SetFavoriteHotkeyOrder(IEnumerable<string> orderedKeys)
    {
        _favoriteHotkeyIds.Clear();
        foreach (var key in orderedKeys.Where(k => !string.IsNullOrEmpty(k)).Take(9))
            _favoriteHotkeyIds.Add(key);
        SyncFavoriteHotkeys();
        ScheduleSaveSettings();
    }

    public bool CloseToTray
    {
        get => _closeToTray;
        set
        {
            if (SetProperty(ref _closeToTray, value))
                ScheduleSaveSettings();
        }
    }

    public bool ShowTrayIcon
    {
        get => _showTrayIcon;
        set
        {
            if (SetProperty(ref _showTrayIcon, value))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Системные уведомления ОС о завершении фоновых операций (функция №4).</summary>
    public bool ShowSystemNotifications
    {
        get => _showSystemNotifications;
        set
        {
            if (SetProperty(ref _showSystemNotifications, value))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Галочка «Уведомлять» о длительных операциях (issue #131). Переключается
    /// колокольчиком в подвале и в окне настроек; сохранение —
    /// отложенное, как у остальных настроек главного окна.
    /// </summary>
    public bool LongOperationNotificationsEnabled
    {
        get => _longOperationNotificationsEnabled;
        set
        {
            if (SetProperty(ref _longOperationNotificationsEnabled, value))
            {
                OnPropertyChanged(nameof(LongOperationAlarmTooltip));
                ScheduleSaveSettings();
            }
        }
    }

    /// <summary>
    /// Текст подсказки колокольчика (issue #131) — вычисляется в VM, а не в XAML.
    /// Содержимое <c>ToolTip</c> в WPF живёт в отдельном Popup-дереве со своей
    /// namescope: <c>ElementName</c>-триггер там не разрешался, поэтому подсказка
    /// всегда показывала «отключены». Смена языка пересчитывается общим
    /// <c>OnPropertyChanged(string.Empty)</c> в <see cref="HandleLanguageChanged"/>.
    /// </summary>
    public string LongOperationAlarmTooltip => _longOperationNotificationsEnabled
        ? LocalizationManager.T("LongOperation.Alarm.TooltipOn")
        : LocalizationManager.T("LongOperation.Alarm.TooltipOff");

    /// <summary>Канал уведомлений о длительных операциях (System/Telegram, issue #131).</summary>
    public string LongOperationNotificationsChannel => _longOperationChannel;

    /// <summary>Отдельная группа/подгруппа Telegram для длительных операций (issue #131).</summary>
    public string LongOperationTelegramTarget => _longOperationTelegramTarget;

    /// <summary>Значение порога «Длительность простоя» (issue #131).</summary>
    public int LongOperationThresholdValue => _longOperationThresholdValue;

    /// <summary>Единица измерения порога (Seconds/Minutes/Hours, issue #131).</summary>
    public string LongOperationThresholdUnit => _longOperationThresholdUnit;

    /// <summary>
    /// Применяет группу «Уведомления о длительных операциях» из окна настроек
    /// (issue #131): сохранение вместе с остальными настройками окна, применение —
    /// без перезапуска (монитор читает настройки на каждом опросе).
    /// </summary>
    public void ApplyLongOperationNotificationSettings(
        bool enabled, string? channel, string? telegramTarget, int thresholdValue, string? unit)
    {
        _longOperationNotificationsEnabled = enabled;
        _longOperationChannel = LongOperationNotificationChannels.Normalize(channel);
        _longOperationTelegramTarget = telegramTarget?.Trim() ?? "";
        _longOperationThresholdValue = thresholdValue > 0 ? thresholdValue : 30;
        _longOperationThresholdUnit = LongOperationThresholdUnits.Normalize(unit);

        OnPropertyChanged(nameof(LongOperationNotificationsEnabled));
        OnPropertyChanged(nameof(LongOperationAlarmTooltip));
        OnPropertyChanged(nameof(LongOperationNotificationsChannel));
        OnPropertyChanged(nameof(LongOperationTelegramTarget));
        OnPropertyChanged(nameof(LongOperationThresholdValue));
        OnPropertyChanged(nameof(LongOperationThresholdUnit));
        SaveSettings();
    }

    /// <summary>
    /// Догоняющее выполнение пропущенных заданий по расписанию при старте (функция №7):
    /// задания, чьё плановое время наступило, пока приложение было выключено, выполняются
    /// сразу при следующем запуске (один раз, только свежие пропуски — не старше 7 суток).
    /// </summary>
    public bool CatchUpMissedTasks
    {
        get => _catchUpMissedTasks;
        set
        {
            if (SetProperty(ref _catchUpMissedTasks, value))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96),
    /// ГБ. 0 — не предупреждать.
    /// </summary>
    public int MaintenanceFreeSpaceWarningGb
    {
        get => _maintenanceFreeSpaceWarningGb;
        set
        {
            var clamped = Math.Max(0, value);
            if (SetProperty(ref _maintenanceFreeSpaceWarningGb, clamped))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Общий тип СУБД по умолчанию (issue #106, v1.0.1.73): «PostgreSQL», «MsSql»
    /// или пусто — «не задан». Используется профилем резервных копий СУБД как fallback.
    /// </summary>
    public string DefaultDbmsKind
    {
        get => _defaultDbmsKind;
        set
        {
            var normalized = Services.DbmsDefaults.NormalizeSetting(value);
            if (SetProperty(ref _defaultDbmsKind, normalized))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Esc сворачивает окно в трей (если значок в трее включён).</summary>
    public bool EscapeToTray
    {
        get => _escapeToTray;
        set
        {
            if (SetProperty(ref _escapeToTray, value))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Глобальная настройка «что делать с окном после запуска базы/конфигуратора 1С»:
    /// "None" / "MinimizeToTray" / "Close".
    /// </summary>
    public string AfterLaunchAction
    {
        get => _afterLaunchAction;
        set
        {
            if (SetProperty(ref _afterLaunchAction, value))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Настраиваемый шаблон имени COM-коннектора 1С (issue #175).
    /// Пустая строка — стандартные ProgID V85/V83/V82/V81.COMConnector; иначе шаблон
    /// разворачивается по версии платформы каждой базы (плейсхолдеры %V12%/%V3%/%V4%)
    /// и пробуется первым в переборе. Действует сразу: новое значение передаётся коннектору
    /// здесь же (issue #175) — иначе настройка применялась бы только после перезапуска.
    /// </summary>
    public string ComConnectorNameTemplate
    {
        get => _comConnectorNameTemplate;
        set
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (!SetProperty(ref _comConnectorNameTemplate, normalized))
                return;

            // Коннектор кэширует шаблон; передаём новое значение сразу, чтобы оно
            // действовало без перезапуска и не зависело от того, когда настройки лягут
            // на диск — запись отложена, а фоновое COM-чтение может случиться раньше
            // (issue #175).
            OneCComConnector.ApplyTemplate(normalized);
            ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Таймаут определения свойств конфигурации через COM-коннектор (issue #174), миллисекунды.
    /// По умолчанию 30000 мс — первое COM-подключение к клиент-серверной базе (особенно
    /// localhost с холодным стартом сервера и обращением к лицензиям) часто превышает прежние
    /// 8000 мс. Чтение выполняется только по явной команде, поэтому длинный таймаут не мешает
    /// старту. Минимум 1000 мс.
    /// </summary>
    public int ComDetectTimeoutMs
    {
        get => _comDetectTimeoutMs;
        set
        {
            var v = Math.Max(1000, value);
            if (SetProperty(ref _comDetectTimeoutMs, v))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Быстрая TCP-проверка порта кластера перед COM-подключением при проверке
    /// доступности клиент-серверных баз (функция 12, этап 0.3.9.233). По умолчанию
    /// выключен; при включении закрытый порт даёт мгновенное «недоступно» без
    /// ожидания COM-таймаута, открытый порт — продолжает COM-проверку.
    /// </summary>
    public bool AvailabilityTcpPrecheckEnabled
    {
        get => _tcpPrecheckEnabled;
        set
        {
            if (SetProperty(ref _tcpPrecheckEnabled, value))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Диагностика резервного копирования средствами СУБД (issue #143, 1.0.1.125):
    /// включает подробный журнал <c>dbms-backup-debug.log</c> из окна
    /// «Настройки → Логирование». Эквивалент <c>CM_DEBUG_DBMS=1</c>; применяется
    /// сразу, сохраняется в <c>settings.json</c>.
    /// </summary>
    public bool DbmsBackupDiagnosticsEnabled
    {
        get => _dbmsBackupDiagnosticsEnabled;
        set
        {
            if (!SetProperty(ref _dbmsBackupDiagnosticsEnabled, value))
                return;
            DbmsBackupTrace.ApplySettings(value);
            ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Подробное логирование создания информационной базы (issue #197): включает журнал
    /// <c>create-infobase-debug.log</c> из окна «Настройки → Логирование». В журнал пишутся
    /// команда CREATEINFOBASE (пароль СУБД маскируется), код возврата, stdout/stderr и этап
    /// операции. Применяется сразу, сохраняется в <c>settings.json</c>.
    /// </summary>
    public bool CreateInfobaseVerboseLogging
    {
        get => _createInfobaseVerboseLogging;
        set
        {
            if (!SetProperty(ref _createInfobaseVerboseLogging, value))
                return;
            CreateInfobaseTrace.ApplySettings(value);
            ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Глубина истории запусков одной базы (issue #246): максимальное количество записей
    /// истории запусков, которое запоминается для информационной базы. Минимум 1.
    /// </summary>
    public int MaxLaunchHistoryPerBase
    {
        get => _maxLaunchHistoryPerBase;
        set
        {
            var v = Math.Max(1, value);
            if (SetProperty(ref _maxLaunchHistoryPerBase, v))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Запрос к главному окну выполнить действие после успешного запуска базы/конфигуратора
    /// (свернуть или увести в трей согласно глобальной настройке).
    /// </summary>
    public event Action<Models.AfterLaunchAction>? AfterLaunchRequested;

    /// <summary>Оповещает главное окно о необходимости выполнить действие «после запуска».</summary>
    public void NotifyAfterLaunch()
    {
        var action = Models.AfterLaunchActionHelper.Parse(_afterLaunchAction);
        if (action != Models.AfterLaunchAction.None)
            AfterLaunchRequested?.Invoke(action);
    }

    /// <summary>Каталоги шаблонов конфигураций, заданные пользователем (Windows/WPF).</summary>
    public System.Collections.Generic.IReadOnlyList<string> TemplateCatalogPaths => _templateCatalogPaths;

    /// <summary>Обновляет список каталогов шаблонов из настроек.</summary>
    public void SetTemplateCatalogPaths(System.Collections.Generic.IEnumerable<string> paths)
    {
        _templateCatalogPaths = paths?
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? new System.Collections.Generic.List<string>();
        Services.OneCTemplateService.SetUserTemplatePaths(_templateCatalogPaths);
        ScheduleSaveSettings();
    }

public string HotkeyEnterprise
    {
        get => _hotkeyEnterprise;
        set
        {
            if (SetProperty(ref _hotkeyEnterprise, NormalizeHotkey(value, "F3")))
            {
                ScheduleSaveSettings();
                // Производные хоткеи «Запуск с выбором параметров» (Ctrl+F3) и
                // «Запуск с аутентификацией» (Shift+F3) зависят от основного (issue #48).
                OnPropertyChanged(nameof(HotkeyEnterpriseWithParams));
                OnPropertyChanged(nameof(HotkeyEnterpriseWithAuth));
            }
        }
    }

    public string HotkeyConfigurator
    {
        get => _hotkeyConfigurator;
        set
        {
            if (SetProperty(ref _hotkeyConfigurator, NormalizeHotkey(value, "F4")))
            {
                ScheduleSaveSettings();
                // Производные хоткеи Конфигуратора (issue #48): Ctrl+F4 / Shift+F4.
                OnPropertyChanged(nameof(HotkeyConfiguratorWithParams));
                OnPropertyChanged(nameof(HotkeyConfiguratorWithAuth));
                // Issue #180: в подсказке кнопки «Конфигуратор» показывается хоткей.
                OnPropertyChanged(nameof(ConfiguratorLaunchToolTip));
            }
        }
    }

    /// <summary>«Запуск с выбором параметров» Предприятия: Ctrl + хоткей запуска (issue #48). Пусто — не добавлять.</summary>
    public string HotkeyEnterpriseWithParams =>
        Services.LaunchHotkeyDerivatives.TryDerive(HotkeyEnterprise, out _, out var withParams)
            ? withParams ?? string.Empty
            : string.Empty;

    /// <summary>«Запуск с аутентификацией» Предприятия: Shift + хоткей запуска (issue #48). Пусто — не добавлять.</summary>
    public string HotkeyEnterpriseWithAuth =>
        Services.LaunchHotkeyDerivatives.TryDerive(HotkeyEnterprise, out var withAuth, out _)
            ? withAuth ?? string.Empty
            : string.Empty;

    /// <summary>«Запуск с выбором параметров» Конфигуратора: Ctrl + хоткей запуска (issue #48). Пусто — не добавлять.</summary>
    public string HotkeyConfiguratorWithParams =>
        Services.LaunchHotkeyDerivatives.TryDerive(HotkeyConfigurator, out _, out var withParams)
            ? withParams ?? string.Empty
            : string.Empty;

    /// <summary>«Запуск с аутентификацией» Конфигуратора: Shift + хоткей запуска (issue #48). Пусто — не добавлять.</summary>
    public string HotkeyConfiguratorWithAuth =>
        Services.LaunchHotkeyDerivatives.TryDerive(HotkeyConfigurator, out var withAuth, out _)
            ? withAuth ?? string.Empty
            : string.Empty;

    public string HotkeyFavorite
    {
        get => _hotkeyFavorite;
        set
        {
            if (SetProperty(ref _hotkeyFavorite, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    public string HotkeyEdit
    {
        get => _hotkeyEdit;
        set
        {
            if (SetProperty(ref _hotkeyEdit, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    public string HotkeyDelete
    {
        get => _hotkeyDelete;
        set
        {
            if (SetProperty(ref _hotkeyDelete, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    public string HotkeyClearCache
    {
        get => _hotkeyClearCache;
        set
        {
            if (SetProperty(ref _hotkeyClearCache, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    public string HotkeyAdd
    {
        get => _hotkeyAdd;
        set
        {
            if (SetProperty(ref _hotkeyAdd, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    public string HotkeyPin
    {
        get => _hotkeyPin;
        set
        {
            if (SetProperty(ref _hotkeyPin, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша показа вкладки «Все базы». Пусто — не назначена.</summary>
    public string HotkeyShowAll
    {
        get => _hotkeyShowAll;
        set
        {
            if (SetProperty(ref _hotkeyShowAll, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша показа вкладки «Избранное». Пусто — не назначена.</summary>
    public string HotkeyShowFavorites
    {
        get => _hotkeyShowFavorites;
        set
        {
            if (SetProperty(ref _hotkeyShowFavorites, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша меню закладок (issue #356). По умолчанию Ctrl+B.</summary>
    public string HotkeyBookmarksMenu
    {
        get => _hotkeyBookmarksMenu;
        set
        {
            if (SetProperty(ref _hotkeyBookmarksMenu, NormalizeHotkey(value, "Ctrl+B")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша показа вкладки «Недавние». Пусто — не назначена.</summary>
    public string HotkeyShowRecent
    {
        get => _hotkeyShowRecent;
        set
        {
            if (SetProperty(ref _hotkeyShowRecent, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша отбора «Только запущенные» (issue #339). Пусто — не назначена.</summary>
    public string HotkeyShowRunning
    {
        get => _hotkeyShowRunning;
        set
        {
            if (SetProperty(ref _hotkeyShowRunning, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша очистки строки поиска. Пусто — не назначена.</summary>
    public string HotkeyClearSearch
    {
        get => _hotkeyClearSearch;
        set
        {
            if (SetProperty(ref _hotkeyClearSearch, NormalizeHotkey(value, "Ctrl+Shift+C")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша сброса фильтра по тегам. Пусто — не назначена.</summary>
    public string HotkeyClearTags
    {
        get => _hotkeyClearTags;
        set
        {
            if (SetProperty(ref _hotkeyClearTags, NormalizeHotkey(value, "Ctrl+Shift+T")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша «Найти в списке» — переход к базе в общем списке. По умолчанию Ctrl+T (issue #285).</summary>
    public string HotkeyFindInList
    {
        get => _hotkeyFindInList;
        set
        {
            if (SetProperty(ref _hotkeyFindInList, NormalizeHotkey(value, "Ctrl+T")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша «Командная палитра» — быстрый поиск баз и команд. По умолчанию Ctrl+K.</summary>
    public string HotkeyCommandPalette
    {
        get => _hotkeyCommandPalette;
        set
        {
            if (SetProperty(ref _hotkeyCommandPalette, NormalizeHotkey(value, "Ctrl+K")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Горячая клавиша «Собрать диагностику» (issue #99, v1.0.1.23). По умолчанию
    /// пусто — не назначена.
    /// </summary>
    public string HotkeyCollectDiagnostics
    {
        get => _hotkeyCollectDiagnostics;
        set
        {
            if (SetProperty(ref _hotkeyCollectDiagnostics, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>Горячая клавиша переключения подробностей правой панели информации. Пусто — не назначена (issue #172).</summary>
    public string HotkeyRightPanelDetails
    {
        get => _hotkeyRightPanelDetails;
        set
        {
            if (SetProperty(ref _hotkeyRightPanelDetails, NormalizeHotkey(value, "")))
                ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// true, пока выполняется целевая навигация «переход к строке» (issue #31): «Найти в
    /// списке» (Ctrl+T) или переход к закладке (Ctrl+цифра). Окно в обработчике TreeRebuilt
    /// видит флаг и не планирует промежуточное восстановление выделения во время серии
    /// пересборок команды: иначе несколько отложенных RevealAndSelectAfterRebuild «перехватили»
    /// бы первую копию базы в «Закреплённых» (она идёт первой в дереве) и вернули бы старую
    /// позицию прокрутки. Единственный reveal планирует запрос RevealFindInListRequested
    /// по окончании операции.
    /// </summary>
    public bool IsRevealNavigationInProgress { get; private set; }

    /// <summary>
    /// «Найти в списке» (issue #285): команда перешла во «Все базы» и выставила цель —
    /// окну нужно показать строку базы в видимой области, а не возвращать прежнюю позицию
    /// прокрутки (флаг читается в RevealAndSelectAfterRebuild; см. OnFindInListRequested).
    /// </summary>
    public event Action? RevealFindInListRequested;

    // ======================= Командная палитра (Ctrl+K) =======================

    private ICommand? _commandPaletteCommand;

    /// <summary>Команда открытия командной палитры (Ctrl+K).</summary>
    public ICommand CommandPaletteCommand =>
        _commandPaletteCommand ??= new RelayCommand(ExecuteShowCommandPalette);

    /// <summary>Открывает палитру и исполняет выбранный элемент.</summary>
    private void ExecuteShowCommandPalette()
    {
        try
        {
            var (bases, commands) = BuildPaletteSource();
            var (item, useConfigurator) = CommandPaletteWindow.ShowDialogFor(bases, commands);
            if (item is null)
                return;

            if (item.Kind == CommandPaletteItemKind.Base)
            {
                var ib = Infobases.FirstOrDefault(b => b.Id == item.Id);
                if (ib is null)
                    return;
                SelectedInfobase = ib;

                // Запуск напрямую через лаунчер — не зависит от CanExecute команд UI
                // (тот же подход, что у закладок Alt+N и меню трея). Пользовательские
                // скрипты (функция №8, 0.3.9.98) выполняются в асинхронном ядре.
                _ = LaunchFromPaletteCoreAsync(ib, useConfigurator);
                return;
            }

            ExecutePaletteCommand(item.Id);
        }
        catch (Exception ex)
        {
            // Палитра не должна ронять приложение (issue #312): любая ошибка
            // построения источника или открытия окна логируется и показывается.
            _logger.Error("[palette] Ошибка открытия командной палитры", ex);
            _dialogs.ShowError(
                string.Format(LocalizationManager.T("Palette.OpenError"), ex.Message),
                LocalizationManager.T("Palette.Title"));
        }
    }

    /// <summary>Асинхронное ядро запуска базы из командной палитры: pre → запуск → post.</summary>
    private async Task LaunchFromPaletteCoreAsync(Infobase ib, bool useConfigurator)
    {
        try
        {
            await RunPreLaunchScriptAsync(ib);
            // Issue #120: активируем открытое окно Конфигуратора этой базы вместо
            // запуска нового экземпляра; при неудаче — обычный запуск.
            if (useConfigurator && await Task.Run(() => TryActivateConfiguratorWindow(ib)))
            {
                _logger.Info($"[palette] Активировано окно Конфигуратора базы «{ib.Name}» вместо запуска нового (issue #120)");
                return;
            }
            var ok = useConfigurator
                ? _launcher.Launch(ib, Services.OneCLaunchMode.Configurator)
                : LaunchEnterpriseWithSessionOverrides(ib);
            if (ok)
            {
                RunPostLaunchScript(ib);
                ib.LastLaunchDate = DateTime.Now;
                // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                _listFilter.Invalidate();
                ib.AddLaunchHistory(useConfigurator ? "Configurator" : "Enterprise", BuildLaunchDetails("palette", ib));
                ScheduleSave();
                _logger.Info($"[palette] Запущена «{ib.Name}» ({(useConfigurator ? "Конфигуратор" : "Предприятие")})");
                NotifyAfterLaunch();
            }
            else
            {
                _logger.Warn($"[palette] Не удалось запустить «{ib.Name}»");
                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"[palette] Ошибка запуска «{ib.Name}»", ex);
            ShowLaunchFailed(ib);
        }
    }

    /// <summary>Источник элементов палитры: базы (избранные — выше) и команды интерфейса.</summary>
    private (System.Collections.Generic.List<CommandPaletteItem> Bases,
             System.Collections.Generic.List<CommandPaletteItem> Commands) BuildPaletteSource()
    {
        // Приватные базы заблокированного профиля в палитру не попадают (0.3.9.85).
        var bases = Infobases
            .Where(IsVisibleForPrivateFilter)
            .OrderByDescending(b => b.FavoriteHotkeyNumber > 0)
            .ThenBy(b => b.FavoriteHotkeyNumber > 0 ? b.FavoriteHotkeyNumber : int.MaxValue)
            .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .Select(b => new CommandPaletteItem
            {
                Kind = CommandPaletteItemKind.Base,
                Id = b.Id,
                Title = b.Name,
                Subtitle = string.Join(" · ",
                    new[] { b.GroupDisplay, b.ConnectionTypeDisplay, b.ServerDatabaseDisplay }
                        .Where(s => !string.IsNullOrWhiteSpace(s) && s != "—")),
                // Заметка базы (п.8, 1.0.0.90): текст карточки участвует в поиске палитры.
                SearchText = NoteSearchText(b)
            })
            .ToList();

        // Команды палитры: идентификатор → локализованное название → команда VM.
        // Исполняются без параметров — как из меню/хоткеев.
        // Сама «Командная палитра» в список команд НЕ включается — иначе выбор её
        // из палитры открывал бы палитру заново (рекурсия, issue #312).
        var commands = new (string Id, string TitleKey, ICommand Command)[]
        {
            ("palette.settings", "Main.Settings", OpenSettingsCommand),
            ("palette.sync", "Main.SyncWithIbases", SynchronizeWithIbasesCommand),
            ("palette.add", "Main.AddBase", AddInfobaseCommand),
            ("palette.availability", "Main.CheckAvailabilityLabel", CheckAvailabilityCommand),
            ("palette.tab-all", "Main.AllBases", ShowAllCommand),
            ("palette.tab-favorites", "Main.Favorites", ShowFavoritesCommand),
            ("palette.tab-recent", "Main.Recent", ShowRecentCommand),
            ("palette.tab-running", "Main.Running", ShowRunningCommand),
            ("palette.clear-search", "Main.ClearSearch", ClearSearchCommand),
            ("palette.clear-tags", "Main.ClearTagFilters", ClearTagFiltersCommand),
            ("palette.backup-scenarios", "Backup.ScenariosTitle", ShowBackupScenariosCommand),
            ("palette.exports", "Restore.Title", ShowExportsListCommand),
            ("palette.actual-releases", "Updates.ActualReleasesTitle", ShowActualReleasesCommand),
            // Массовая загрузка cf через Конфигуратор (issue #106).
            ("palette.mass-load-cf", "Main.BatchLoadCfCfg", MassLoadCfCommand),
        }
        .Select(c => new CommandPaletteItem
        {
            Kind = CommandPaletteItemKind.Command,
            Id = c.Id,
            Title = LocalizationManager.T(c.TitleKey)
        })
        .ToList();

        return (bases, commands);
    }

    /// <summary>Исполняет команду палитры по идентификатору.</summary>
    private void ExecutePaletteCommand(string id)
    {
        ICommand? command = id switch
        {
            "palette.settings" => OpenSettingsCommand,
            "palette.sync" => SynchronizeWithIbasesCommand,
            "palette.add" => AddInfobaseCommand,
            "palette.availability" => CheckAvailabilityCommand,
            "palette.tab-all" => ShowAllCommand,
            "palette.tab-favorites" => ShowFavoritesCommand,
            "palette.tab-recent" => ShowRecentCommand,
            "palette.tab-running" => ShowRunningCommand,
            "palette.clear-search" => ClearSearchCommand,
            "palette.clear-tags" => ClearTagFiltersCommand,
            "palette.backup-scenarios" => ShowBackupScenariosCommand,
            "palette.exports" => ShowExportsListCommand,
            "palette.actual-releases" => ShowActualReleasesCommand,
            "palette.mass-load-cf" => MassLoadCfCommand,
            _ => null
        };

        if (command is { } cmd && cmd.CanExecute(null))
            cmd.Execute(null);
    }

    // ====================== Заметки базы (п.8, 1.0.0.90) ======================

    private ICommand? _showBaseNotesCommand;

    /// <summary>
    /// Команда «Заметки базы»: markdown-карточка (для кого база, контакты, особенности
    /// обновления) и зашифрованные секреты внешних сервисов (п.8, 1.0.0.90).
    /// </summary>
    public ICommand ShowBaseNotesCommand =>
        _showBaseNotesCommand ??= new RelayCommand(
            _ => ShowBaseNotes(),
            _ => SelectedInfobase != null);

    /// <summary>Открывает окно «Заметки базы» для выбранной базы (WPF).</summary>
    private void ShowBaseNotes()
    {
        var ib = SelectedInfobase;
        if (ib is null)
            return;
        try
        {
            var win = new BaseNotesWindow(ib) { Owner = WindowOwnerResolver.ActiveOrMain() };
            win.ShowDialog();
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка открытия окна «Заметки базы»", ex);
            _dialogs.ShowError(
                string.Format(LocalizationManager.T("Notes.OpenError"), ex.Message),
                LocalizationManager.T("Notes.Title"));
        }
    }

    // ====================== Дублирование ИБ (файловой и серверной) ======================

    private ICommand? _cloneInfobaseCommand;

    /// <summary>
    /// Команда «Дублировать базу»: файловая ИБ — копия каталога (0.3.9.83);
    /// клиент-серверная ИБ — клон на сервере через DumpIB/DumpCfg → CREATEINFOBASE
    /// → RestoreIB (0.3.9.100, функция №10). Для запущенной базы запрещено.
    /// </summary>
    public ICommand CloneInfobaseCommand =>
        _cloneInfobaseCommand ??= new RelayCommand(
            _ => ExecuteCloneInfobase(),
            _ => SelectedInfobase?.Connection?.Type is ConnectionType.File or ConnectionType.ClientServer);

    /// <summary>Клонирует выбранную базу: файловая — копия каталога, серверная — клон на сервере.</summary>
    private async void ExecuteCloneInfobase()
    {
        // v100120: async void — исключение не должно уходить в глобальный обработчик
        // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
        try
        {
            await ExecuteCloneInfobaseCoreAsync();
        }
        catch (Exception ex)
        {
            try { _logger.Error("Ошибка клонирования базы", ex); } catch { /* лог не роняет команду */ }
        }
    }

    /// <summary>Тело клонирования (см. <see cref="ExecuteCloneInfobase"/>).</summary>
    private async System.Threading.Tasks.Task ExecuteCloneInfobaseCoreAsync()
    {
        var source = SelectedInfobase;
        if (source?.Connection is null)
            return;

        if (source.Connection.Type == ConnectionType.ClientServer)
        {
            await ExecuteCloneServerInfobaseAsync(source);
            return;
        }

        if (source.Connection.Type != ConnectionType.File)
            return;

        var sourceDir = source.Connection.FilePath ?? "";
        if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir))
        {
            _dialogs.ShowWarning(string.Format(LocalizationManager.T("Clone.SourceMissing"), source.Name), LocalizationManager.T("Clone.Title"));
            return;
        }

        if (source.IsRunning)
        {
            _dialogs.ShowWarning(string.Format(LocalizationManager.T("Clone.SourceRunning"), source.Name), LocalizationManager.T("Clone.Title"));
            RefreshRunningFlags();
            return;
        }

        // Имя клона запрашивается отдельным окном (по образцу переименования схем).
        var proposed = InfobaseCloneHelper.ProposeCloneName(source.Name);
        var nameWindow = new NameInputWindow(
            LocalizationManager.T("Clone.NameTitle"),
            LocalizationManager.T("Clone.NamePrompt"),
            LocalizationManager.T("Common.Ok"),
            proposed)
        { Owner = Application.Current.MainWindow };
        if (nameWindow.ShowDialog() != true)
            return;
        var newName = nameWindow.Result?.Trim();
        if (string.IsNullOrWhiteSpace(newName))
            return;

        var targetDir = InfobaseCloneHelper.BuildTargetDirectory(sourceDir, newName);
        if (string.IsNullOrEmpty(targetDir))
        {
            _dialogs.ShowWarning(LocalizationManager.T("Clone.SourceMissing"), LocalizationManager.T("Clone.Title"));
            return;
        }

        var sizeBytes = InfobaseCloneHelper.GetDirectorySize(sourceDir);
        var sizeText = sizeBytes >= 0 ? Infobase.FormatSize(sizeBytes) : "?";
        if (!_dialogs.Confirm(
                string.Format(LocalizationManager.T("Clone.Confirm"), source.Name, newName, sizeText, targetDir),
                LocalizationManager.T("Clone.Title")))
            return;

        var copied = await Task.Run(() => InfobaseCloneHelper.CopyDirectory(sourceDir, targetDir));
        if (!copied)
        {
            _dialogs.ShowError(LocalizationManager.T("Clone.Failed"), LocalizationManager.T("Clone.Title"));
            return;
        }

        // Полная копия записи (авторизации, параметры запуска, теги), затем замена
        // идентичности: новый Id/имя/каталог, чистые флаги и история запусков.
        var clone = JsonSerializer.Deserialize<Infobase>(JsonSerializer.Serialize(source))!;
        clone.Id = Guid.NewGuid().ToString("N");
        clone.Name = newName;
        clone.Connection.FilePath = targetDir;
        clone.IsFavorite = false;
        clone.IsPinned = false;
        clone.IsSelected = false;
        clone.FavoriteHotkeyNumber = 0;
        clone.LastLaunchDate = null;
        clone.LaunchHistory = new List<LaunchHistoryEntry>();
        clone.FileSizeBytes = null;
        clone.FileLastWriteTimeUtc = null;

        var index = Infobases.IndexOf(source);
        if (index >= 0)
            Infobases.Insert(index + 1, clone);
        else
            Infobases.Add(clone);
        Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseAdd, clone.Name, true);

        Save();
        RebuildGroupTree();
        SelectedInfobase = clone;
        RefreshRunningFlags();
        _logger.Info($"[clone] «{source.Name}» → «{newName}» ({targetDir})");
        _dialogs.ShowInfo(string.Format(LocalizationManager.T("Clone.Done"), newName, targetDir), LocalizationManager.T("Clone.Title"));
        await OfferDisableScheduledJobsAsync(clone);
    }

    /// <summary>
    /// Клонирует клиент-серверную базу (0.3.9.100, функция №10): диалог параметров
    /// (имя, сервер/Ref, СУБД, режим) → окно прогресса → <see cref="ServerCloneService"/>
    /// → новая запись списка рядом с источником + экспорт в ibases.v8i.
    /// </summary>
    private async Task ExecuteCloneServerInfobaseAsync(Infobase source)
    {
        // Запрет для запущенной базы (как у файлового клона).
        if (source.IsRunning)
        {
            _dialogs.ShowWarning(
                string.Format(LocalizationManager.T("Clone.SourceRunning"), source.Name),
                LocalizationManager.T("Clone.Title"));
            RefreshRunningFlags();
            return;
        }

        // Локально известные Ref на том же сервере — для уникализации имени базы клона.
        var existingRefNames = Infobases
            .Where(ib => ib.Connection?.Type == ConnectionType.ClientServer &&
                         string.Equals(ib.Connection.Server, source.Connection.Server, StringComparison.OrdinalIgnoreCase))
            .Select(ib => ib.Connection.DatabaseName)
            .ToList();

        var dialog = new CloneServerInfobaseWindow(source, Groups, existingRefNames)
        {
            Owner = Application.Current.MainWindow
        };
        if (dialog.ShowDialog() != true || dialog.Request is null || dialog.ResultConnection is null)
            return;

        var request = dialog.Request;
        var clone = JsonSerializer.Deserialize<Infobase>(JsonSerializer.Serialize(source))!;
        clone.Id = Guid.NewGuid().ToString("N");
        clone.Name = request.CloneName;
        clone.Group = request.GroupPath;
        clone.Connection = dialog.ResultConnection;
        // Авторизации записи наследуются от источника (удобство запуска; пользователи
        // 1С в самой ИБ после RestoreIB пусты — стандартное поведение платформы).
        clone.Connection.User = source.Connection.User;
        clone.Connection.Password = source.Connection.Password;
        clone.Connection.AuthenticationMode = source.Connection.AuthenticationMode;
        clone.IsFavorite = false;
        clone.IsPinned = false;
        clone.IsSelected = false;
        clone.FavoriteHotkeyNumber = 0;
        clone.LastLaunchDate = null;
        clone.LaunchHistory = new List<LaunchHistoryEntry>();
        clone.FileSizeBytes = null;
        clone.FileLastWriteTimeUtc = null;

        var index = Infobases.IndexOf(source);
        if (index >= 0)
            Infobases.Insert(index + 1, clone);
        else
            Infobases.Add(clone);
        Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseAdd, clone.Name, true);

        Save();
        RebuildGroupTree();
        ExportToIbasesAfterLocalChange();
        SelectedInfobase = clone;
        RefreshRunningFlags();
        _logger.Info($"[clone] серверная ИБ «{source.Name}» → «{request.CloneName}» ({request.Server}\\{request.DatabaseName})");
        _dialogs.ShowInfo(
            string.Format(
                LocalizationManager.T("CloneServer.DoneFormat"),
                request.CloneName, request.Server, request.DatabaseName),
            LocalizationManager.T("CloneServer.Title"));
        await OfferDisableScheduledJobsAsync(clone);
    }

    // ====================== Тестовая копия (п.10, 1.0.0.92) ======================

    private ICommand? _testDeployCommand;

    /// <summary>
    /// Команда «Развернуть тестовую копию» (п.10, 1.0.0.92): мастер параметров тестовой базы
    /// → <see cref="TestDeployService"/> (выгрузка .dt → создание/обновление → загрузка →
    /// регламенты → признаки отличия → группа «Тест») → новая/обновлённая запись списка.
    /// </summary>
    public ICommand TestDeployCommand =>
        _testDeployCommand ??= new RelayCommand(
            async _ => await ExecuteShowTestDeployAsync(SelectedInfobase),
            _ => SelectedInfobase?.Connection?.Type is ConnectionType.File or ConnectionType.ClientServer);

    private Task ExecuteShowTestDeployAsync(Infobase source)
    {
        // Функция редакции ПРО (docs/pro/PRO-EDITION.md): без лицензии — окно «Лицензия».
        if (!Workspace1C.Services.Licensing.ProGate.Ensure(Workspace1C.Services.Licensing.ProFeature.TestDeploy))
            return System.Threading.Tasks.Task.CompletedTask;
        if (source?.Connection is null)
            return Task.CompletedTask;

        // Issue #79: окно развёртывания показывается НЕМОДАЛЬНО (по аналогии с
        // «Серверы 1С») — пока копия создаётся, можно открыть базу и работать.
        // Одно окно на базу-источник: повторный вызов активирует существующее.
        var existingWindow = Application.Current.Windows.OfType<TestDeployWindow>()
            .FirstOrDefault(w => ReferenceEquals(w.Source, source));
        if (existingWindow is not null)
        {
            existingWindow.Activate();
            return Task.CompletedTask;
        }

        var window = new TestDeployWindow(source, Infobases.ToList(), Groups.ToList())
        {
            Owner = Application.Current.MainWindow
        };
        window.DeployCompleted += ApplyTestDeployResult;
        window.Show();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Применяет результат успешного развёртывания из немодального окна (issue #79):
    /// добавляет/обновляет тестовую базу в списке, группу «Тест», сохраняет и
    /// показывает итоговое сообщение. Пост-обработка идентична прежней модальной.
    /// </summary>
    private void ApplyTestDeployResult(TestDeployWindow window)
    {
        var source = window.Source;
        var result = window.DeployResult;
        if (result is null)
            return;
        var target = result.Target;
        if (target is null)
            return;

        try
        {
            if (result.TargetCreated)
            {
                // Убираем запись-тёзку (переименованную тестовую копию) и добавляем новую.
                foreach (var twin in Infobases
                             .Where(b => b is not null && TestDeployPlanner.MatchesTargetName(
                                 target.Name, b.Name, allowPrefixed: true))
                             .ToList())
                    Infobases.Remove(twin);

                var index = Infobases.IndexOf(source);
                if (index >= 0)
                    Infobases.Insert(index + 1, target);
                else
                    Infobases.Add(target);
            }
            else if (result.TargetUpdated)
            {
                var index = Infobases.IndexOf(target);
                if (index >= 0)
                    Infobases[index] = target;
                else
                    Infobases.Add(target);
            }

            if (window.CreatedGroup is not null &&
                !Groups.Any(g => string.Equals(g.Name, window.CreatedGroup.Name, StringComparison.OrdinalIgnoreCase)))
            {
                Groups.Add(window.CreatedGroup);
            }

            Save();
            SaveGroups();
            RebuildGroupTree();
            ExportToIbasesAfterLocalChange();
            SelectedInfobase = target;
            RefreshRunningFlags();
            _logger.Info($"[testdeploy] «{source.Name}» → «{target.Name}» ({(result.TargetCreated ? "создана" : "обновлена")})");

            // Issue #79 (комментарий 7OH 2026-11-05): DoneCreated/DoneUpdated содержат {0} —
            // имя тестовой базы; раньше показывалось без string.Format («не подставило имя
            // в сообщение»). Единая точка форматирования — TestDeployService.DoneMessage.
            var doneMessage = TestDeployService.DoneMessage(result);
            if (result.Warnings.Count > 0)
            {
                _dialogs.ShowWarning(
                    doneMessage + "\n\n" + string.Join("\n", result.Warnings),
                    LocalizationManager.T("TestDeploy.Title"));
            }
            else
            {
                _dialogs.ShowInfo(doneMessage, LocalizationManager.T("TestDeploy.Title"));
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка применения результата развёртывания тестовой копии", ex);
            _dialogs.ShowError(ex.Message, LocalizationManager.T("TestDeploy.Title"));
        }
    }

    /// <summary>
    /// «Найти в списке» (issue #285): переходит к базе в общем списке «Все базы».
    /// Сбрасывает фильтры (вкладка/поиск/теги), принудительно раскрывает цепочку групп
    /// от корня до группы базы и выделяет базу. UI после пересборки дерева сам прокрутит
    /// список к строке (RevealAndSelectAfterRebuild).
    /// </summary>
    private void ExecuteFindInList(object? parameter)
    {
        var ib = parameter as Infobase ?? SelectedInfobase;
        if (ib is null)
            return;

        // Целевая навигация (issue #31): окно не планирует промежуточное восстановление
        // выделения, пока идёт серия пересборок (смена вкладки + сброс поиска/тегов +
        // повторная пересборка) — единственный reveal выполнит запрос в конце операции.
        IsRevealNavigationInProgress = true;
        try
        {
            // Переход на вкладку «Все базы» и сброс фильтров, скрывающих базу из списка.
            IsListModeAll = true;
            if (!string.IsNullOrWhiteSpace(SearchText))
                ClearSearch(null);
            if (_activeTagFilters.Count > 0)
                ClearTagFilters(null);

            // Раскрываем группы-предки цели (в т.ч. свёрнутые пользователем), чтобы база
            // гарантированно оказалась видимой в общем списке. В режимах «Избранное»/
            // «Закреплённые» дерево плоское (одна корневая папка без реальных групп,
            // см. RebuildGroupTree), поэтому здесь цепочка групп по пути может не найтись —
            // ключи свёрнутых групп снимает повторный ExpandPathTo ниже, уже по настоящему дереву.
            ExpandPathTo(ib);

            // RebuildGroupTree пересоздаёт узлы и сбрасывает выделение дерева (обработчик
            // SelectedItemChanged(null) очищает SelectedInfobase), поэтому цель ставим ПОСЛЕ
            // пересборки: RevealAndSelectAfterRebuild читает её отложенно и выделит/прокрутит
            // строку (тот же приём, что в EditInfobase).
            RebuildGroupTree();

            // Повторный проход после пересборки: теперь дерево настоящее («Все базы»), цепочка
            // групп находится и ключи свёрнутых групп снимаются. Иначе ApplyExpandedState внутри
            // RebuildGroupTree применил бы сохранённую свёрнутость, группа осталась бы свёрнутой,
            // контейнер базы не создался бы и RevealAndSelectAfterRebuild не нашёл бы строку
            // (issue #285).
            ExpandPathTo(ib);

            SelectedInfobase = ib;
            RevealFindInListRequested?.Invoke();
        }
        finally
        {
            IsRevealNavigationInProgress = false;
        }
    }

    /// <summary>
    /// Раскрывает цепочку групп от корня к листу и снимает их ключи из набора свёрнутых.
    /// Чистая логика команд «Найти в списке» и переходов по закладкам (issue #285): узлы
    /// дерева пересоздаются при пересборке по набору свёрнутых групп, поэтому ключи
    /// предков нужно снять — иначе группа останется свёрнутой, а база — скрытой.
    /// </summary>
    internal static void ExpandChainToRoot(
        IEnumerable<GroupNodeViewModel> chain, ISet<string> collapsedGroups)
    {
        foreach (var n in chain)
        {
            n.SetExpandedSilent(true);
            n.NotifyIsExpanded();
            if (!string.IsNullOrEmpty(n.NodeKey))
                collapsedGroups.Remove(n.NodeKey);
        }
    }

    /// <summary>Раскрывает цепочку групп от корня до родителя базы (принудительно, с сохранением состояния коллапса).</summary>
    private void ExpandPathTo(Infobase infobase)
    {
        if (string.IsNullOrWhiteSpace(infobase.Group))
            return;
        var leaf = FindGroupNodeByPath(infobase.Group);
        if (leaf is null)
            return;

        var chain = new List<GroupNodeViewModel>();
        for (var n = leaf; n is not null; n = n.Parent)
            chain.Add(n);
        chain.Reverse();

        // Раскрываем узлы и снимаем ключи свёрнутых групп (общая логика, покрытая тестами).
        ExpandChainToRoot(chain, _collapsedGroups);

        // Снятие ключей меняет сохранённое состояние развёрнутости: помечаем список
        // «грязным» и сохраняем настройки отложенно (как в «Развернуть всё»).
        MarkListStateDirty();
        ScheduleSaveSettings();
    }

    private static string NormalizeHotkey(string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    public string SortField => _sortField;
    public bool SortAscending => _sortAscending;

    private void TogglePin(object? parameter)
    {
        if (SelectedInfobase is null)
            return;
        ApplyPinToggle(SelectedInfobase);
    }

    private void TogglePinFor(object? parameter)
    {
        if (parameter is not Infobase infobase)
            return;
        ApplyPinToggle(infobase);
    }

    /// <summary>
    /// Переключает закрепление: обновляет блок «Закреплённые» точечно, без полной
    /// перестройки дерева групп. Сохранение на диск — отложенное (не блокирует UI).
    /// </summary>
    private void ApplyPinToggle(Infobase infobase)
    {
        infobase.IsPinned = !infobase.IsPinned;
        // Закрепление меняет GroupSortOrder и порядок строк в плоских списках
        // «Избранное»/«Недавние»: их кэши сбрасываем, чтобы при переключении вкладки
        // список построился заново. Текущее дерево при этом не пересобирается (issue #173).
        _listFilter.Invalidate();
        UpdatePinnedSection(infobase);
        ScheduleSave();
    }

    /// <summary>
    /// Добавляет или убирает базу в узле «Закреплённые» без RebuildGroupTree.
    /// <para>
    /// Узел правится в кэше дерева «Все» (<c>_groupedTreeCache</c>) ВСЕГДА, независимо
    /// от активной вкладки (issue #173). Раньше при активном фильтре («Недавние»,
    /// «Избранное», поиск, тег) метод выходил сразу, кэш «Все» оставался прежним, и
    /// после возврата на «Все базы» закреплённая база не появлялась в «Закреплённых»
    /// до перезапуска (кэш переиспользовался без пересборки).
    /// </para>
    /// <para>
    /// Видимость узлов применяет <see cref="ApplyStableRoots"/>: в плоском режиме узел
    /// «Закреплённые» скрыт, а при возврате к группам станет видимым сразу.
    /// </para>
    /// </summary>
    private void UpdatePinnedSection(Infobase infobase)
    {
        // Стабильный набор корней (issue #21, Этап F): узел «Закреплённые» правится в
        // кэше «Все» (_groupedTreeCache), а в GroupNodes он попадает через SyncStableRoots
        // (иначе поштучная синхронизация удалила бы узел, добавленный мимо кэша).
        // Невалидный кэш не трогаем: ближайшая пересборка построит дерево по данным,
        // где IsPinned уже переключён.
        if (!_groupedTreeCacheValid || _groupedTreeCache is not { } cache)
            return;

        // Сначала возвращаем строку на место в её группе (закреплённые идут первыми),
        // затем точечно правим узел «Закреплённые» — общий код с Avalonia (issue #173).
        PinnedSectionSync.SortOwningNode(cache, infobase, ApplyCurrentSort, _showEmptyGroups);
        PinnedSectionSync.Apply(
            cache,
            infobase,
            CreatePinnedNode,
            _showEmptyGroups,
            ApplyCurrentSort);

        // В плоском режиме (фильтр/поиск/без группировки) правится только скрытый узел:
        // он станет видимым при возврате к группам без пересборки.
        ApplyStableRoots(flatMode: !_groupByGroup || IsFilterModeActive());
    }

    /// <summary>Создаёт узел «Закреплённые» с сохранённым оформлением (WPF).</summary>
    private GroupNodeViewModel CreatePinnedNode() => new(
        null,
        marker: GroupNodeViewModel.PinnedMarker,
        defaultColor: _pinnedColor,
        defaultIconColor: _pinnedIconColor,
        defaultIcon: _pinnedIcon) { IsExpanded = true };

    /// <summary>
    /// Откладывает сохранение списка баз (debounce), чтобы серия быстрых кликов
    /// по звёздочке/закреплению не писала JSON на каждый клик и не блокировала UI.
    /// </summary>
}
#endif
