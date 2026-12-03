#if UNITY_EDITOR
using AIProviders.Editor;
using UnityEditor;
using UnityEngine;

namespace EnhancedConsole.Editor.AI
{
    /// <summary>
    /// "What was sent": the exact text an explanation sent and the project files it read, plus the folders whose
    /// code is never sent.
    /// </summary>
    internal sealed class ExplainPayloadWindow : EditorWindow
    {
        private static readonly Vector2 MIN_SIZE = new(520, 420);

        private ExceptionPayload payload;
        private string excludedFolders;
        private Vector2 scrollPosition;
        private GUIStyle payloadStyle;

        public static void Open(ExceptionPayload sent)
        {
            ExplainPayloadWindow window = GetWindow<ExplainPayloadWindow>(true, "What was sent", true);
            window.minSize = MIN_SIZE;
            window.payload = sent;
            window.excludedFolders = ExplainSettings.ExcludedFoldersText;
            window.scrollPosition = Vector2.zero;
            window.ShowUtility();
        }

        private void OnGUI()
        {
            // A script reload clears the payload, which isn't serialized.
            if (payload == null)
            {
                Close();
                GUIUtility.ExitGUI();
                return;
            }

            payloadStyle ??= new GUIStyle(EditorStyles.label) { wordWrap = true, richText = false, fontSize = 11 };
            EditorGUILayout.Space(4);
            DrawIntroduction();
            DrawExcludedFolders();
            DrawPayload();
            DrawButtons();
        }

        private void DrawIntroduction()
        {
            string files = payload.SourceFiles.Count == 0
                ? "No project file was included."
                : "Project files included: " + string.Join(", ", payload.SourceFiles) + ".";
            EditorGUILayout.HelpBox(
                $"This exact text was sent to {AiSettings.Provider} over HTTPS. Besides the exception and its " +
                "stack trace, it has the source around each stack frame under Assets/ " +
                $"(±{ExceptionPayloadBuilder.CONTEXT_LINES} lines). Nothing from Packages/, Library/ or " +
                $"other files is read.\n{files}", MessageType.Info);
        }

        private void DrawExcludedFolders()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                excludedFolders = EditorGUILayout.TextField(
                    new GUIContent("Never send", "Folders under Assets/ whose code is never sent, separated by commas, " +
                                                 "for example Assets/Secrets, Assets/ThirdParty. Applies to the " +
                                                 "next request."),
                    excludedFolders);
                bool changed = excludedFolders != ExplainSettings.ExcludedFoldersText;
                using (new EditorGUI.DisabledScope(!changed))
                {
                    if (GUILayout.Button("Apply", GUILayout.Width(60)))
                    {
                        ExplainSettings.ExcludedFoldersText = excludedFolders;
                        GUI.FocusControl(null);
                    }
                }
            }
        }

        private void DrawPayload()
        {
            GUIContent content = new(payload.Text);
            float width = position.width - 30f;
            float height = payloadStyle.CalcHeight(content, width);
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition, EditorStyles.helpBox);
            EditorGUILayout.SelectableLabel(payload.Text, payloadStyle, GUILayout.Height(height));
            EditorGUILayout.EndScrollView();
        }

        private void DrawButtons()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Close", GUILayout.Width(90)))
                    Close();
            }

            EditorGUILayout.Space(6);
        }
    }
}
#endif
