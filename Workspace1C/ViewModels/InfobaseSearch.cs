using System;
using System.Collections.Generic;
using Workspace1C.Models;

namespace Workspace1C.ViewModels;

internal static class InfobaseSearch
{
    internal record Field(string Name, string Label, Func<Infobase, string?> Read);

    internal static readonly Field[] Fields =
    {
        new("Id", "Идентификатор", b => b.Id),
        new("Name", "Имя", b => b.Name),
        new("ConfigurationName", "Конфигурация", b => b.ConfigurationName),
        new("ConfigurationVersion", "Номер релиза", b => b.ConfigurationVersion),
        new("Description", "Описание", b => b.Description),
        new("Group", "Группа", b => b.Group),
        new("PlatformVersion", "Версия платформы", b => b.PlatformVersion),
        new("ServerDatabaseDisplay", "Сервер и база", b => b.ServerDatabaseDisplay),
        new("ConnectionPathDisplay", "Путь", b => b.ConnectionPathDisplay),
        new("ConnectionTypeDisplay", "Тип базы", b => b.ConnectionTypeDisplay),
        new("Architecture", "Разрядность", b => b.ArchitectureDisplay),
        new("ClientType", "Клиент", b => b.ClientTypeDisplay),
        new("LaunchMode", "Режим запуска", b => b.LaunchMode),
        new("UpdateConfigCode", "Код конфигурации", b => b.UpdateConfigCode),
        new("Tags", "Теги", b => string.Join(" ", b.Tags))
    };

    internal static bool Matches(Infobase item, string query, Func<Infobase, string> note)
    {
        foreach (var field in Fields)
            if (field.Read(item)?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
                return true;
        return item.ConnectionStringDisplay?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
            || note(item)?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
    }
}
