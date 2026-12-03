#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIProviders.Editor;
using NUnit.Framework;
using UnityEngine;

namespace EnhancedConsole.Editor.AI.Tests
{
    public class ExceptionExplainerTests
    {
        private FakeProvider provider;
        private MemoryStore store;
        private ExceptionExplainer explainer;
        private ExceptionPayload payload;

        [SetUp]
        public void SetUp()
        {
            provider = new FakeProvider();
            store = new MemoryStore();
            explainer = new ExceptionExplainer(() => provider, store);
            payload = ExceptionPayloadBuilder.Build("NullReferenceException", "A () (at Assets/A.cs:1)\n", "6000",
                null, _ => null);
        }

        private static Explanation Run(Task<Explanation> task)
        {
            Assert.IsTrue(task.IsCompleted, "The task should have finished.");
            return task.GetAwaiter().GetResult();
        }

        [Test]
        public void Explain_StreamsTheAnswerAndReportsEachPiece()
        {
            provider.Deltas = new[] { "Probable ", "cause: ", "x is null." };
            int changes = 0;

            Explanation explanation = Run(explainer.ExplainAsync(payload, () => changes++));

            Assert.AreEqual(ExplanationStatus.Done, explanation.Status);
            Assert.AreEqual("Probable cause: x is null.", explanation.Text);
            Assert.AreEqual("claude-test", explanation.Model);
            Assert.AreEqual(4, changes, "Three pieces and the end.");
            Assert.IsNull(explanation.Problem);
        }

        [Test]
        public void Explain_SendsThePayloadWithTheSystemPrompt()
        {
            Run(explainer.ExplainAsync(payload, null));

            AiRequest request = provider.Requests[0];
            Assert.AreEqual(ExceptionExplainer.SYSTEM_PROMPT, request.System);
            Assert.AreEqual(payload.Text, request.Messages[0].Text);
            Assert.AreEqual(ExceptionExplainer.MAX_TOKENS, request.MaxTokens);
        }

        [Test]
        public void FinishedAnswer_IsCachedAndNotPaidForTwice()
        {
            Run(explainer.ExplainAsync(payload, null));
            Explanation again = Run(explainer.ExplainAsync(payload, null));

            Assert.AreEqual(1, provider.Requests.Count);
            Assert.AreEqual(ExplanationStatus.Done, again.Status);
            Assert.IsTrue(store.TryGet(payload.CacheKey, out _));
        }

        [Test]
        public void CachedAnswer_SurvivesANewExplainer()
        {
            Run(explainer.ExplainAsync(payload, null));
            ExceptionExplainer reloaded = new(() => provider, store);

            Explanation explanation = reloaded.Find(payload.CacheKey);

            Assert.IsTrue(explanation.FromCache);
            Assert.AreEqual("OK", explanation.Text);
            Assert.AreEqual(1, provider.Requests.Count);
        }

        [Test]
        public void FailedAnswer_IsNotCachedAndIsRetriedNextTime()
        {
            provider.Response = new AiResponse("", AiStopReason.Error,
                error: new AiError(AiErrorKind.RateLimited, "Slow down", 429));

            Explanation failed = Run(explainer.ExplainAsync(payload, null));
            provider.Response = null;
            Explanation retried = Run(explainer.ExplainAsync(payload, null));

            Assert.AreEqual(ExplanationStatus.Failed, failed.Status);
            StringAssert.Contains("RateLimited", failed.Problem);
            Assert.AreEqual(ExplanationStatus.Done, retried.Status);
            Assert.AreEqual(2, provider.Requests.Count);
        }

        [Test]
        public void CutShortAnswer_IsShownButNotCached()
        {
            provider.Response = new AiResponse("Partial", AiStopReason.MaxTokens);

            Explanation explanation = Run(explainer.ExplainAsync(payload, null));

            Assert.AreEqual(ExplanationStatus.Done, explanation.Status);
            Assert.IsNotNull(explanation.Problem);
            Assert.IsFalse(store.TryGet(payload.CacheKey, out _));
        }

        [Test]
        public void Refusal_IsAFailure()
        {
            provider.Response = new AiResponse("", AiStopReason.Refusal);

            Assert.AreEqual(ExplanationStatus.Failed, Run(explainer.ExplainAsync(payload, null)).Status);
        }

        [Test]
        public void Regenerate_AsksAgainAndReplacesTheCache()
        {
            Run(explainer.ExplainAsync(payload, null));
            provider.Deltas = new[] { "Second" };

            Explanation explanation = Run(explainer.RegenerateAsync(payload, null));

            Assert.AreEqual(2, provider.Requests.Count);
            Assert.AreEqual("Second", explanation.Text);
            store.TryGet(payload.CacheKey, out string cached);
            Assert.AreEqual("Second", cached);
        }

