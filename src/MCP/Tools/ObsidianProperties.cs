using CSharpFunctionalExtensions;
using Microsoft.EntityFrameworkCore;
using NLog;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tailgrab.Common;
using Tailgrab.Models;

namespace Tailgrab.MCP.Tools;

internal class ObsidianProperties : McpToolBase
{
    private static Logger _Logger = LogManager.GetCurrentClassLogger();
    public override string Name => "note_properties_changed";

    public override string Description => "Accepts property change events from Obsidian notes for avatar, group, or user entities.";

    public override object InputSchema => new
    {
        type = "object",
        properties = new
        {
            eventId = new { type = "string", description = "Unique identifier for this property change event." },
            occurredAt = new { type = "string", format = "date-time", description = "Timestamp when the note properties changed." },
            noteType = new
            {
                type = "string",
                @enum = new[] { "avatar", "group", "user" },
                description = "The entity type represented by the note."
            },
            entityId = new { type = "string", description = "Avatar, group, or user ID represented by the note." },
            notePath = new { type = "string", description = "Path to the Obsidian note." },
            changes = new
            {
                type = "array",
                description = "Properties changed in the note.",
                items = new
                {
                    type = "object",
                    properties = new
                    {
                        property = new { type = "string" },
                        operation = new
                        {
                            type = "string",
                            @enum = new[] { "added", "updated", "removed" }
                        },
                        oldValue = new { description = "Previous property value; may be a scalar, array, or object." },
                        newValue = new { description = "New property value; may be a scalar, array, or object." }
                    },
                    required = new[] { "property", "operation" }
                }
            }
        },
        required = new[] { "eventId", "occurredAt", "noteType", "entityId", "notePath", "changes" }
    };

    public ObsidianProperties(ServiceRegistry serviceRegistry) : base(serviceRegistry)
    {
    }

