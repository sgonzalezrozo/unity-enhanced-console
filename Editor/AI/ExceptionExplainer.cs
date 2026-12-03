#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIProviders.Editor;

namespace EnhancedConsole.Editor.AI
{
    internal enum ExplanationStatus
    {
        Streaming,
        Done,
        Failed,
        Cancelled
    }

    /// <summary>One exception's explanation, filled in while the answer streams.</summary>
    internal sealed class Explanation
    {
        public Explanation(string cacheKey)
        {
            CacheKey = cacheKey;
        }

        public string CacheKey { get; }
        public string Text { get; internal set; } = string.Empty;
        public ExplanationStatus Status { get; internal set; }

        /// <summary>Why the request failed or stopped early; null when it finished.</summary>
        public string Problem { get; internal set; }

        public string Model { get; internal set; }
        public AiUsage Usage { get; internal set; }

        /// <summary>True when it came from the cache, so nothing was sent.</summary>
        public bool FromCache { get; internal set; }

        internal CancellationTokenSource Cancellation { get; set; }
    }

    /// <summary>Keeps finished explanations. The console uses SessionState, which survives script reloads.</summary>
    internal interface IExplanationStore
    {
        bool TryGet(string key, out string text);
        void Set(string key, string text);
        void Remove(string key);
        void Clear();
    }

    /// <summary>
    /// Sends an exception's payload to the provider chosen in Preferences > AI Providers and streams the answer
    /// into an <see cref="Explanation"/>. A finished explanation is cached by the payload's key, so explaining the
    /// same exception again, with the same source, costs nothing.
    /// </summary>
    internal sealed class ExceptionExplainer
    {
        public const int MAX_TOKENS = 2048;

        public const string SYSTEM_PROMPT =
            "You are a senior Unity engineer. A developer asks you to explain an exception from the Unity Editor " +
            "console. You get the exception message, its stack trace and the project source around each frame " +
            "in Assets/.\n\n" +
            "Answer in Markdown, without headings or tables, in exactly three short sections, each starting with " +
            "its title in bold:\n" +
            "**Probable cause:** what went wrong and why, in two to four sentences.\n" +
            "**Responsible frame:** the frame in the project's code where the bug is, written as path:line exactly " +
            "as in the stack trace (for example Assets/Scripts/Player.cs:42), and one sentence on why.\n" +
            "**Suggested fix:** what to change. Put code in a fenced ```csharp block when it helps.\n\n" +
            "Use `backticks` for identifiers. Stay under 250 words. Use only the code you were shown; if it isn't " +
            "enough to be sure, say what to check.";

        private readonly Func<IAiProvider> createProvider;
        private readonly IExplanationStore store;
        private readonly Dictionary<string, Explanation> explanations = new();

        public ExceptionExplainer(Func<IAiProvider> providerFactory, IExplanationStore explanationStore)
        {
            createProvider = providerFactory;
            store = explanationStore;
        }

        /// <summary>The explanation for this payload: in progress, finished or cached. Null when there's none.</summary>
        public Explanation Find(string cacheKey)
        {
            if (explanations.TryGetValue(cacheKey, out Explanation explanation))
                return explanation;

            if (!store.TryGet(cacheKey, out string text))
                return null;

            explanation = new Explanation(cacheKey) { Text = text, Status = ExplanationStatus.Done, FromCache = true };
            explanations[cacheKey] = explanation;
            return explanation;
        }

        /// <summary>
        /// Starts explaining unless an explanation is already running or cached. onChanged is called for every
        /// piece of text and once at the end, on the caller's thread when awaited from the main thread.
        /// </summary>
        public Task<Explanation> ExplainAsync(ExceptionPayload payload, Action onChanged)
        {
            Explanation existing = Find(payload.CacheKey);
            if (existing != null && existing.Status is ExplanationStatus.Streaming or ExplanationStatus.Done)
                return Task.FromResult(existing);

            return RunAsync(payload, onChanged);
        }

        /// <summary>Forgets the cached answer and asks again.</summary>
        public Task<Explanation> RegenerateAsync(ExceptionPayload payload, Action onChanged)
        {
            Cancel(payload.CacheKey);
            explanations.Remove(payload.CacheKey);
            store.Remove(payload.CacheKey);
            return RunAsync(payload, onChanged);
        }

        /// <summary>Stops every running request and forgets every explanation, saved ones included.</summary>
        public void ClearAll()
        {
            foreach (Explanation explanation in explanations.Values)
                explanation.Cancellation?.Cancel();

            explanations.Clear();
            store.Clear();
        }

        public void Cancel(string cacheKey)
        {
            if (explanations.TryGetValue(cacheKey, out Explanation explanation))
                explanation.Cancellation?.Cancel();
        }

        private async Task<Explanation> RunAsync(ExceptionPayload payload, Action onChanged)
        {
            Explanation explanation = new(payload.CacheKey) { Status = ExplanationStatus.Streaming };
            explanations[payload.CacheKey] = explanation;
            using CancellationTokenSource cancellation = new();
            explanation.Cancellation = cancellation;

            AiRequest request = AiRequest.FromUser(payload.Text, SYSTEM_PROMPT);
            request.MaxTokens = MAX_TOKENS;
            request.CacheSystemPrompt = true;

            AiResponse response = await createProvider().StreamAsync(request, delta =>
            {
                explanation.Text += delta;
                onChanged?.Invoke();
            }, cancellation.Token);

            explanation.Cancellation = null;
            Finish(explanation, response);
            onChanged?.Invoke();
            return explanation;
        }

        private void Finish(Explanation explanation, AiResponse response)
        {
            explanation.Text = response.Text;
            explanation.Model = response.Model;
            explanation.Usage = response.Usage;
            switch (response.StopReason)
            {
                case AiStopReason.Completed:
                    explanation.Status = ExplanationStatus.Done;
                    store.Set(explanation.CacheKey, response.Text);
                    break;
                case AiStopReason.MaxTokens:
                    explanation.Status = ExplanationStatus.Done;
                    explanation.Problem = "The answer reached its length limit and is cut short.";
                    break;
                case AiStopReason.Refusal:
                    explanation.Status = ExplanationStatus.Failed;
                    explanation.Problem = "The model declined to answer.";
                    break;
                case AiStopReason.Cancelled:
                    explanation.Status = ExplanationStatus.Cancelled;
                    explanation.Problem = "Stopped.";
                    break;
                default:
                    explanation.Status = ExplanationStatus.Failed;
                    explanation.Problem = response.Error?.ToString() ?? "The request failed.";
                    break;
            }
        }
    }
}
#endif
