#if UNITY_EDITOR
using System.Collections.Generic;
using EnhancedConsole.Editor.Window;
using UnityEditor;
using UnityEngine;

namespace EnhancedConsole.Editor.AI
{
    /// <summary>
    /// Draws an answer's Markdown with GUILayout: paragraphs and lists as rich text, headings in bold, and code
    /// blocks in the console's monospace font on a darker background, selectable and with their own Copy button.
    /// Parsing happens once per change of the text, not on every GUI event.
    /// </summary>
    internal sealed class MarkdownView
    {
        private const float LIST_INDENT = 14f;
        private const float MARKER_WIDTH = 18f;
        private const float BLOCK_SPACING = 6f;
        private const float CODE_PADDING = 8f;

        private string parsedText;
        private List<MarkdownBlock> blocks = new();
        private readonly List<string> richTexts = new();
        private GUIStyle paragraphStyle;
        private GUIStyle headingStyle;
        private GUIStyle codeStyle;
        private GUIStyle codeLabelStyle;
        private GUIStyle codeBoxStyle;
        private string codeColor;

        public void Draw(string text, float width)
        {
            EnsureStyles();
            Parse(text);
            for (int i = 0; i < blocks.Count; i++)
            {
                if (i > 0)
                    GUILayout.Space(BLOCK_SPACING);

                DrawBlock(blocks[i], richTexts[i], width);
            }
        }

        private void Parse(string text)
        {
            if (text == parsedText)
                return;

            parsedText = text;
            blocks = MarkdownParser.Parse(text);
            richTexts.Clear();
            foreach (MarkdownBlock block in blocks)
                richTexts.Add(block.Kind == MarkdownBlockKind.Code ? null : MarkdownParser.ToRichText(block.Text, codeColor));
        }

        private void DrawBlock(MarkdownBlock block, string richText, float width)
        {
            switch (block.Kind)
            {
                case MarkdownBlockKind.Heading:
                    GUILayout.Label(richText, headingStyle, GUILayout.Width(width));
                    break;
                case MarkdownBlockKind.ListItem:
                    DrawListItem(block.Marker, richText, width);
                    break;
                case MarkdownBlockKind.Code:
                    DrawCode(block, width);
                    break;
                default:
                    GUILayout.Label(richText, paragraphStyle, GUILayout.Width(width));
                    break;
            }
        }

        private void DrawListItem(string marker, string richText, float width)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(LIST_INDENT);
                GUILayout.Label(marker, paragraphStyle, GUILayout.Width(MARKER_WIDTH));
                GUILayout.Label(richText, paragraphStyle, GUILayout.Width(width - LIST_INDENT - MARKER_WIDTH));
            }
        }

        private void DrawCode(MarkdownBlock block, float width)
        {
            using (new EditorGUILayout.VerticalScope(codeBoxStyle, GUILayout.Width(width)))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(string.IsNullOrEmpty(block.Language) ? "code" : block.Language, codeLabelStyle);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Copy", EditorStyles.miniButton))
                        EditorGUIUtility.systemCopyBuffer = block.Text;
                }

                float codeWidth = width - CODE_PADDING * 2f;
                float height = codeStyle.CalcHeight(new GUIContent(block.Text), codeWidth);
                EditorGUILayout.SelectableLabel(block.Text, codeStyle, GUILayout.Width(codeWidth),
                    GUILayout.Height(height));
            }
        }

        private void EnsureStyles()
        {
            if (paragraphStyle != null)
                return;

            bool dark = EditorGUIUtility.isProSkin;
            codeColor = dark ? "#D7BA7D" : "#8A4B08";
            paragraphStyle = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = true };
            headingStyle = new GUIStyle(paragraphStyle) { fontStyle = FontStyle.Bold, fontSize = paragraphStyle.fontSize + 1 };
            codeStyle = new GUIStyle(EditorStyles.label)
            {
                wordWrap = true,
                richText = false,
                font = ConsoleStyles.GetMonospaceFont(),
                fontSize = 12
            };
            codeLabelStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.6f, 0.6f, 0.6f) } };
            codeBoxStyle = new GUIStyle
            {
                padding = new RectOffset((int)CODE_PADDING, (int)CODE_PADDING, 4, 6),
                normal = { background = MakeTexture(dark ? new Color(0.16f, 0.16f, 0.16f) : new Color(0.93f, 0.93f, 0.93f)) }
            };
        }

        private static Texture2D MakeTexture(Color color)
        {
            Texture2D texture = new(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            return texture;
        }
    }
}
#endif
