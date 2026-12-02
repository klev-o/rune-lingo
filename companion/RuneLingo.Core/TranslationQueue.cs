namespace RuneLingo.Core;

public sealed class TranslationQueue(ITranslator translator, Func<int>? glossaryRevision = null)
{
    private const int AutomaticLimit = 32;
    private const int CacheLimit = 512;
    private readonly object gate = new();
    private readonly Queue<Job> manual = [];
    private readonly LinkedList<Job> automatic = [];
    private readonly Dictionary<Request, string> cache = [];
    private readonly Queue<Request> cachedOrder = [];
    private CancellationTokenSource? activeAutomatic;
    private bool interrupted;
    private bool running;

    public async Task<string> TranslateAsync(string text, string language, string model, bool priority, CancellationToken token,
        TranslationVoice voice = TranslationVoice.Neutral)
    {
        token.ThrowIfCancellationRequested();
        var request = new Request(text, language, model, glossaryRevision?.Invoke() ?? 0, voice);
        var job = new Job(request, priority, token);
        using var registration = token.Register(() => job.Result.TrySetCanceled(token));
        lock (gate)
        {
            if (cache.TryGetValue(request, out var translated))
                return translated;
            if (priority)
            {
                manual.Enqueue(job);
                if (activeAutomatic is not null && !interrupted)
                {
                    interrupted = true;
                    activeAutomatic.Cancel();
                }
            }
            else
            {
                if (automatic.Count >= AutomaticLimit)
                {
                    var dropped = automatic.First!.Value;
                    automatic.RemoveFirst();
                    dropped.Result.TrySetException(new TranslationDiscardedException());
                }
                automatic.AddLast(job);
            }
            if (!running)
            {
                running = true;
                _ = Task.Run(RunAsync);
            }
        }

        return await job.Result.Task.ConfigureAwait(false);
    }

    private async Task RunAsync()
    {
        while (true)
        {
            Job job;
            CancellationTokenSource attempt;
            lock (gate)
            {
                if (manual.TryDequeue(out var next))
                    job = next;
                else if (automatic.First is { } first)
                {
                    job = first.Value;
                    automatic.RemoveFirst();
                }
                else
                {
                    running = false;
                    return;
                }
                if (job.Result.Task.IsCompleted)
                    continue;
                if (cache.TryGetValue(job.Request, out var cached))
                {
                    job.Result.TrySetResult(cached);
                    continue;
                }
                attempt = CancellationTokenSource.CreateLinkedTokenSource(job.Token);
                if (!job.Priority)
                {
                    interrupted = false;
                    activeAutomatic = attempt;
                }
            }

            string? result = null;
            Exception? failure = null;
            try
            {
                var request = job.Request;
                result = await translator.TranslateAsync(request.Text, request.Language, request.Model, request.Voice, attempt.Token)
                    .ConfigureAwait(false);
            }
            catch (Exception error)
            {
                failure = error;
            }

            lock (gate)
            {
                var preempted = activeAutomatic == attempt && interrupted;
                activeAutomatic = null;
                attempt.Dispose();

                if (job.Token.IsCancellationRequested)
                    job.Result.TrySetCanceled(job.Token);
                else if (result is not null)
                {
                    cache.Add(job.Request, result);
                    cachedOrder.Enqueue(job.Request);
                    if (cachedOrder.Count > CacheLimit)
                        cache.Remove(cachedOrder.Dequeue());
                    job.Result.TrySetResult(result);
                }
                else if (preempted && failure is OperationCanceledException && automatic.Count < AutomaticLimit)
                    automatic.AddFirst(job);
                else
                    job.Result.TrySetException(preempted
                        ? new TranslationDiscardedException()
                        : failure ?? new InvalidDataException("No translation was returned."));
            }
        }
    }

    private sealed record Request(string Text, string Language, string Model, int GlossaryRevision, TranslationVoice Voice);

    private sealed record Job(Request Request, bool Priority, CancellationToken Token)
    {
        public TaskCompletionSource<string> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

public sealed class TranslationDiscardedException : Exception;
