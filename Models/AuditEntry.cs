using System;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DocsTagger.Models
{
    /// <summary>Запись журнала аудита изменений.</summary>
    public sealed class AuditEntry
    {
        /// <summary>Настройки JSON для аудита: русские буквы не экранируются (журнал читается глазами).</summary>
        public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public const string ActionCreate = "Create";
        public const string ActionUpdate = "Update";
        public const string ActionDelete = "Delete";
        public const string ActionOpen = "OpenInExplorer";
        public const string ActionSettings = "SettingsChange";

        public long Id { get; set; }

        public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;

        public string UserName { get; set; } = string.Empty;

        public string MachineName { get; set; } = string.Empty;

        public string Action { get; set; } = string.Empty;

        public string DocumentId { get; set; } = string.Empty;

        public string Path { get; set; } = string.Empty;

        /// <summary>Изменённые поля в виде JSON: {"описание":["было","стало"]}.</summary>
        public string DetailsJson { get; set; } = string.Empty;

        /// <summary>База, в которой зафиксировано изменение.</summary>
        public DocumentSource Source { get; set; } = DocumentSource.Local;

        public string OccurredAtDisplay => OccurredAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss");

        public string SourceDisplay => Source == DocumentSource.Shared ? "Общая" : "Локальная";

        public string ActionDisplay => Action switch
        {
            ActionCreate => "Создание",
            ActionUpdate => "Изменение",
            ActionDelete => "Удаление",
            ActionOpen => "Открытие",
            ActionSettings => "Настройки",
            _ => Action
        };

        public string DetailsDisplay
        {
            get
            {
                if (string.IsNullOrWhiteSpace(DetailsJson)) return string.Empty;

                try
                {
                    using var document = JsonDocument.Parse(DetailsJson);
                    if (document.RootElement.ValueKind != JsonValueKind.Object) return DetailsJson;

                    var parts = new System.Collections.Generic.List<string>();
                    foreach (var property in document.RootElement.EnumerateObject())
                    {
                        var value = property.Value.ValueKind == JsonValueKind.Array && property.Value.GetArrayLength() == 2
                            ? $"{ToText(property.Value[0])} → {ToText(property.Value[1])}"
                            : ToText(property.Value);

                        parts.Add($"{property.Name}: {value}");
                    }

                    return string.Join("; ", parts);
                }
                catch (JsonException)
                {
                    return DetailsJson;
                }
            }
        }

        private static string ToText(JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => element.GetString() ?? string.Empty,
                JsonValueKind.Null or JsonValueKind.Undefined => "(пусто)",
                _ => element.ToString()
            };
        }
    }
}
