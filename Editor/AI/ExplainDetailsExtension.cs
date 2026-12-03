#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using AIProviders.Editor;
using EnhancedConsole.Editor.Window;
using EnhancedConsole.Editor.Window.Details;
using UnityEditor;
using UnityEngine;

namespace EnhancedConsole.Editor.AI
{
    /// <summary>
    /// The "Explain with AI" button in the details panel, for Editor exceptions only, and the explanation that
    /// replaces the stack trace while it's shown. Registered when the AI Providers package is installed.
    /// Nothing is sent until the button is pressed; "What was sent" shows the exact payload afterwards.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class ExplainDetailsExtension : IDetailsExtension
    {
        private const float BUTTON_MARGIN = 8f;
        private const float BUTTON_HEIGHT = 18f;
        private const float BODY_PADDING = 6f;
        private const float SCROLLBAR_WIDTH = 16f;
        private const string BUTTON_LABEL = "Explain with AI";
        private const string BACK_LABEL = "Stack Trace";

        private readonly ExceptionExplainer explainer =
            new(() => AiClient.CreateProvider(), new SessionStateExplanationStore());

        private LogEntry shownLog;
        private ExceptionPayload shownPayload;
        private string setupProblem;
        private Vector2 scrollPosition;
        private readonly MarkdownView markdownView = new();
        private GUIStyle linkStyle;

        static ExplainDetailsExtension()
        {
            ExplainDetailsExtension extension = new();
            DetailsExtensions.Current = extension;
            AiClient.SavedAnswersCleared += extension.ClearSavedAnswers;
        }

        public string BodyTitle => "AI explanation:";

        public bool ShowsBody(LogEntry log)
        {
            return log != null && log == shownLog;
        }

        public float DrawHeaderControls(Rect headerRect, LogEntry log, ConsoleContext context)
        {
            if (!CanExplain(log))
                return 0f;

            bool showing = ShowsBody(log);
            GUIContent label = new(showing ? BACK_LABEL : BUTTON_LABEL,
                showing ? "Show the stack trace again." : "Ask the AI provider why this exception happened.");
            float width = EditorStyles.miniButton.CalcSize(label).x + 8f;
            Rect buttonRect = new(headerRect.xMax - width - BUTTON_MARGIN,
                headerRect.y + (headerRect.height - BUTTON_HEIGHT) * 0.5f, width, BUTTON_HEIGHT);
            if (GUI.Button(buttonRect, label, EditorStyles.miniButton))
            {
                if (showing)
                    shownLog = null;
                else
                    Show(log);
            }

            return width + BUTTON_MARGIN * 2f;
        }

        public void DrawBody(Rect bodyRect, LogEntry log, ConsoleContext context)
        {
            EnsureStyles(context);
            Rect area = new(bodyRect.x + BODY_PADDING, bodyRect.y + BODY_PADDING,
                bodyRect.width - BODY_PADDING * 2f, bodyRect.height - BODY_PADDING * 2f);
            GUILayout.BeginArea(area);
            try
            {
                if (setupProblem != null)
                    DrawSetupProblem();
                else
                    DrawExplanation(area.width, context);
            }
            finally
            {
                GUILayout.EndArea();
            }
        }

        // Preferences > AI Providers > Clear saved answers. The panel goes back to the stack trace.
        private void ClearSavedAnswers()
        {
            explainer.ClearAll();
            shownLog = null;
            shownPayload = null;
            EnhancedConsoleWindow.RepaintIfOpen();
        }

        // Editor exceptions only: not warnings, errors or compiler messages.
        internal static bool CanExplain(LogEntry log)
        {
            return log != null && log.type == LogType.Exception && !log.IsCompilerMessage &&
                   !string.IsNullOrEmpty(log.stackTrace);
        }

        private void Show(LogEntry log)
        {
            shownLog = log;
            shownPayload = ExplainSettings.BuildPayload(log);
            scrollPosition = Vector2.zero;
            setupProblem = AiClient.IsConfigured(out string reason) ? null : reason;
            if (setupProblem == null)
                Start(shownPayload, regenerate: false);
        }

        // Builds the payload again, so edited code and newly excluded folders are taken into account.
        private void AskAgain()
        {
            shownPayload = ExplainSettings.BuildPayload(shownLog);
            Start(shownPayload, regenerate: true);
        }

        private async void Start(ExceptionPayload payload, bool regenerate)
        {
            try
            {
                if (regenerate)
                    await explainer.RegenerateAsync(payload, EnhancedConsoleWindow.RepaintIfOpen);
                else
                    await explainer.ExplainAsync(payload, EnhancedConsoleWindow.RepaintIfOpen);
            }
            catch (Exception exception)
            {
                // Logged as a warning: an exception here would itself offer "Explain with AI".
                Debug.LogWarning($"[EnhancedConsole] Explain with AI failed: {exception.Message}");
            }
        }

        private void DrawSetupProblem()
        {
            EditorGUILayout.HelpBox($"Explain with AI needs an API key. {setupProblem}", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Open AI Providers settings", GUILayout.ExpandWidth(false)))
                    AiClient.OpenSettings();

                if (GUILayout.Button("Try again", GUILayout.ExpandWidth(false)))
                    Show(shownLog);
            }
        }

        private void DrawExplanation(float width, ConsoleContext context)
        {
            Explanation explanation = explainer.Find(shownPayload.CacheKey);
            if (explanation == null)
                return;

            DrawToolbar(explanation);
            if (explanation.Problem != null)
                EditorGUILayout.HelpBox(explanation.Problem,
                    explanation.Status == ExplanationStatus.Failed ? MessageType.Error : MessageType.Warning);

            DrawSourceLinks(explanation.Text, context);
            DrawText(explanation, width);
        }

        private void DrawToolbar(Explanation explanation)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(GetStatusText(explanation), EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                bool streaming = explanation.Status == ExplanationStatus.Streaming;
                if (streaming && GUILayout.Button("Stop", EditorStyles.miniButton))
                    explainer.Cancel(explanation.CacheKey);

                if (!streaming && GUILayout.Button("Ask again", EditorStyles.miniButton))
                    AskAgain();

                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(explanation.Text)))
                {
                    if (GUILayout.Button("Copy", EditorStyles.miniButton))
                        EditorGUIUtility.systemCopyBuffer = explanation.Text;
                }

