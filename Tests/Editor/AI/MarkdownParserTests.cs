#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;

namespace EnhancedConsole.Editor.AI.Tests
{
    public class MarkdownParserTests
    {
        private const string ANSWER =
            "**Probable cause:** `OnSceneStartAsync` throws\na placeholder.\n\n" +
            "**Suggested fix:** delete it:\n\n" +
            "```csharp\nprotected override async Task OnSceneStartAsync()\n{\n    await SetRootAsync(\"ShopMain\");\n}\n```\n\n" +
            "- first\n* second\n2. third\n";

        [Test]
        public void Answer_IsSplitIntoParagraphsCodeAndListItems()
        {
            List<MarkdownBlock> blocks = MarkdownParser.Parse(ANSWER);

            Assert.AreEqual(new[]
            {
                MarkdownBlockKind.Paragraph, MarkdownBlockKind.Paragraph, MarkdownBlockKind.Code,
                MarkdownBlockKind.ListItem, MarkdownBlockKind.ListItem, MarkdownBlockKind.ListItem
            }, blocks.ConvertAll(b => b.Kind));
            Assert.AreEqual("**Probable cause:** `OnSceneStartAsync` throws a placeholder.", blocks[0].Text);
        }

        [Test]
        public void CodeBlock_KeepsItsLinesIndentationAndLanguage()
        {
            MarkdownBlock code = MarkdownParser.Parse(ANSWER)[2];

            Assert.AreEqual("csharp", code.Language);
            Assert.AreEqual(
                "protected override async Task OnSceneStartAsync()\n{\n    await SetRootAsync(\"ShopMain\");\n}",
                code.Text);
        }

        [Test]
        public void UnclosedCodeBlock_WhileStreaming_IsStillCode()
        {
            List<MarkdownBlock> blocks = MarkdownParser.Parse("Fix:\n\n```csharp\nint x = 1;\n**not bold**");

            Assert.AreEqual(MarkdownBlockKind.Code, blocks[1].Kind);
            Assert.AreEqual("int x = 1;\n**not bold**", blocks[1].Text);
        }

        [Test]
        public void ListItems_HaveBulletsOrNumbers()
        {
            List<MarkdownBlock> blocks = MarkdownParser.Parse(ANSWER);

            Assert.AreEqual("•", blocks[3].Marker);
            Assert.AreEqual("•", blocks[4].Marker);
            Assert.AreEqual("2.", blocks[5].Marker);
            Assert.AreEqual("third", blocks[5].Text);
        }

        [Test]
        public void Heading_IsItsText()
        {
            MarkdownBlock heading = MarkdownParser.Parse("## Probable cause ##")[0];

            Assert.AreEqual(MarkdownBlockKind.Heading, heading.Kind);
            Assert.AreEqual("Probable cause", heading.Text);
        }

        [Test]
        public void Inline_BoldItalicAndCodeBecomeRichText()
        {
            string rich = MarkdownParser.ToRichText("**Fix:** call `Init()` *first*", "#ffcc00");

            Assert.AreEqual("<b>Fix:</b> call <color=#ffcc00>Init()</color> <i>first</i>", rich);
        }

        [Test]
        public void Inline_CodeIsNotFormattedInside()
        {
            string rich = MarkdownParser.ToRichText("use `a**b**c` and `x * y * z`", "#fff");

            Assert.AreEqual("use <color=#fff>a**b**c</color> and <color=#fff>x * y * z</color>", rich);
        }

        [Test]
        public void Inline_LoneAsterisksStayAsTheyAre()
        {
            Assert.AreEqual("2 * 3 = 6", MarkdownParser.ToRichText("2 * 3 = 6", "#fff"));
        }
    }
}
#endif
