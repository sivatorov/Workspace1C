using System;

namespace Workspace1C.Services;

/// <summary>
/// Хранит секцию выделения последней строки списка баз (issue #187): «Закреплённые»
/// или физическая группа. Вынесен из WPF- и Avalonia-ViewModel, чтобы обе оболочки
/// сохраняли и подавляли запись одинаково, а логика покрывалась юнит-тестами без UI.
/// <para>
/// Программное восстановление выделения при запуске не должно перезаписывать
/// сохранённую секцию: на время восстановления вызывающий код открывает область
/// <see cref="Suppress"/>, внутри которой <see cref="Remember"/> ничего не меняет.
/// </para>
/// </summary>
public sealed class SelectionScopeTracker
{
    private string _rawScope = string.Empty;
    private int _suppressionDepth;

    /// <summary>Сохранённое строковое значение секции: <c>Pinned</c>/<c>Home</c>/пусто.</summary>
    public string RawScope => _rawScope;

    /// <summary>Разобранная секция выделения; пусто/неизвестно — <see cref="LastSelectionScope.Auto"/>.</summary>
    public LastSelectionScope Scope => LastSelectionScopeParser.Parse(_rawScope);

    /// <summary>Загружает значение из настроек (неизвестное нормализуется в пустую строку).</summary>
    public void Load(string? rawScope) => _rawScope = LastSelectionScopeParser.Normalize(rawScope);

    /// <summary>
    /// Запоминает секцию пользовательского выбора. Возвращает true, если значение
    /// изменилось (нужно сохранить настройки). Внутри области <see cref="Suppress"/>
    /// (программное восстановление) запись подавляется и возвращается false.
    /// </summary>
    public bool Remember(LastSelectionScope scope)
    {
        if (_suppressionDepth > 0)
            return false;

        var normalized = LastSelectionScopeParser.Format(scope);
        if (string.Equals(_rawScope, normalized, StringComparison.Ordinal))
            return false;

        _rawScope = normalized;
        return true;
    }

    /// <summary>
    /// Открывает область подавления записи секции (issue #187). Пока область не
    /// освобождена, <see cref="Remember"/> не меняет сохранённое значение.
    /// </summary>
    public IDisposable Suppress()
    {
        _suppressionDepth++;
        return new SuppressionScope(this);
    }

    private void Release()
    {
        if (_suppressionDepth > 0)
            _suppressionDepth--;
    }

    private sealed class SuppressionScope : IDisposable
    {
        private SelectionScopeTracker? _owner;

        public SuppressionScope(SelectionScopeTracker owner) => _owner = owner;

        public void Dispose()
        {
            _owner?.Release();
            _owner = null;
        }
    }
}
