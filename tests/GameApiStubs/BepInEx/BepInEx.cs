using System;
using UnityEngine;

namespace BepInEx
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class BepInPlugin : Attribute
    {
        public BepInPlugin(string guid,string name,string version) { }
    }
    public class BaseUnityPlugin : MonoBehaviour
    {
        public BepInEx.Logging.ManualLogSource Logger { get; } = new BepInEx.Logging.ManualLogSource();
        public BepInEx.Configuration.ConfigFile Config { get; } = new BepInEx.Configuration.ConfigFile();
    }
}
namespace BepInEx.Logging
{
    public class ManualLogSource
    {
        public void LogInfo(object data) { }
        public void LogWarning(object data) { }
    }
}
namespace BepInEx.Configuration
{
    public sealed class ConfigFile
    {
        public ConfigEntry<T> Bind<T>(string section,string key,T defaultValue,string description) => new ConfigEntry<T>(defaultValue);
    }
    public sealed class ConfigEntry<T>
    {
        public T Value { get; set; }
        public ConfigEntry(T value) { Value=value; }
    }
    public struct KeyboardShortcut
    {
        public KeyboardShortcut(KeyCode key) { }
        public bool IsDown()=>false;
    }
}
