using System;

namespace Workspace1C.Services;

/// <summary>
/// Итог одной попытки восстановления последней активной строки списка баз (issue #182).
/// </summary>
/// <param name="Attempt">Номер попытки (с нуля).</param>
/// <param name="Target">Описание цели (id базы / путь группы) для журнала.</param>
/// <param name="AlreadySelected">Строка уже была выделена на входе попытки.</param>
/// <param name="ScrolledToHome">Выполнена прокрутка к домашней группе (материализация).</param>
/// <param name="ScrolledToTarget">Выполнена прокрутка к самой строке цели.</param>
/// <param name="SelectionApplied">Удалось установить <c>IsSelected</c> на контейнере.</param>
/// <param name="Confirmed">Выделение подтверждено после установки.</param>
public readonly record struct SelectionRestoreAttempt(
    int Attempt,
    string Target,
    bool AlreadySelected,
    bool ScrolledToHome,
    bool ScrolledToTarget,
    bool SelectionApplied,
    bool Confirmed)
{
    /// <summary>Попытка завершилась успешно: строка выделена и это подтверждено.</summary>
    public bool Succeeded => Confirmed;

    /// <summary>Короткое описание попытки для журнала.</summary>
    public string Describe() =>
        $"attempt={Attempt}, target={Target}, alreadySelected={AlreadySelected}, " +
        $"scrolledHome={ScrolledToHome}, scrolledTarget={ScrolledToTarget}, " +
        $"selectApplied={SelectionApplied}, confirmed={Confirmed}";
}

/// <summary>
/// Итог одной попытки ВОЗВРАТА ПОДСВЕТКИ при раскрытии/сворачивании группы (issue #182).
/// В отличие от <see cref="SelectionRestoreAttempt"/> здесь НЕТ прокрутки: раскрытие группы
/// не должно менять позицию списка — восстанавливается только выделение уже выбранной
/// строки, когда виртуализация пересоздала её контейнер.
/// </summary>
/// <param name="Attempt">Номер попытки (с нуля).</param>
/// <param name="Target">Описание цели (id базы / путь группы) для журнала.</param>
/// <param name="AlreadySelected">Строка уже была выделена на входе попытки.</param>
/// <param name="ContainerRealized">Контейнер строки реализован (строка в видимой области).</param>
/// <param name="SelectionApplied">Удалось установить <c>IsSelected</c> на контейнере.</param>
/// <param name="Confirmed">Выделение подтверждено после установки.</param>
public readonly record struct SelectionReapplyAttempt(
    int Attempt,
    string Target,
    bool AlreadySelected,
    bool ContainerRealized,
    bool SelectionApplied,
    bool Confirmed)
{
    /// <summary>Подсветка восстановлена и подтверждена.</summary>
    public bool Succeeded => Confirmed;

    /// <summary>Короткое описание попытки для журнала.</summary>
    public string Describe() =>
        $"attempt={Attempt}, target={Target}, alreadySelected={AlreadySelected}, " +
        $"realized={ContainerRealized}, selectApplied={SelectionApplied}, confirmed={Confirmed}";
}

/// <summary>
/// Платформенно-независимая последовательность восстановления последней активной
/// строки (issue #182) и политика сохранения выбора при перестроении дерева.
/// <para>
/// Симптом issue #182 после 1.0.1.132: строка восстанавливалась только в пределах
/// видимой области — «до определённой позиции, номер зависит от размера окна».
/// Причина: и WPF, и Avalonia искали УЖЕ материализованный контейнер
/// (<c>FindTargetContainer</c>/<c>ContainerForItem</c>), а при виртуализации строки
/// ниже вьюпорта контейнера нет. Прокрутка к цели в режиме восстановления не
/// выполнялась вовсе.
/// </para>
/// <para>
/// Здесь зафиксирован правильный порядок: подтвердить текущее выделение → прокрутить
/// к домашней группе (материализовать ветку) → прокрутить к самой строке → установить
/// <c>IsSelected</c> → проверить, что строка действительно выделена. UI-часть передаёт
/// операции делегатами, поэтому порядок и ограничение попыток покрываются юнит-тестами
/// без окон и диспетчера (конвенция проекта: оркестрация тестируется чистыми
/// статическими помощниками).
/// </para>
/// </summary>
public static class SelectionRestoreSequence
{
    /// <summary>Максимум попыток восстановления (прокрутка/материализация могут требовать нескольких проходов раскладки).</summary>
    public const int MaxAttempts = 12;

