using System;
using System.Collections.Generic;
using UnityEngine;

namespace PLUME.Core.Settings
{
    /// <summary>
    /// Settings held in memory rather than loaded from the project's assets, so that tests run with the default
    /// settings, or the instances they pass, whatever the host project's settings are.
    /// </summary>
    internal sealed class InMemorySettingsProvider : ISettingsProvider
    {
        private readonly Dictionary<Type, Settings> _settings = new();

        public InMemorySettingsProvider(params Settings[] overrides)
        {
            foreach (var settings in overrides)
                _settings[settings.GetType()] = settings;
        }

        public T GetOrCreate<T>() where T : Settings
        {
            if (!_settings.TryGetValue(typeof(T), out var settings))
                _settings[typeof(T)] = settings = ScriptableObject.CreateInstance<T>();
            return (T)settings;
        }
    }
}
