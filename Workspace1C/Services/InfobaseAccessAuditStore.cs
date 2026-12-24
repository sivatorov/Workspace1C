using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Хранилище настроек аудита паролей и входов: единый читаемый JSON
/// <c>access_audit.json</c> в каталоге данных профиля (через
/// <see cref="FeatureDataStore"/>). Отсутствующий/битый файл — значения по умолчанию.
/// </summary>
public static class InfobaseAccessAuditStore
{
    public const string FileName = "access_audit.json";

    public static InfobaseAccessAuditOptions Load() =>
        FeatureDataStore.Load<InfobaseAccessAuditOptions>(FileName);

    public static void Save(InfobaseAccessAuditOptions options) =>
        FeatureDataStore.Save(FileName, options ?? InfobaseAccessAuditOptions.CreateDefault());
}