    /// <summary>
    /// Максимум попыток вернуть подсветку после раскрытия/сворачивания группы
    /// (issue #182, 1.0.1.135). Раскрытие группы с большим числом элементов пересоздаёт
    /// контейнеры несколькими проходами раскладки, поэтому одной попытки недостаточно.
    /// </summary>
    public const int MaxExpansionReapplyAttempts = 10;

    /// <summary>
    /// Выполняет одну попытку восстановления. Все операции обёрнуты в защиту от
    /// исключений: контейнер может отсоединиться во время пересборки дерева, и сбой
    /// одной операции не должен прекращать попытку или ронять UI.
    /// </summary>
    /// <param name="attempt">Номер попытки (с нуля).</param>
    /// <param name="target">Описание цели для журнала.</param>
    /// <param name="isTargetSelected">Строка цели реализована и имеет <c>IsSelected</c>.</param>
    /// <param name="scrollToHome">Прокрутить к домашней группе и материализовать её строки.</param>
    /// <param name="scrollToTarget">Прокрутить к строке цели (контейнер может появиться только после прокрутки).</param>
    /// <param name="selectTarget">Установить выделение на контейнер строки цели.</param>
    /// <param name="log">Журнал диагностики (обычно <see cref="RevealTrace"/>).</param>
    public static SelectionRestoreAttempt RunAttempt(
        int attempt,
        string target,
        Func<bool> isTargetSelected,
        Func<bool> scrollToHome,
        Func<bool> scrollToTarget,
        Func<bool> selectTarget,
        Action<string>? log = null)
    {
        if (isTargetSelected is null) throw new ArgumentNullException(nameof(isTargetSelected));
        if (scrollToHome is null) throw new ArgumentNullException(nameof(scrollToHome));
        if (scrollToTarget is null) throw new ArgumentNullException(nameof(scrollToTarget));
        if (selectTarget is null) throw new ArgumentNullException(nameof(selectTarget));

        if (attempt < 0)
            attempt = 0;

        // Строка уже выделена (например, предыдущая попытка успела применить выбор) —
        // ничего не трогаем: прокрутка могла бы увести список от восстановленной строки.
        if (Try(isTargetSelected))
        {
            var already = new SelectionRestoreAttempt(
                attempt, target, AlreadySelected: true, ScrolledToHome: false,
                ScrolledToTarget: false, SelectionApplied: false, Confirmed: true);
            log?.Invoke($"SelectionRestore: {already.Describe()}");
            return already;
        }

        // Порядок принципиален (issue #182): при виртуализации контейнер строки ниже
        // вьюпорта не существует, поэтому сначала материализуем ветку прокруткой к
        // домашней группе, затем прокручиваем к самой строке, и только после этого
        // ставим IsSelected. Обратный порядок оставлял строку без подсветки.
        var scrolledHome = Try(scrollToHome);
        var scrolledTarget = Try(scrollToTarget);
        var applied = Try(selectTarget);
        var confirmed = Try(isTargetSelected);

        var result = new SelectionRestoreAttempt(
            attempt, target, AlreadySelected: false, scrolledHome, scrolledTarget,
            applied, confirmed);
        log?.Invoke($"SelectionRestore: {result.Describe()}");
        return result;
    }

