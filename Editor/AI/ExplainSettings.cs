#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace EnhancedConsole.Editor.AI
{
    /// <summary>
    /// "Explain with AI" settings. Excluded folders are kept per machine and per project.
    /// </summary>
    internal static class ExplainSettings
    {
        private const string EXCLUDED_FOLDERS_KEY_PREFIX = "EnhancedConsole_AI_ExcludedFolders:";

        // EditorPrefs are shared by every project on the machine, so the key includes the project's path.
        private static string ExcludedFoldersKey => EXCLUDED_FOLDERS_KEY_PREFIX + Application.dataPath;

        public static string ExcludedFoldersText
        {
            get => EditorPrefs.GetString(ExcludedFoldersKey, string.Empty);
            set => EditorPrefs.SetString(ExcludedFoldersKey, value ?? string.Empty);
        }

        public static List<string> ExcludedFolders => ExceptionPayloadBuilder.ParseFolderList(ExcludedFoldersText);

        public static ExceptionPayload BuildPayload(LogEntry log)
        {
            return ExceptionPayloadBuilder.Build(log.message, log.stackTrace, Application.unityVersion,
                ExcludedFolders, ReadProjectFile);
        }

        private static string[] ReadProjectFile(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllLines(path) : null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (System.UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>Finished explanations, kept in SessionState so a script reload doesn't lose them.</summary>
    internal sealed class SessionStateExplanationStore : IExplanationStore
    {
        private const string PREFIX = "EnhancedConsole_AI_Explanation_";

        // SessionState can't list its keys, so the saved keys are kept in one more entry.
        private const string KEYS = "EnhancedConsole_AI_ExplanationKeys";

        public bool TryGet(string key, out string text)
        {
            text = SessionState.GetString(PREFIX + key, null);
            return !string.IsNullOrEmpty(text);
        }

        public void Set(string key, string text)
        {
            SessionState.SetString(PREFIX + key, text);
            List<string> keys = GetKeys();
            if (!keys.Contains(key))
            {
                keys.Add(key);
                SessionState.SetString(KEYS, string.Join(";", keys));
            }
        }

        public void Remove(string key)
        {
            SessionState.EraseString(PREFIX + key);
            List<string> keys = GetKeys();
            if (keys.Remove(key))
                SessionState.SetString(KEYS, string.Join(";", keys));
        }

        public void Clear()
        {
            foreach (string key in GetKeys())
                SessionState.EraseString(PREFIX + key);

            SessionState.EraseString(KEYS);
        }

        private static List<string> GetKeys()
        {
            string keys = SessionState.GetString(KEYS, string.Empty);
            return keys.Length == 0 ? new List<string>() : new List<string>(keys.Split(';'));
        }
    }

    /// <summary>The "Assets/...cs:line" locations an answer mentions, so they can be opened with a click.</summary>
    internal static class SourceLinks
    {
        private static readonly Regex LOCATION = new(@"(Assets/[^\s:()""'`<>*]+\.cs):(\d+)", RegexOptions.Compiled);

        public static List<(string path, int line)> Find(string text)
        {
            List<(string, int)> links = new();
            if (string.IsNullOrEmpty(text))
                return links;

            foreach (Match match in LOCATION.Matches(text))
            {
                if (int.TryParse(match.Groups[2].Value, out int line) && !links.Contains((match.Groups[1].Value, line)))
                    links.Add((match.Groups[1].Value, line));
            }

            return links;
        }
    }
}
#endif