    public override async Task<McpToolResult> ExecuteAsync(
        Dictionary<string, object> arguments,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            string eventId = GetRequiredString(arguments, "eventId");
            string occurredAt = GetRequiredString(arguments, "occurredAt");
            string noteType = GetRequiredString(arguments, "noteType").ToLowerInvariant();
            string entityId = GetRequiredString(arguments, "entityId");
            string notePath = GetRequiredString(arguments, "notePath");

            if (!arguments.TryGetValue("changes", out object? changesValue))
                return McpToolResult.FromError("Missing or invalid 'changes' argument.");

            List<NotePropertyChange> changes = GetChanges(changesValue);

            if (!DateTimeOffset.TryParse(occurredAt, out _))
                return McpToolResult.FromError("The 'occurredAt' argument must be an ISO 8601 date-time string.");

            await Task.Yield();

            TailgrabDBContext dbContext = ServiceRegistry.GetDBContext();

            foreach (NotePropertyChange change in changes)
            {
                _Logger.Debug($"Processing change for {noteType} '{entityId}': {change}");
            }

            switch (noteType)
            {
                case "avatar":
                    return ProcessAvatarUpdate(entityId, changes);

                case "group":
                    return ProcessGroupUpdate(entityId, changes);

                case "user":
                    return ProcessUserUpdate(entityId, changes);

                default:
                    return McpToolResult.FromError("Invalid 'noteType'. Expected one of: avatar, group, user.");
            }
        }
        catch (ArgumentException ex)
        {
            return McpToolResult.FromError(ex.Message);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return McpToolResult.FromError($"An error occurred while processing the note property change: {ex.Message}");
        }
    }

    private McpToolResult ProcessAvatarUpdate(string entityId, List<NotePropertyChange> changes)
    {
        TailgrabDBContext dbContext = ServiceRegistry.GetDBContext();
        AvatarInfo? entity = dbContext.AvatarInfos.Find(entityId);

        if(entity == null)
        {
            _Logger.Warn($"Avatar '{entityId}' was not found.");
            return McpToolResult.FromSuccess($"Avatar '{entityId}' was not found, No changes were applied.");
        }

        foreach(NotePropertyChange change in changes)
        {
            _Logger.Debug($"Processing change for avatar '{entityId}': {change}");
            switch (change.Property.ToLowerInvariant())
            {
                case "adminreason":
                    if (change.Operation == NotePropertyOperations.Added || change.Operation == NotePropertyOperations.Updated)
                    {
                        if( string.IsNullOrEmpty(entity.WatchNotes))
                        {
                            entity.WatchNotes = change.NewValue.GetString() ?? entity.WatchNotes;
                        }
                    }
                    break;

                case "avataralert":
                    if (change.Operation == NotePropertyOperations.Added || change.Operation == NotePropertyOperations.Updated)
                    {
                        entity.AlertType = AlertTypeEnumMapper.MapStringToEnum(change.NewValue.GetString() ?? "None");
                    }
                    else if (change.Operation == NotePropertyOperations.Removed)
                    {
                        entity.AlertType = AlertTypeEnum.None;
                    }
                    break;
                case "avatarState":
                    if (change.Operation == NotePropertyOperations.Added || change.Operation == NotePropertyOperations.Updated)
                    {
                        switch (change.NewValue.GetString()?.ToLowerInvariant())
                        {
                            case "deleted":
                                entity.AlertType = AlertTypeEnumMapper.MapStringToEnum(change.NewValue.GetString() ?? "None");
                                entity.WatchRemovedAt = DateTime.UtcNow;
                                entity.WatchRemovedBy = "ObsidianAPI";
                                entity.WatchSource = AvatarWatchSourceEnum.Manager;
                                break;
                            default:
                                _Logger.Warn($"Unsupported avatar state '{change.NewValue.GetString()}' for avatar '{entityId}'.");
                                break;
                        }
                    }
                    break;
                default:
                    _Logger.Warn($"Unsupported property '{change.Property}' for avatar '{entityId}'.");
                    break;
            }
            // Apply changes to the entity as needed
        }
        dbContext.SaveChanges();

        return McpToolResult.FromSuccess($"Processed {changes.Count} changes for avatar '{entityId}'.");
    }

    private McpToolResult ProcessUserUpdate(string entityId, List<NotePropertyChange> changes)
    {
        TailgrabDBContext dbContext = ServiceRegistry.GetDBContext();
        UserInfo? entity = dbContext.UserInfos.Find(entityId);
        if (entity == null)
        {
            _Logger.Warn($"User '{entityId}' was not found.");
            return McpToolResult.FromSuccess($"User '{entityId}' was not found, No changes were applied.");
        }

        foreach (NotePropertyChange change in changes)
        {
            _Logger.Debug($"Processing change for user '{entityId}': {change}");
            switch (change.Property.ToLowerInvariant())
            {
                case "adminreason":
                    // @TODO update the User Notes Page?
                    break;

                case "useralert":
                    break;

                default:
                    _Logger.Warn($"Unsupported property '{change.Property}' for user '{entityId}'.");
                    break;
            }
            // Apply changes to the entity as needed
        }
        dbContext.SaveChanges();

        return McpToolResult.FromSuccess($"Processed {changes.Count} changes for user '{entityId}'.");
    }

    private McpToolResult ProcessGroupUpdate(string entityId, List<NotePropertyChange> changes)
    {
        TailgrabDBContext dbContext = ServiceRegistry.GetDBContext();
        GroupInfo? entity = dbContext.GroupInfos.Find(entityId);
        if (entity == null)
        {
            _Logger.Warn($"Group '{entityId}' was not found.");
            return McpToolResult.FromSuccess($"Group '{entityId}' was not found, No changes were applied.");
        }

        foreach (NotePropertyChange change in changes)
        {
            _Logger.Debug($"Processing change for group '{entityId}': {change}");
            switch (change.Property.ToLowerInvariant())
            {
                case "adminreason":
                    if (change.Operation == NotePropertyOperations.Added || change.Operation == NotePropertyOperations.Updated)
                    {
                        entity.WatchNotes = change.NewValue.GetString() ?? entity.WatchNotes;
                    }
                    else if (change.Operation == NotePropertyOperations.Removed)
                    {
                        entity.WatchNotes = string.Empty;
                    }
                    break;

                case "groupalert":
                    if (change.Operation == NotePropertyOperations.Added || change.Operation == NotePropertyOperations.Updated)
                    {
                        entity.AlertType = AlertTypeEnumMapper.MapStringToEnum(change.NewValue.GetString() ?? "None");
                    }
                    else if (change.Operation == NotePropertyOperations.Removed)
                    {
                        entity.AlertType = AlertTypeEnum.None;
                    }
                    break;
                default:
                    _Logger.Warn($"Unsupported property '{change.Property}' for group '{entityId}'.");
                    break;
            }
            // Apply changes to the entity as needed
        }
        dbContext.SaveChanges();

        return McpToolResult.FromSuccess($"Processed {changes.Count} changes for group '{entityId}'.");
    }

    private static string GetRequiredString(Dictionary<string, object> arguments, string key)
    {
        if (!arguments.TryGetValue(key, out object? value) || value is null)
            throw new ArgumentException($"Missing or invalid '{key}' argument.");

        string? text = value switch
        {
            JsonElement element when element.ValueKind == JsonValueKind.String => element.GetString(),
            _ => value.ToString()
        };

        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException($"Missing or invalid '{key}' argument.");

        return text;
    }

    private static List<NotePropertyChange> GetChanges(object changesValue)
    {
        if (changesValue is JsonElement { ValueKind: JsonValueKind.Array } array)
        {
            return array.EnumerateArray()
                .Select(ParseNotePropertyChange)
                .ToList();
        }

        if (changesValue is IEnumerable<NotePropertyChange> typedChanges)
            return typedChanges.ToList();

        throw new ArgumentException("Missing or invalid 'changes' argument.");
    }

    private static NotePropertyChange ParseNotePropertyChange(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Each 'changes' item must be an object.");

        if (!element.TryGetProperty("property", out JsonElement propertyElement) ||
            propertyElement.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException("Each 'changes' item requires a string 'property' value.");
        }

        if (!element.TryGetProperty("operation", out JsonElement operationElement) ||
            operationElement.ValueKind != JsonValueKind.String)
        {
            throw new ArgumentException("Each 'changes' item requires a string 'operation' value.");
        }

        string operationText = operationElement.GetString() ?? "";
        if (!Enum.TryParse(operationText, ignoreCase: true, out NotePropertyOperations operation) ||
            !Enum.IsDefined(operation))
        {
            throw new ArgumentException($"Invalid note property operation '{operationText}'. Expected added, updated, or removed.");
        }

        JsonElement oldValue = element.TryGetProperty("oldValue", out JsonElement oldElement)
            ? oldElement.Clone()
            : default;
        JsonElement newValue = element.TryGetProperty("newValue", out JsonElement newElement)
            ? newElement.Clone()
            : default;

        return new NotePropertyChange
        {
            Property = propertyElement.GetString()!,
            Operation = operation,
            OldValue = oldValue,
            NewValue = newValue
        };
    }
}

public sealed class NotePropertyChange
{
    [JsonPropertyName("property")]
    public required string Property { get; init; }

    [JsonPropertyName("operation")]
    [JsonConverter(typeof(NotePropertyOperationsJsonConverter))]
    public required NotePropertyOperations Operation { get; init; }

    [JsonPropertyName("oldValue")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement OldValue { get; init; }

    [JsonPropertyName("newValue")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement NewValue { get; init; }

    override
    public string ToString()
    {
        return $"Property: {Property}, Operation: {Operation}, OldValue: {OldValue}, NewValue: {NewValue}";
    }
}

public enum NotePropertyOperations
{
    Added,
    Updated,
    Removed
}

public sealed class NotePropertyOperationsJsonConverter : JsonConverter<NotePropertyOperations>
{
    public override NotePropertyOperations Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string operation = reader.GetString() ?? "";
        if (!Enum.TryParse(operation, ignoreCase: true, out NotePropertyOperations value) || !Enum.IsDefined(value))
            throw new JsonException($"Invalid note property operation '{operation}'.");

        return value;
    }

    public override void Write(Utf8JsonWriter writer, NotePropertyOperations value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString().ToLowerInvariant());
    }
}
