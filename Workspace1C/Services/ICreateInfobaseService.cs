using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Исходы валидации и создания информационной базы.
/// Каждое значение, кроме <see cref="Success"/> и <see cref="VersionMismatch"/>,
/// соответствует отдельному предупреждению/ошибке, показываемому пользователю.
/// </summary>
public enum CreateInfobaseResultKind
{
    /// <summary>Валидация и создание прошли успешно.</summary>
    Success,

    /// <summary>Не введено наименование ИБ.</summary>
    EnterName,

    /// <summary>Не указан или не существует файл шаблона (создание из шаблона).</summary>
    EnterTemplateFile,

    /// <summary>Не выбрана версия платформы 1С.</summary>
    NoPlatform,

    /// <summary>Не указан путь к каталогу файловой базы.</summary>
    EnterFilePath,

    /// <summary>Не указаны сервер 1С и/или имя базы (клиент-серверный режим).</summary>
    EnterServerAndDb,

    /// <summary>
    /// Обнаружена несовместимая версия платформы на том же сервере (#91).
    /// Требуется подтверждение пользователя до продолжения создания.
    /// </summary>
    VersionMismatch,

    /// <summary>
    /// Информационная база уже существует (issue #197): файловая — в каталоге найден
    /// файл <c>1Cv8.1CD</c>; клиент-серверная — база с таким Ref уже есть в списке баз
    /// на том же сервере, либо платформа вернула «База данных уже существует».
    /// Понятное сообщение — в <see cref="CreateInfobaseResult.ErrorMessage"/>.
    /// Для прямой SQL-пробы СУБД (база найдена в СУБД) создание не блокируется жёстко —
    /// выставляется <see cref="CreateInfobaseResult.CanContinue"/>, и вызывающий код
    /// запрашивает подтверждение продолжения (сценарий добавления базы в другой кластер).
    /// </summary>
    AlreadyExists,

    /// <summary>Ошибка при выполнении CREATEINFOBASE (поле <see cref="CreateInfobaseResult.ErrorMessage"/>).</summary>
    CreateFailed
}

/// <summary>
/// Результат попытки валидации и создания информационной базы.
/// Содержит исход операции и данные, необходимые для показа сообщения пользователю.
/// </summary>
public sealed class CreateInfobaseResult
{
    /// <summary>Исход операции.</summary>
    public CreateInfobaseResultKind Kind { get; set; } = CreateInfobaseResultKind.Success;

    /// <summary>Текст ошибки от лаунчера 1С при <see cref="CreateInfobaseResultKind.CreateFailed"/>.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Версия платформы существующей несовместимой базы при
    /// <see cref="CreateInfobaseResultKind.VersionMismatch"/>.
    /// </summary>
    public string? IncompatibleExistingVersion { get; set; }

    /// <summary>
    /// Полный адрес (сервер + порт) существующей несовместимой базы при
    /// <see cref="CreateInfobaseResultKind.VersionMismatch"/> — для текста предупреждения
    /// «базы на сервере localhost:1541…» (issue #305).
    /// </summary>
    public string? IncompatibleExistingServerAddress { get; set; }

    /// <summary>Созданная ИБ при <see cref="CreateInfobaseResultKind.Success"/>.</summary>
    public Infobase? CreatedInfobase { get; set; }

    /// <summary>
    /// true — операция завершилась ошибкой, но информационная база на сервере могла быть
    /// создана частично (например, не загрузился шаблон). Безопасного автоудаления серверной
    /// ИБ нет — UI предупреждает проверить список баз на сервере и при необходимости удалить
    /// созданную вручную (issue #197; по образцу <c>ServerCloneException.InfobasePossiblyCreated</c>).
    /// </summary>
    public bool InfobasePossiblyCreated { get; set; }

    /// <summary>
    /// true — исход <see cref="CreateInfobaseResultKind.AlreadyExists"/> получен от прямой
    /// SQL-проверки существования базы в СУБД (issue #197): создание не блокируется жёстко,
    /// вызывающий код может запросить подтверждение и повторить создание с
    /// <c>confirmDatabaseExists: true</c> (например, базу нужно добавить в другой кластер).
    /// false — жёсткий блок (файловая база в каталоге, дубликат в списке баз на сервере 1С).
    /// </summary>
    public bool CanContinue { get; set; }
}

/// <summary>
/// Сервис создания информационной базы: валидация ввода, проверка несовместимой версии
/// платформы на сервере (#91), вызов <c>OneCLauncher.CreateInfoBase</c> и сборка результата.
/// Не зависит от UI-фреймворка (WPF/Avalonia) — принимает примитивные параметры.
/// </summary>
public interface ICreateInfobaseService
{
    /// <summary>
    /// Выполняет валидацию и создание ИБ. При обнаружении несовместимой версии платформы на
    /// сервере (#91) и <paramref name="confirmVersionMismatch"/>=false возвращает
    /// <see cref="CreateInfobaseResultKind.VersionMismatch"/> без создания; вызывающий код должен
    /// запросить подтверждение и вызвать метод повторно с confirmVersionMismatch=true.
    /// При обнаружении базы в СУБД по SQL-проверке (issue #197) и
    /// <paramref name="confirmDatabaseExists"/>=false возвращает
    /// <see cref="CreateInfobaseResultKind.AlreadyExists"/> с
    /// <see cref="CreateInfobaseResult.CanContinue"/>=true; вызывающий код должен запросить
    /// подтверждение и вызвать метод повторно с confirmDatabaseExists=true.
    /// </summary>
    /// <param name="request">Параметры создания ИБ.</param>
    /// <param name="confirmVersionMismatch">
    /// true — продолжать создание, даже если обнаружена несовместимая версия на сервере.
    /// </param>
    /// <param name="confirmDatabaseExists">
    /// true — продолжать создание, даже если база уже найдена в СУБД (issue #197):
    /// пользователь подтвердил продолжение (например, база добавляется в другой кластер).
    /// </param>
    CreateInfobaseResult TryCreate(
        CreateInfobaseRequest request, bool confirmVersionMismatch, bool confirmDatabaseExists = false);

    /// <summary>
    /// Запоминает последний использованный сервер СУБД, его порт и тип базы (issue #305):
    /// они подставляются по умолчанию при следующем открытии окна создания ИБ. Вызывается
    /// и после успешного создания, и при закрытии окна (сохранение по факту ввода).
    /// В файловом режиме сохраняется только тип (<paramref name="isClientServer"/>=false),
    /// ранее сохранённый сервер СУБД не затирается. Ошибки сохранения не должны ломать
    /// создание/закрытие окна.
    /// </summary>
    /// <param name="dbServer">Сервер СУБД (учитывается только для клиент-серверного режима).</param>
    /// <param name="dbPort">Порт сервера СУБД (учитывается только для клиент-серверного режима).</param>
    /// <param name="isClientServer">true — клиент-серверный режим; false — файловый.</param>
    void SaveLastDbServer(string dbServer, string dbPort, bool isClientServer);
}