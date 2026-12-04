namespace Workspace1C.Services;

/// <summary>
/// Issue #196 (п.2): стартовые размеры окна «Создание информационной базы».
/// Высота уменьшена так, чтобы при развёрнутой одной верхней группе («Данные ИБ»)
/// содержимое помещалось в экран 768 px с масштабированием без прокрутки. Верхняя
/// граница дополнительно клампится рабочей областью монитора
/// (<see cref="DialogWorkAreaPolicy"/>); длинное содержимое по-прежнему
/// прокручивается, а кнопки «Создать»/«Отмена» остаются вне прокрутки и всегда видны.
/// <para>
/// Политика чистая (без WPF/Avalonia), поэтому обе оболочки считают одинаково и
/// значение покрыто юнит-тестами без запуска окон.
/// </para>
/// </summary>
public static class CreateInfobaseWindowLayout
{
    /// <summary>
    /// Стартовая высота окна (DIP) — рассчитана на одну развёрнутую верхнюю группу,
    /// чтобы окно помещалось в экран без прокрутки (issue #196, замечание 7OH).
    /// </summary>
    public const double StartHeight = 480;

    /// <summary>Минимальная высота окна (DIP) — окно можно сжать существенно сильнее.</summary>
    public const double MinHeight = 360;

    /// <summary>Верхняя граница высоты окна (DIP) до клампа рабочей областью монитора.</summary>
    public const double MaxHeight = 800;

    /// <summary>
    /// Стартовая высота окна, ограниченная рабочей областью монитора общей политикой
    /// <see cref="DialogWorkAreaPolicy.ClampHeight"/>: на маленьком экране окно
    /// уменьшается до рабочей области, но не ниже <see cref="MinHeight"/>.
    /// </summary>
    public static double StartHeightFor(double workAreaHeight) =>
        DialogWorkAreaPolicy.ClampHeight(StartHeight, MinHeight, workAreaHeight);
}
