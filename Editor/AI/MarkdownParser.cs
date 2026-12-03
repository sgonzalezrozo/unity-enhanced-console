#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace EnhancedConsole.Editor.AI
{
    internal enum MarkdownBlockKind
    {
        Paragraph,
        Heading,
        ListItem,
        Code
    }

    internal readonly struct MarkdownBlock
    {
        public MarkdownBlock(MarkdownBlockKind kind, string text, string marker = null, string language = null)
        {
            Kind = kind;
            Text = text;
            Marker = marker;
            Language = language;
        }

        public MarkdownBlockKind Kind { get; }

        /// <summary>The block's text: inline Markdown, or the raw code of a code block.</summary>
        public string Text { get; }

        /// <summary>A list item's bullet ("•") or number ("2.").</summary>
        public string Marker { get; }

        /// <summary>A code block's language, such as "csharp"; empty when the fence names none.</summary>
        public string Language { get; }
    }

    /// <summary>
    /// The small part of Markdown the answers use: paragraphs, headings, bullet and numbered lists, fenced code
    /// blocks, and inline bold, italic and code. A code block that isn't closed yet, while the answer streams, is
    /// still a code block.
    /// </summary>
    internal static class MarkdownParser
    {
        private static readonly Regex HEADING = new(@"^\s{0,3}#{1,6}\s+(.*?)\s*#*\s*$");
        private static readonly Regex LIST_ITEM = new(@"^\s*([-*+]|\d{1,3}[.)])\s+(.*)$");
        private static readonly Regex CODE_SPAN = new(@"`([^`\n]+)`");
        private static readonly Regex BOLD = new(@"\*\*(?=\S)(.+?)(?<=\S)\*\*");
        private static readonly Regex ITALIC = new(@"(?<![\*\w])\*(?=[^\s*])([^*\n]+?)(?<=\S)\*(?![\*\w])");

        public static List<MarkdownBlock> Parse(string text)
        {
            List<MarkdownBlock> blocks = new();
            if (string.IsNullOrEmpty(text))
                return blocks;

            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            StringBuilder paragraph = new();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("```"))
                {
                    AddParagraph(blocks, paragraph);
                    i = ReadCode(lines, i, blocks);
                    continue;
                }

                if (trimmed.Length == 0)
                {
                    AddParagraph(blocks, paragraph);
                    continue;
                }

                Match heading = HEADING.Match(line);
                if (heading.Success)
                {
                    AddParagraph(blocks, paragraph);
                    blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, heading.Groups[1].Value));
                    continue;
                }

                Match item = LIST_ITEM.Match(line);
                if (item.Success)
                {
                    AddParagraph(blocks, paragraph);
                    string marker = char.IsDigit(item.Groups[1].Value[0]) ? item.Groups[1].Value.TrimEnd(')', '.') + "." : "•";
                    blocks.Add(new MarkdownBlock(MarkdownBlockKind.ListItem, item.Groups[2].Value.Trim(), marker));
                    continue;
                }

                if (paragraph.Length > 0)
                    paragraph.Append(' ');
                paragraph.Append(line.Trim());
            }

            AddParagraph(blocks, paragraph);
            return blocks;
        }

        /// <summary>
        /// Inline Markdown as Unity rich text: **bold**, *italic* and `code` in codeColor (a "#rrggbb" color).
        /// Text inside code spans is left as it is.
        /// </summary>
        public static string ToRichText(string inline, string codeColor)
        {
            if (string.IsNullOrEmpty(inline))
                return string.Empty;

            StringBuilder result = new();
            int last = 0;
            foreach (Match code in CODE_SPAN.Matches(inline))
            {
                result.Append(FormatEmphasis(inline.Substring(last, code.Index - last)));
                result.Append("<color=").Append(codeColor).Append('>').Append(code.Groups[1].Value).Append("</color>");
                last = code.Index + code.Length;
            }

            result.Append(FormatEmphasis(inline.Substring(last)));
            return result.ToString();
        }

        private static string FormatEmphasis(string text)
        {
            text = BOLD.Replace(text, "<b>$1</b>");
            return ITALIC.Replace(text, "<i>$1</i>");
        }

        // Reads a fenced code block from its opening fence; returns the index of the closing fence or the last line.
        private static int ReadCode(string[] lines, int start, List<MarkdownBlock> blocks)
        {
            string language = lines[start].Trim().TrimStart('`').Trim();
            StringBuilder code = new();
            int i = start + 1;
            for (; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("```"))
                    break;

                if (code.Length > 0)
                    code.Append('\n');
                code.Append(lines[i].TrimEnd());
            }

            blocks.Add(new MarkdownBlock(MarkdownBlockKind.Code, code.ToString(), language: language));
            return i;
        }

        private static void AddParagraph(List<MarkdownBlock> blocks, StringBuilder paragraph)
        {
            if (paragraph.Length == 0)
                return;

            blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, paragraph.ToString()));
            paragraph.Clear();
        }
    }
}
#endif