    /// <summary>
    /// Одна попытка вернуть подсветку выбранной строки после раскрытия/сворачивания
    /// группы (issue #182, 1.0.1.135). Порядок: подтвердить выбор → проверить, что
    /// контейнер реализован → установить <c>IsSelected</c> → подтвердить.
    /// <para>
    /// Прокрутка здесь НЕ выполняется намеренно: раскрытие группы не должно сдвигать
    /// список, позиция прокрутки и активная строка сохраняются. Если контейнер строки
    /// ещё не реализован (строка вне видимой области), попытка лишь сообщает об этом
    /// (<see cref="SelectionReapplyAttempt.ContainerRealized"/> = false), а модель
    /// выбора продолжает защищаться <see cref="ShouldPreserveModelSelection"/>.
    /// </para>
    /// </summary>
    /// <param name="attempt">Номер попытки (с нуля).</param>
    /// <param name="target">Описание цели для журнала.</param>
    /// <param name="isTargetSelected">Контейнер строки реализован и имеет <c>IsSelected</c>.</param>
    /// <param name="isTargetRealized">Контейнер строки реализован виртуализацией.</param>
    /// <param name="selectTarget">Установить выделение на контейнер строки цели.</param>
    /// <param name="log">Журнал диагностики (обычно <see cref="RevealTrace"/>).</param>
    public static SelectionReapplyAttempt RunExpansionReapply(
        int attempt,
        string target,
        Func<bool> isTargetSelected,
        Func<bool> isTargetRealized,
        Func<bool> selectTarget,
        Action<string>? log = null)
    {
        if (isTargetSelected is null) throw new ArgumentNullException(nameof(isTargetSelected));
        if (isTargetRealized is null) throw new ArgumentNullException(nameof(isTargetRealized));
        if (selectTarget is null) throw new ArgumentNullException(nameof(selectTarget));

        if (attempt < 0)
            attempt = 0;

        // Подсветка уже на месте — ничего не трогаем и не сдвигаем список.
        if (Try(isTargetSelected))
        {
            var already = new SelectionReapplyAttempt(
                attempt, target, AlreadySelected: true, ContainerRealized: true,
                SelectionApplied: false, Confirmed: true);
            log?.Invoke($"SelectionReapply: {already.Describe()}");
            return already;
        }

        // Контейнер вне видимой области: прокрутку не выполняем (позиция списка
        // сохраняется), подсветка вернётся, когда виртуализация его материализует.
        var realized = Try(isTargetRealized);
        if (!realized)
        {
            var unrealized = new SelectionReapplyAttempt(
                attempt, target, AlreadySelected: false, ContainerRealized: false,
                SelectionApplied: false, Confirmed: false);
            log?.Invoke($"SelectionReapply: {unrealized.Describe()}");
            return unrealized;
        }

        var applied = Try(selectTarget);
        var confirmed = Try(isTargetSelected);
        var result = new SelectionReapplyAttempt(
            attempt, target, AlreadySelected: false, ContainerRealized: true,
            SelectionApplied: applied, Confirmed: confirmed);
        log?.Invoke($"SelectionReapply: {result.Describe()}");
        return result;
    }

    /// <summary>Есть ли ещё попытки вернуть подсветку после раскрытия/сворачивания группы.</summary>
    /// <param name="attempt">Номер завершившейся попытки.</param>
    public static bool ShouldRetryExpansionReapply(int attempt)
        => attempt < MaxExpansionReapplyAttempts;

    /// <summary>
    /// Следует ли сохранить выбор модели, когда дерево сообщило об опустевшем
    /// <c>SelectedItem</c> (issue #182). При виртуализации и пересборке контейнер
    /// выбранной строки уничтожается, дерево присылает <c>null</c>, и прежний код
    /// очищал <c>SelectedInfobase</c>/<c>SelectedGroupNode</c> — строка «теряла
    /// выделение» после раскрытия групп. Сохраняем выбор только пока идёт
    /// восстановление, перестроение дерева или раскрытие группы; обычная смена
    /// вкладки (выбор стал недостижим) по-прежнему очищает модель.
    /// </summary>
    /// <param name="restorePending">Идёт восстановление последней активной строки.</param>
    /// <param name="treeChanging">Идёт пересборка дерева (TreeRebuilding..TreeRebuilt).</param>
    /// <param name="groupExpansionInProgress">Идёт раскрытие/сворачивание группы.</param>
    /// <param name="filterResetPending">
    /// Зафиксирован сброс фильтра и идёт возврат строки в видимую область (issue #189).
    /// Пустой <c>SelectedItem</c> здесь — следствие перехода из плоского списка в
    /// сгруппированный; выбор нельзя терять, пока reveal не завершится.
    /// </param>
    public static bool ShouldPreserveModelSelection(
        bool restorePending,
        bool treeChanging,
        bool groupExpansionInProgress,
        bool filterResetPending = false)
        => restorePending || treeChanging || groupExpansionInProgress || filterResetPending;

    /// <summary>Есть ли ещё попытки восстановления после текущей.</summary>
    /// <param name="attempt">Номер завершившейся попытки.</param>
    public static bool ShouldRetry(int attempt) => attempt < MaxAttempts;

    private static bool Try(Func<bool> action)
    {
        try
        {
            return action();
        }
        catch
        {
            // Контейнер мог отсоединиться во время пересборки — операция считается неуспешной.
            return false;
        }
    }
}
