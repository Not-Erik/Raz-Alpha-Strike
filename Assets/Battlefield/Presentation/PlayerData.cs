using System;
using System.Collections.Generic;
using UnityEngine;

namespace AlphaStrike.Battlefield
{
    internal static class PlayerData
    {
        private static Dictionary<string, object> testPreferences;
        internal static string TestRoot { get; private set; }
        internal static string Root => TestRoot ?? Application.persistentDataPath;

        internal static void BeginTestScope(string root)
        {
            if (TestRoot != null) throw new InvalidOperationException("A player data test scope is already active.");
            TestRoot = root ?? throw new ArgumentNullException(nameof(root));
            testPreferences = new Dictionary<string, object>(StringComparer.Ordinal);
        }

        internal static void EndTestScope()
        {
            TestRoot = null;
            testPreferences = null;
        }

        internal static bool HasKey(string key) => testPreferences?.ContainsKey(key) ?? PlayerPrefs.HasKey(key);
        internal static int GetInt(string key, int fallback = 0) => testPreferences == null ? PlayerPrefs.GetInt(key, fallback) : Read(key, fallback);
        internal static float GetFloat(string key, float fallback = 0) => testPreferences == null ? PlayerPrefs.GetFloat(key, fallback) : Read(key, fallback);
        internal static string GetString(string key, string fallback = "") => testPreferences == null ? PlayerPrefs.GetString(key, fallback) : Read(key, fallback);

        private static T Read<T>(string key, T fallback) =>
            testPreferences.TryGetValue(key, out var value) && value is T typed ? typed : fallback;

        internal static void SetInt(string key, int value)
        {
            if (testPreferences == null) PlayerPrefs.SetInt(key, value);
            else testPreferences[key] = value;
        }

        internal static void SetFloat(string key, float value)
        {
            if (testPreferences == null) PlayerPrefs.SetFloat(key, value);
            else testPreferences[key] = value;
        }

        internal static void SetString(string key, string value)
        {
            if (testPreferences == null) PlayerPrefs.SetString(key, value);
            else testPreferences[key] = value;
        }

        internal static void DeleteKey(string key)
        {
            if (testPreferences == null) PlayerPrefs.DeleteKey(key);
            else testPreferences.Remove(key);
        }

        internal static void Save()
        {
            if (testPreferences == null) PlayerPrefs.Save();
        }
    }
}
