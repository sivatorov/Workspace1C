using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Хранилище порогов экспресс-проверки базы и сервера: единый читаемый JSON
/// <c>server_check.json</c> в каталоге данных профиля (через <see cref="FeatureDataStore"/>).
/// Отсутствующий/битый файл — значения по умолчанию.
/// </summary>
public static class ServerCheckStore
{
    public const string FileName = "server_check.json";

    public static ServerCheckOptions Load() =>
        FeatureDataStore.Load<ServerCheckOptions>(FileName);

    public static void Save(ServerCheckOptions options) =>
        FeatureDataStore.Save(FileName, options ?? ServerCheckOptions.CreateDefault());
}