                if (GUILayout.Button("What was sent", EditorStyles.miniButton))
                    ExplainPayloadWindow.Open(shownPayload);
            }
        }

        private static string GetStatusText(Explanation explanation)
        {
            return explanation.Status switch
            {
                ExplanationStatus.Streaming => $"Asking {AiSettings.Provider}…",
                ExplanationStatus.Done when explanation.FromCache => "Saved answer: nothing was sent again.",
                ExplanationStatus.Done =>
                    $"{explanation.Model} · {explanation.Usage.InputTokens} in / {explanation.Usage.OutputTokens} out tokens",
                ExplanationStatus.Cancelled => "Stopped.",
                _ => "Failed."
            };
        }

        // The answer names the responsible frame as path:line; each one becomes a link, like the stack trace's.
        private void DrawSourceLinks(string text, ConsoleContext context)
        {
            List<(string path, int line)> links = SourceLinks.Find(text);
            if (links.Count == 0)
                return;

            using (new EditorGUILayout.HorizontalScope())
            {
                foreach ((string path, int line) in links)
                {
                    string openablePath = StackTraceParser.GetOpenablePath(path);
                    if (openablePath == null)
                        continue;

                    GUIContent label = new($"{path}:{line}", "Open in the code editor");
                    Rect rect = GUILayoutUtility.GetRect(label, linkStyle, GUILayout.ExpandWidth(false));
                    EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
                    if (GUI.Button(rect, label, linkStyle))
                        context.Navigator.OpenFile(openablePath, line);
                }

                GUILayout.FlexibleSpace();
            }
        }

        private void DrawText(Explanation explanation, float width)
        {
            string text = explanation.Text.Length > 0 || explanation.Status != ExplanationStatus.Streaming
                ? explanation.Text
                : "Waiting for the answer…";
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            markdownView.Draw(text, width - SCROLLBAR_WIDTH);
            EditorGUILayout.EndScrollView();
        }

        private void EnsureStyles(ConsoleContext context)
        {
            if (linkStyle != null)
                return;

            linkStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                normal = { textColor = context.Colors.TextLink },
                hover = { textColor = context.Colors.TextLinkHover }
            };
        }
    }
}
#endif
