namespace Workspace1C.Services;

/// <summary>
/// Issue #189 «Сброс фильтра. Активная строка.»: чистая политика выбора способа
/// восстановления прокрутки после пересборки дерева.
/// <para>
/// При активном фильтре (поиск/теги) дерево строится плоским. Перед пересборкой
/// окно запоминает «сырую» позицию прокрутки и верхнюю видимую строку — в коротком
/// отфильтрованном списке это его первая строка. Когда фильтр снимается, список снова
/// становится длинным и группированным, и восстановление по запомненному якорю/offset
/// прокручивает его к началу: выделенная строка остаётся вне видимой области. Поэтому
/// при переходе «фильтр активен → фильтр снят» позицию НЕ восстанавливают, а доводят
/// до видимой области именно выделенную строку.
/// </para>
/// <para>
/// Политика платформенно-независима (только логические флаги) и используется и
/// WPF-окном (<c>MainWindow.Scroll.cs</c>), и Avalonia-оболочкой
/// (<c>MainWindow.Avalonia.Scroll.cs</c>). Смена группы, вкладки или правка свойств
/// базы переходом filtered→unfiltered не являются, поэтому их поведение не меняется.
/// </para>
/// </summary>
public static class FilterResetScrollPolicy
{
    /// <summary>
    /// Нужно ли после пересборки дерева довести выделенную строку до видимой области
    /// вместо восстановления прежней позиции прокрутки (issue #189).
    /// <para>
    /// Возвращает <c>true</c> только при одновременном выполнении условий:
    /// фильтр был активен до пересборки, после пересборки он снят, и выделение
    /// сохранилось. В остальных случаях (фильтр не менялся, фильтр только включили,
    /// выделения нет) действует обычное восстановление позиции.
    /// </para>
    /// </summary>
    /// <param name="wasFilterActive">Фильтр (поиск/теги) был активен до пересборки.</param>
    /// <param name="isFilterActive">Фильтр активен после пересборки.</param>
    /// <param name="selectionVisible">Выделенная строка сохранилась и должна остаться видимой.</param>
    public static bool ShouldRevealSelectionOnRebuild(
        bool wasFilterActive,
        bool isFilterActive,
        bool selectionVisible)
        => IsFilterReset(wasFilterActive, isFilterActive) && selectionVisible;

    /// <summary>
    /// Переход «фильтр был активен → фильтр снят» (issue #189). Именно этот переход
    /// (а не любая пересборка) требует довести список до выделенной строки вместо
    /// восстановления сохранённого offset/якоря.
    /// <para>
    /// Вычисляется один раз в обработчике <c>TreeRebuilt</c>, когда модель уже отражает
    /// НОВОЕ состояние поиска/тегов, а «прежнее» хранится в окне. Так решение не зависит
    /// от того, нашлась ли цель reveal с первой попытки: раньше состояние фильтра
    /// обновлялось только в конце успешного восстановления прокрутки, и при отсутствии
    /// выделения/недостижимой цели флаг «залипал» в значении предыдущей пересборки.
    /// </para>
    /// </summary>
    /// <param name="wasFilterActive">Фильтр был активен до пересборки.</param>
    /// <param name="isFilterActive">Фильтр активен после пересборки.</param>
    public static bool IsFilterReset(bool wasFilterActive, bool isFilterActive)
        => wasFilterActive && !isFilterActive;

    /// <summary>
    /// Нужно ли довести выделенную строку до видимой области при сбросе фильтра
    /// (issue #189). Флаг перехода вычисляется в <c>TreeRebuilt</c>
    /// (<see cref="IsFilterReset"/>) и передаётся в восстановление прокрутки, поэтому
    /// решение не зависит от порядка/числа попыток reveal.
    /// </summary>
    /// <param name="filterReset">Зафиксирован переход «фильтр активен → снят».</param>
    /// <param name="selectionVisible">Выделенная строка сохранилась (или восстановлена из снимка).</param>
    public static bool ShouldRevealSelectionOnFilterReset(bool filterReset, bool selectionVisible)
        => filterReset && selectionVisible;

    /// <summary>
    /// Восстанавливает цель выделения после пересборки со сбросом фильтра (issue #189):
    /// если модель потеряла выбор (дерево прислало пустой <c>SelectedItem</c> уже после
    /// <c>TreeRebuilt</c>), берётся снимок, сделанный перед пересборкой. При обычной
    /// пересборке возвращается текущее значение без изменений.
    /// </summary>
    /// <typeparam name="T">Тип цели (база или узел группы).</typeparam>
    /// <param name="current">Текущее выделение модели (может быть null).</param>
    /// <param name="snapshot">Выделение, снятое перед пересборкой.</param>
    /// <param name="filterReset">Зафиксирован переход «фильтр активен → снят».</param>
    public static T? ResolveSelectionAfterFilterReset<T>(
        T? current, T? snapshot, bool filterReset)
        where T : class
        => filterReset ? current ?? snapshot : current;

    /// <summary>
    /// Активен ли фильтр списка по текущему состоянию поиска и тегов (issue #189).
    /// Пробельный текст поиска фильтром не считается — так же, как в
    /// <c>MainViewModel.IsFilterModeActive</c>.
    /// </summary>
    /// <param name="searchText">Текст поиска по списку баз.</param>
    /// <param name="hasTagFilter">Выбран хотя бы один тег-фильтр.</param>
    public static bool IsFilterActive(string? searchText, bool hasTagFilter)
        => !string.IsNullOrWhiteSpace(searchText) || hasTagFilter;
}
