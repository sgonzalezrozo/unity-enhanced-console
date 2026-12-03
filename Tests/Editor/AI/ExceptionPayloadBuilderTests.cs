#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace EnhancedConsole.Editor.AI.Tests
{
    public class ExceptionPayloadBuilderTests
    {
        private const string MESSAGE = "NullReferenceException: Object reference not set to an instance of an object";

        private const string STACK_TRACE =
            "Game.Player.Move () (at Assets/Scripts/Player.cs:40)\n" +
            "Game.Player.Update () (at Assets/Scripts/Player.cs:20)\n" +
            "Vendor.Lib.Call () (at ./Packages/com.vendor.lib/Runtime/Lib.cs:10)\n" +
            "Secret.Key.Read () (at Assets/Secrets/Key.cs:5)\n" +
            "UnityEngine.Debug:LogException(Exception)\n";

        private static string[] Lines(int count) =>
            Enumerable.Range(1, count).Select(i => $"line {i}").ToArray();

        private static Dictionary<string, string[]> Files() => new()
        {
            ["Assets/Scripts/Player.cs"] = Lines(100),
            ["Assets/Secrets/Key.cs"] = Lines(10),
            ["Packages/com.vendor.lib/Runtime/Lib.cs"] = Lines(20)
        };

        private static ExceptionPayload Build(IReadOnlyList<string> excluded = null,
            Dictionary<string, string[]> files = null, string stackTrace = STACK_TRACE)
        {
            files ??= Files();
            List<string> read = new();
            ExceptionPayload payload = ExceptionPayloadBuilder.Build(MESSAGE, stackTrace, "6000.3.16f1", excluded,
                path =>
                {
                    read.Add(path);
                    return files.TryGetValue(path, out string[] lines) ? lines : null;
                });
            LastRead = read;
            return payload;
        }

        private static List<string> LastRead { get; set; }

        [Test]
        public void Payload_HasVersionMessageAndStackTrace()
        {
            ExceptionPayload payload = Build();

            StringAssert.Contains("Unity version: 6000.3.16f1", payload.Text);
            StringAssert.Contains(MESSAGE, payload.Text);
            StringAssert.Contains("Game.Player.Move () (at Assets/Scripts/Player.cs:40)", payload.Text);
        }

        [Test]
        public void OnlyAssetsFramesAreRead()
        {
            Build();

            CollectionAssert.AreEquivalent(new[] { "Assets/Scripts/Player.cs", "Assets/Scripts/Player.cs",
                "Assets/Secrets/Key.cs" }, LastRead);
        }

        [Test]
        public void Snippet_HasFifteenLinesAroundTheFrameAndMarksIt()
        {
            string snippet = Snippet(Build().Text, "Assets/Scripts/Player.cs:40");

            StringAssert.Contains("> 40 | line 40\n", snippet);
            StringAssert.StartsWith("  25 | line 25\n", snippet);
            StringAssert.EndsWith("  55 | line 55\n", snippet);
            Assert.AreEqual(31, snippet.Split('\n').Length - 1);
        }

        // The lines between a snippet's header and the next header.
        private static string Snippet(string text, string location)
        {
            string header = $"--- {location} ---\n";
            int start = text.IndexOf(header, StringComparison.Ordinal);
            Assert.GreaterOrEqual(start, 0, $"No snippet for {location}");
            start += header.Length;
            int end = text.IndexOf("\n--- ", start, StringComparison.Ordinal);
            return end < 0 ? text.Substring(start) : text.Substring(start, end - start);
        }

        [Test]
        public void Snippet_IsClampedAtTheFileStart()
        {
            string snippet = Snippet(Build().Text, "Assets/Secrets/Key.cs:5");

            StringAssert.StartsWith("   1 | line 1\n", snippet);
            StringAssert.Contains(">  5 | line 5\n", snippet);
            StringAssert.EndsWith("  10 | line 10\n", snippet);
        }

        [Test]
        public void ExcludedFolder_IsNeitherReadNorSent()
        {
            ExceptionPayload payload = Build(new[] { "Assets/Secrets/" });

            CollectionAssert.DoesNotContain(LastRead, "Assets/Secrets/Key.cs");
            CollectionAssert.AreEqual(new[] { "Assets/Scripts/Player.cs" }, payload.SourceFiles);
            StringAssert.DoesNotContain("--- Assets/Secrets", payload.Text);
        }

        [Test]
        public void ExcludedFolder_MatchesWholeFolderNamesOnly()
        {
            Assert.IsTrue(ExceptionPayloadBuilder.IsExcluded("Assets/Secrets/Key.cs", new[] { "Assets/Secrets" }));
            Assert.IsFalse(ExceptionPayloadBuilder.IsExcluded("Assets/SecretsOld/Key.cs", new[] { "Assets/Secrets" }));
        }

        [Test]
        public void UnreadableFile_IsSkipped()
        {
            Dictionary<string, string[]> files = Files();
            files.Remove("Assets/Scripts/Player.cs");

            ExceptionPayload payload = Build(files: files);

            CollectionAssert.AreEqual(new[] { "Assets/Secrets/Key.cs" }, payload.SourceFiles);
        }

        [Test]
        public void LineOutsideTheFile_IsSkipped()
        {
            ExceptionPayload payload = Build(stackTrace: "A.B () (at Assets/Secrets/Key.cs:500)\n");

            CollectionAssert.IsEmpty(payload.SourceFiles);
            StringAssert.DoesNotContain("Source of the project frames", payload.Text);
        }

        [Test]
        public void SameFrameTwice_IsSentOnce()
        {
            List<(string, int)> frames = ExceptionPayloadBuilder.GetSourceFrames(
                "A () (at Assets/A.cs:1)\nA () (at Assets/A.cs:1)\nB () (at Assets/A.cs:2)\n", null);

            Assert.AreEqual(2, frames.Count);
        }

        [Test]
        public void SourceFrames_AreLimited()
        {
            string stackTrace = string.Concat(Enumerable.Range(1, 20).Select(i => $"F () (at Assets/F{i}.cs:{i})\n"));

            Assert.AreEqual(ExceptionPayloadBuilder.MAX_SOURCE_FRAMES,
                ExceptionPayloadBuilder.GetSourceFrames(stackTrace, null).Count);
        }

        [Test]
        public void PathEscapingAssets_IsIgnored()
        {
            CollectionAssert.IsEmpty(
                ExceptionPayloadBuilder.GetSourceFrames("A () (at Assets/../ProjectSettings/X.cs:1)\n", null));
        }

        [Test]
        public void LongMessage_IsTruncated()
        {
            string message = new('x', ExceptionPayloadBuilder.MAX_MESSAGE_CHARS + 500);

            ExceptionPayload payload = ExceptionPayloadBuilder.Build(message, "", "6000", null, _ => null);

            StringAssert.Contains("[truncated]", payload.Text);
            Assert.Less(payload.Text.Length, ExceptionPayloadBuilder.MAX_MESSAGE_CHARS + 200);
        }

        [Test]
        public void CacheKey_IsTheSameForTheSameInputAndChangesWithTheSource()
        {
            string first = Build().CacheKey;
            string again = Build().CacheKey;
            Dictionary<string, string[]> edited = Files();
            edited["Assets/Scripts/Player.cs"] = Lines(100).Select(l => l + " edited").ToArray();

            Assert.AreEqual(first, again);
            Assert.AreNotEqual(first, Build(files: edited).CacheKey);
        }

        [Test]
        public void FolderList_AcceptsCommasSemicolonsAndNewLines()
        {
            CollectionAssert.AreEqual(new[] { "Assets/A", "Assets/B", "Assets/C" },
                ExceptionPayloadBuilder.ParseFolderList(" Assets/A/, Assets\\B;\nAssets/C, Assets/A"));
        }
    }
}
#endif
