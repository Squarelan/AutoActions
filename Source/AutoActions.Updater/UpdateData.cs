#nullable enable
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AutoActions.Updater;

[JsonObject(MemberSerialization.OptIn)]
public class UpdateData
{
    [JsonProperty]
    public List<string> FilesToDelete { get; set; } = new();

    private static readonly object FileLock = new();

    public static UpdateData LoadFromFile(string path)
    {
        lock (FileLock)
        {
            try
            {
                string json = File.ReadAllText(path);
                return Validate(JsonConvert.DeserializeObject<UpdateData>(json, SafeSettings()));
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException("The update manifest is invalid.", exception);
            }
        }
    }

    public static void SaveUpdateData(UpdateData updateData, string path)
    {
        ArgumentNullException.ThrowIfNull(updateData);
        lock (FileLock)
        {
            string json = JsonConvert.SerializeObject(Validate(updateData), Formatting.Indented, SafeSettings());
            File.WriteAllText(path, json);
        }
    }

    private static UpdateData Validate(UpdateData? data)
    {
        if (data is null || data.FilesToDelete is null || data.FilesToDelete.Any(file => file is null))
            throw new InvalidDataException("The update manifest must contain a non-null deletion list.");
        return data;
    }

    private static JsonSerializerSettings SafeSettings() => new()
    {
        TypeNameHandling = TypeNameHandling.None,
        MetadataPropertyHandling = MetadataPropertyHandling.Ignore
    };
}

public static class UpdateDataExtension
{
    public static void SaveUpdateData(this UpdateData updateData, string path) => UpdateData.SaveUpdateData(updateData, path);
}
