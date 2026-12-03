#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace EnhancedConsole.Editor.AI
{
    /// <summary>
    /// Exactly what "Explain with AI" sends for one exception: the message, the stack trace, the Unity version and
    /// the source around each frame in Assets/. The preview window shows this same text.
    /// </summary>
    internal sealed class ExceptionPayload
    {
        public ExceptionPayload(string text, IReadOnlyList<string> sourceFiles)
        {
            Text = text;
            SourceFiles = sourceFiles;
            CacheKey = Hash(text);
        }

        public string Text { get; }

        /// <summary>The project files whose lines are in <see cref="Text"/>.</summary>
        public IReadOnlyList<string> SourceFiles { get; }

        /// <summary>The same text always gives the same key, so an explanation is only paid for once.</summary>
        public string CacheKey { get; }

        private static string Hash(string text)
        {
            using SHA256 sha = SHA256.Create();
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
            StringBuilder hex = new(32);
            for (int i = 0; i < 16; i++)
                hex.Append(bytes[i].ToString("x2"));
            return hex.ToString();
        }
    }

    /// <summary>
    /// Builds an <see cref="ExceptionPayload"/>. Only files under Assets/ that are frames of the stack trace are
    /// read: never Packages/, Library/ or any other file, and never a folder the user excluded.
    /// </summary>
    internal static class ExceptionPayloadBuilder
    {
        public const int CONTEXT_LINES = 15;
        public const int MAX_SOURCE_FRAMES = 6;
        public const int MAX_MESSAGE_CHARS = 4000;
        public const int MAX_STACK_TRACE_CHARS = 8000;
        private const string ASSETS_PREFIX = "Assets/";

        /// <param name="readLines">Returns a project file's lines, or null when it can't be read.</param>
        public static ExceptionPayload Build(string message, string stackTrace, string unityVersion,
            IReadOnlyList<string> excludedFolders, Func<string, string[]> readLines)
        {
            StringBuilder text = new();
            text.Append("Unity version: ").AppendLine(unityVersion);
            text.AppendLine();
            text.AppendLine("Exception:");
            text.AppendLine(Truncate(message, MAX_MESSAGE_CHARS));
            text.AppendLine();
            text.AppendLine("Stack trace:");
            text.AppendLine(Truncate(stackTrace, MAX_STACK_TRACE_CHARS));

            List<string> files = new();
            List<(string path, int line)> frames = GetSourceFrames(stackTrace, excludedFolders);
            bool wroteHeader = false;
            foreach ((string path, int line) in frames)
            {
                string[] lines = readLines(path);
                if (lines == null || line < 1 || line > lines.Length)
                    continue;

                if (!wroteHeader)
                {
                    text.AppendLine();
                    text.AppendLine($"Source of the project frames, {CONTEXT_LINES} lines around each; " +
                                    "\">\" marks the frame's line:");
                    wroteHeader = true;
                }

                AppendSnippet(text, path, line, lines);
                if (!files.Contains(path))
                    files.Add(path);
            }

            return new ExceptionPayload(text.ToString().TrimEnd() + "\n", files);
        }

        // The frames in Assets/, in stack order, once each, at most MAX_SOURCE_FRAMES.
        internal static List<(string path, int line)> GetSourceFrames(string stackTrace,
            IReadOnlyList<string> excludedFolders)
        {
            List<(string, int)> frames = new();
            if (string.IsNullOrEmpty(stackTrace))
                return frames;

            foreach (string frame in stackTrace.Split('\n'))
            {
                if (!StackTraceParser.TryParseFrameLocation(frame, out string path, out int line))
                    continue;

                path = NormalizePath(path);
                if (!path.StartsWith(ASSETS_PREFIX, StringComparison.Ordinal) || path.Contains("/../") ||
                    IsExcluded(path, excludedFolders) || frames.Contains((path, line)))
                    continue;

                frames.Add((path, line));
                if (frames.Count == MAX_SOURCE_FRAMES)
                    break;
            }

            return frames;
        }

        internal static bool IsExcluded(string path, IReadOnlyList<string> excludedFolders)
        {
            if (excludedFolders == null)
                return false;

            foreach (string folder in excludedFolders)
            {
                string prefix = NormalizePath(folder).TrimEnd('/');
                if (prefix.Length > 0 && path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        // "Assets/A, Assets/B" or one per line.
        internal static List<string> ParseFolderList(string folders)
        {
            List<string> result = new();
            if (string.IsNullOrEmpty(folders))
                return result;

            foreach (string folder in folders.Split(',', ';', '\n'))
            {
                string trimmed = NormalizePath(folder.Trim()).TrimEnd('/');
                if (trimmed.Length > 0 && !result.Contains(trimmed))
                    result.Add(trimmed);
            }

            return result;
        }

        private static void AppendSnippet(StringBuilder text, string path, int line, string[] lines)
        {
            int first = Math.Max(1, line - CONTEXT_LINES);
            int last = Math.Min(lines.Length, line + CONTEXT_LINES);
            int width = last.ToString().Length;
            text.AppendLine();
            text.AppendLine($"--- {path}:{line} ---");
            for (int i = first; i <= last; i++)
            {
                text.Append(i == line ? "> " : "  ");
                text.Append(i.ToString().PadLeft(width)).Append(" | ");
                text.AppendLine(lines[i - 1].TrimEnd());
            }
        }

        private static string NormalizePath(string path)
        {
            path = path.Replace('\\', '/');
            return path.StartsWith("./", StringComparison.Ordinal) ? path.Substring(2) : path;
        }

        private static string Truncate(string value, int maxChars)
        {
            value = (value ?? string.Empty).TrimEnd();
            return value.Length <= maxChars ? value : value.Substring(0, maxChars) + "\n[truncated]";
        }
    }
}
#endif
