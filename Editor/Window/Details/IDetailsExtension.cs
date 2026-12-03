#if UNITY_EDITOR
using UnityEngine;

namespace EnhancedConsole.Editor.Window.Details
{
    /// <summary>
    /// Adds controls to the details panel's header and can show its own content in place of the stack trace.
    /// The optional AI assembly registers one when the AI Providers package is installed, so the console itself
    /// doesn't depend on it.
    /// </summary>
    internal interface IDetailsExtension
    {
        /// <summary>Draws controls at the right end of the header and returns the width they used.</summary>
        float DrawHeaderControls(Rect headerRect, LogEntry log, ConsoleContext context);

        /// <summary>True when the panel shows this extension's content for the log instead of its stack trace.</summary>
        bool ShowsBody(LogEntry log);

        /// <summary>The header label while <see cref="ShowsBody"/> is true.</summary>
        string BodyTitle { get; }

        void DrawBody(Rect bodyRect, LogEntry log, ConsoleContext context);
    }

    internal static class DetailsExtensions
    {
        public static IDetailsExtension Current { get; set; }
    }
}
#endif
