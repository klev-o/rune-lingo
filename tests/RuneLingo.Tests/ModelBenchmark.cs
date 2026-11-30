using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using RuneLingo.Core;

internal static class ModelBenchmark
{
    private static readonly (string Text, string Language)[] Samples =
    [
        ("Can you heal our group?", "Russian"),
        ("LFM one healer for Deadmines, then we're good to pull.", "Russian"),
        ("WTB |cffa335ee|Hitem:42|h[Spellbook]|h|r, PST price.", "Russian"),
        ("Can you CC {moon} until the tank has aggro?", "Russian"),
        ("Tell Valeera I'll be right back, out of mana.", "Russian"),
        ("Кто идёт в крепость Крол? Нужен хил, танк уже есть.", "English"),
        ("Не пуль босса, хил ещё ресается.", "English")
    ];

    public static async Task RunAsync()
    {
        using var http = OllamaTranslator.CreateLocalClient();
        var ollama = new OllamaTranslator(http);
        var installed = await ollama.ListModelsAsync(default);
        var requested = new[] { "qwen3:0.6b", OllamaTranslator.RecommendedModel };
        var results = new List<object>();
        foreach (var name in requested)
        {
            var model = installed.FirstOrDefault(entry => entry.Name == name);
            if (model is null)
            {
                results.Add(new { Model = name, Installed = false });
                continue;
            }

            var entries = new List<SampleResult>();
            foreach (var sample in Samples)
            {
                var started = Stopwatch.GetTimestamp();
                string? translation = null;
                string? error = null;
                try
                {
                    translation = await ollama.TranslateAsync(sample.Text, sample.Language, name, default);
                }
                catch (Exception failure)
                {
                    error = failure.Message;
                }
                entries.Add(new SampleResult(sample.Text, sample.Language, translation, error,
                    Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 1)));
            }
            var runtime = (await ollama.RunningModelsAsync(default)).FirstOrDefault(entry => entry.Name == name);
            var warmTimes = entries.Skip(1).Where(entry => entry.Translation is not null)
                .Select(entry => entry.Milliseconds).Order().ToArray();
            results.Add(new
            {
                Model = name,
                Installed = true,
                DiskBytes = model.Size,
                Runtime = runtime,
                FirstRequestMs = entries[0].Milliseconds,
                WarmMedianMs = warmTimes.Length == 0 ? (double?)null :
                    (warmTimes[(warmTimes.Length - 1) / 2] + warmTimes[warmTimes.Length / 2]) / 2,
                Samples = entries
            });
        }

        Console.WriteLine(JsonSerializer.Serialize(results, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
    }

    private sealed record SampleResult(string Text, string Language, string? Translation, string? Error, double Milliseconds);
}
