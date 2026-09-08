using AutoActions.Displays;
using AutoActions.Profiles;
using AutoActions.Profiles.Actions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AutoActions
{
    internal static class SettingsSerialization
    {
        internal static JsonSerializerSettings Options => new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.Objects,
            TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
            SerializationBinder = new SettingsTypeBinder()
        };

        internal static string Upgrade(string json)
        {
            var root = JToken.Parse(json);
            if (!(root is JObject))
                throw new JsonSerializationException("Settings must be a JSON object.");
            var renamed = new Dictionary<string, string>
            {
                ["Monitors"] = "Displays", ["SetHDR"] = "ChangeHDR",
                ["SetResolution"] = "ChangeResolution", ["SetRefreshRate"] = "ChangeRefreshRate",
                ["SetColorDepth"] = "ChangeColorDepth", ["SetOutput"] = "ChangePlaybackDevice",
                ["SetInput"] = "ChangeRecordDevice", ["OutputDeviceID"] = "PlaybackDeviceID",
                ["InputDeviceID"] = "RecordDeviceID"
            };
            foreach (var item in ((JObject)root).DescendantsAndSelf().OfType<JObject>().ToList())
            {
                foreach (var property in item.Properties().ToList())
                {
                    if (renamed.TryGetValue(property.Name, out string name))
                    {
                        if (item.Property(name) == null) item[name] = property.Value;
                        property.Remove();
                    }
                    else if (property.Name == "$type" && property.Value.Type == JTokenType.String)
                    {
                        string typeName = ((string)property.Value).Replace("AutoHDR", "AutoActions");
                        string[] parts = typeName.Split(',');
                        if (parts.Length > 1 && parts[0].Trim() == typeof(Display).FullName
                            && parts[1].Trim() == "AutoActions")
                            typeName = typeof(Display).FullName + ", AutoActions.Displays";
                        property.Value = typeName;
                    }
                }
            }
            return root.ToString(Formatting.None);
        }
    }

    internal sealed class SettingsTypeBinder : ISerializationBinder
    {
        private static readonly Dictionary<string, Type> Allowed = new[]
        {
            typeof(UserAppSettings), typeof(Profile), typeof(ApplicationItem),
            typeof(ApplicationProfileAssignment), typeof(ProfileActionShortcut), typeof(Display),
            typeof(DisplayAction), typeof(AudioDeviceAction), typeof(RunProgramAction),
            typeof(CloseProgramAction), typeof(ReferenceProfileAction)
        }.ToDictionary(type => type.FullName);

        public Type BindToType(string assemblyName, string typeName)
        {
            if (!Allowed.TryGetValue(typeName, out Type type)
                || (!string.IsNullOrEmpty(assemblyName)
                    && new AssemblyName(assemblyName).Name != type.Assembly.GetName().Name))
                throw new JsonSerializationException("Unapproved settings type: " + typeName);
            return type;
        }

        public void BindToName(Type serializedType, out string assemblyName, out string typeName)
        {
            if (!Allowed.ContainsValue(serializedType))
                throw new JsonSerializationException("Unapproved settings type: " + serializedType.FullName);
            assemblyName = serializedType.Assembly.GetName().Name;
            typeName = serializedType.FullName;
        }
    }
}