        // Under Unity's synchronization context the awaits would resume on a later Editor update, which the Test
        // Runner doesn't guarantee within a few frames. Without one, they resume inside Cancel.
        [Test]
        public void Cancel_StopsTheRequest()
        {
            SynchronizationContext unityContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                provider.WaitForCancel = true;

                Task<Explanation> task = explainer.ExplainAsync(payload, null);
                Assert.AreEqual(ExplanationStatus.Streaming, explainer.Find(payload.CacheKey).Status);
                explainer.Cancel(payload.CacheKey);

                Explanation explanation = Run(task);
                Assert.AreEqual(ExplanationStatus.Cancelled, explanation.Status);
                Assert.AreEqual("Partial", explanation.Text);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(unityContext);
            }
        }

        [Test]
        public void ExplainWhileStreaming_DoesNotSendASecondRequest()
        {
            provider.WaitForCancel = true;

            explainer.ExplainAsync(payload, null);
            explainer.ExplainAsync(payload, null);
            explainer.Cancel(payload.CacheKey);

            Assert.AreEqual(1, provider.Requests.Count);
        }

        [Test]
        public void ClearAll_ForgetsSavedAnswersSoTheNextOneIsSent()
        {
            Run(explainer.ExplainAsync(payload, null));

            explainer.ClearAll();
            Explanation found = explainer.Find(payload.CacheKey);
            Run(explainer.ExplainAsync(payload, null));

            Assert.IsNull(found);
            Assert.AreEqual(2, provider.Requests.Count);
        }

        [Test]
        public void SourceLinks_FindProjectLocationsOnce()
        {
            List<(string path, int line)> links = SourceLinks.Find(
                "Responsible frame: Assets/Scripts/Player.cs:42 (Move). See also `Assets/A b/C.cs:7` and " +
                "Assets/Scripts/Player.cs:42 again; Packages/x/Y.cs:3 is not a project file.");

            CollectionAssert.AreEqual(new[] { ("Assets/Scripts/Player.cs", 42) }, links);
        }

        [Test]
        public void OnlyEditorExceptions_CanBeExplained()
        {
            LogEntry exception = new() { type = LogType.Exception, stackTrace = "A () (at Assets/A.cs:1)" };
            LogEntry error = new() { type = LogType.Error, stackTrace = "A () (at Assets/A.cs:1)" };
            LogEntry compiler = new() { type = LogType.Exception, stackTrace = "x", compilerAssembly = "A.dll" };
            LogEntry noStackTrace = new() { type = LogType.Exception };

            Assert.IsTrue(ExplainDetailsExtension.CanExplain(exception));
            Assert.IsFalse(ExplainDetailsExtension.CanExplain(error));
            Assert.IsFalse(ExplainDetailsExtension.CanExplain(compiler));
            Assert.IsFalse(ExplainDetailsExtension.CanExplain(noStackTrace));
        }

        private sealed class FakeProvider : IAiProvider
        {
            public readonly List<AiRequest> Requests = new();
            public string[] Deltas = { "OK" };
            public AiResponse Response;
            public bool WaitForCancel;

            public AiProviderId Id => AiProviderId.Anthropic;
            public string DefaultModel => "claude-test";

            public async Task<AiResponse> StreamAsync(AiRequest request, Action<string> onTextDelta = null,
                CancellationToken cancellationToken = default)
            {
                Requests.Add(request);
                if (WaitForCancel)
                {
                    onTextDelta?.Invoke("Partial");
                    TaskCompletionSource<bool> cancelled = new();
                    using (cancellationToken.Register(() => cancelled.TrySetResult(true)))
                        await cancelled.Task;
                    return new AiResponse("Partial", AiStopReason.Cancelled);
                }

                if (Response != null)
                    return Response;

                foreach (string delta in Deltas)
                    onTextDelta?.Invoke(delta);

                return new AiResponse(string.Concat(Deltas), AiStopReason.Completed, "claude-test",
                    new AiUsage(10, 5, 0));
            }
        }

        private sealed class MemoryStore : IExplanationStore
        {
            private readonly Dictionary<string, string> values = new();

            public bool TryGet(string key, out string text) => values.TryGetValue(key, out text);
            public void Set(string key, string text) => values[key] = text;
            public void Remove(string key) => values.Remove(key);
            public void Clear() => values.Clear();
        }
    }
}
#endif
