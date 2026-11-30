using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RuneLingo.Core;

if (args is ["--ollama-smoke"])
{
    using var http = OllamaTranslator.CreateLocalClient();
    var ollama = new OllamaTranslator(http);
    var models = await ollama.ListModelsAsync(default);
    var model = models.FirstOrDefault(entry => entry.Name == OllamaTranslator.RecommendedModel) ?? models.FirstOrDefault();
    if (model is null)
        throw new InvalidOperationException("No local model is installed.");
    var path = Path.GetTempFileName();
    try
    {
        var tail = new ChatLogTail(path);
        await tail.ReadAsync(default);
        await File.AppendAllTextAsync(path, "11/29 18:00:24.143  You say: Can you heal our group?\n");
        var message = (await tail.ReadAsync(default)).Single();
        Require(message.Channel == "Say" && message.Author == "You", "Expected the player's own /s message.");
        var translated = await ollama.TranslateAsync(message.Text, "Russian", model.Name, default);
        Require(translated.Any(character => character is >= 'А' and <= 'я'), "Expected a Russian translation.");
        Console.WriteLine($"{model.Name}: {message.Text} → {translated}");
    }
    finally
    {
        File.Delete(path);
    }
    return;
}

var tests = new (string Name, Func<Task> Run)[]
{
    ("Recognized log formats and channels", TestParserAsync),
    ("Tail startup, partial UTF-8, truncation and rotation", TestTailAsync),
    ("Pixel Relay RGB decoding, integrity and multilingual fragment assembly", TestPixelRelayAsync),
    ("Ollama request and format preservation over simulated HTTP", TestTranslationAsync),
    ("Ollama model listing, cloud exclusion and pull progress", TestModelsAsync),
    ("Ollama cancellation, missing model and remote model alias", TestErrorsAsync)
};
var failed = 0;
foreach (var test in tests)
{
    try
    {
        await test.Run();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception error)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {test.Name}: {error}");
    }
}
Environment.ExitCode = failed == 0 ? 0 : 1;

static Task TestParserAsync()
{
    var line = "\uFEFF11/29 18:00:24.143  |Hchannel:PARTY|h[Группа]|h |Hplayer:Айри-Realms:42:PARTY|h[Айри]|h: 你好!";
    var parsed = ChatLogParser.Parse(line);
    Require(parsed == new ChatMessage("Группа", "Айри", "你好!", "11/29 18:00:24.143"), "Linked chat");
    Require(ChatLogParser.Parse("11/29 18:00:24.143  [Guild] [Player]: Hello")?.Text == "Hello", "Plain chat");
    Require(ChatLogParser.Parse("11/29 18:00:24.143  [Party] Player: a: b")?.Text == "a: b", "Colon in text");
    Require(ChatLogParser.Parse("11/29 18:00:24.143  [Party] Says: Hello")?.Channel == "Party", "A player named Says stays in Party");
    Require(ChatLogParser.Parse("11/29 18:00:24.143  [Trade] Player: skip") is null, "Excluded channel");
    Require(ChatLogParser.Parse("11/29 18:00:24.143  |Hchannel:UNKNOWN|h[Guild]|h X: skip") is null, "Unknown link");
    Require(ChatLogParser.Parse("11/29 18:00:24.143  [Guild] X: ") is null, "Empty text");

    const string time = "11/29 18:00:24.143";
    Require(ChatLogParser.Parse($"{time}  Därkness-Azeroth says: LFG: need a healer") ==
        new ChatMessage("Say", "Därkness-Azeroth", "LFG: need a healer", time), "Plain English /s");
    Require(ChatLogParser.Parse($"{time}  |Hplayer:Айри-Azeroth:42:SAY|h[|cff0099ffАйри|r]|h говорит: Привет") ==
        new ChatMessage("Say", "Айри", "Привет", time), "Russian /s with a colored player link");
    Require(ChatLogParser.Parse($"{time}  [Say] [Player]: Hello") ==
        new ChatMessage("Say", "Player", "Hello", time), "Explicit Say channel");
    Require(ChatLogParser.Parse($"{time}  You say: Hello") ==
        new ChatMessage("Say", "You", "Hello", time), "Own English /s");
    Require(ChatLogParser.Parse($"{time}  Вы говорите: Привет") ==
        new ChatMessage("Say", "Вы", "Привет", time), "Own Russian /s");
    Require(ChatLogParser.Parse($"{time}  Guard say: Move along") is null, "Second-person marker requires You");
    Require(ChatLogParser.Parse($"{time}  Stormwind Guard says: Move along")?.Author == "Stormwind Guard",
        "A plain multiword speaker cannot be distinguished from an NPC");
    Require(ChatLogParser.Parse($"{time}  Sample Hunter говорит: example") ==
        new ChatMessage("Say", "Sample Hunter", "example", time), "Russian /s with a multiword author");
    Require(ChatLogParser.Parse($"{time}  Sample says Hunter says: example")?.Author == "Sample says Hunter",
        "Speaker can contain the English separator without a colon");
    Require(ChatLogParser.Parse($"{time}  Player says: ") is null, "Empty /s message");
    return Task.CompletedTask;
}

static async Task TestTailAsync()
{
    var directory = Directory.CreateTempSubdirectory("runelingo-tests-");
    var path = Path.Combine(directory.FullName, "WoWChatLog.txt");
    var renamed = Path.Combine(directory.FullName, "rotated.txt");
    try
    {
        await File.WriteAllTextAsync(path, "11/29 15:11:22.000  [Guild] Alia: old\n");
        var tail = new ChatLogTail(path);
        Require((await tail.ReadAsync(default)).Count == 0, "No historical replay");
        var bytes = Encoding.UTF8.GetBytes("11/29 15:11:23.000  Алёна Ветрова говорит: UTF8 中文\r\n");
        await using (var writer = File.Open(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            await writer.WriteAsync(bytes.AsMemory(0, bytes.Length - 3));
            await writer.FlushAsync();
            Require((await tail.ReadAsync(default)).Count == 0, "Waits for newline");
            await writer.WriteAsync(bytes.AsMemory(bytes.Length - 3));
            await writer.FlushAsync();
            Require((await tail.ReadAsync(default)).Single() ==
                new ChatMessage("Say", "Алёна Ветрова", "UTF8 中文", "11/29 15:11:23.000"), "Split UTF-8 /s");
        }
        Require((await tail.ReadAsync(default)).Count == 0, "Does not replay the same bytes");
        await File.WriteAllTextAsync(path, "11/29 15:11:24.000  [Guild] X: clean\n");
        Require((await tail.ReadAsync(default)).Single().Text == "clean", "Truncated file");
        File.Move(path, renamed);
        await ThrowsAsync<FileNotFoundException>(() => tail.ReadAsync(default));
        await File.WriteAllTextAsync(path, "11/29 15:11:25.000  [Guild] Alia: reopened\n");
        Require((await tail.ReadAsync(default)).Single().Text == "reopened", "Reopened file");
        await File.WriteAllTextAsync(path, "11/29 15:11:26.000  [Guild] Alia: " + new string('x', 20000) + "\n" +
            "11/29 15:11:26.000  [Guild] Alia: recovered\n");
        Require((await tail.ReadAsync(default)).Single().Text == "recovered", "Oversized line skipped");
    }
    finally
    {
        File.Delete(path);
        File.Delete(renamed);
        directory.Delete();
    }
}

static Task TestPixelRelayAsync()
{
    const int stride = PixelRelayProtocol.Width * 4;
    var vectors = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "pixel-relay-v2.hex"))
        .Select(Convert.FromHexString).ToArray();
    var data = vectors[..^2];
    var receiver = new PixelRelayReceiver();
    var corrupted = data[0].ToArray();
    corrupted[PixelRelayProtocol.HeaderLength] ^= 7;
    Require(receiver.ReadFrame(corrupted, out _) == RelayFrameState.Corrupt, "Checksum rejects a damaged frame");
    Require(receiver.RejectedFrames == 1, "Checksum error counted");
    var unsupported = data[0].ToArray();
    unsupported[3] = (byte)'3';
    Require(receiver.ReadFrame(unsupported, out _) == RelayFrameState.UnsupportedVersion, "Protocol version");

    byte[] reconstructed = new byte[PixelRelayProtocol.FrameLength];
    ChatMessage? complete = null;
    foreach (var index in Enumerable.Range(0, data.Length).Reverse())
    {
        var frame = data[index];
        var image = RenderPixelRelay(frame, PixelRelayProtocol.Columns, PixelRelayProtocol.Rows);
        Require(PixelRelayProtocol.TryReadPixels(image, stride, reconstructed), "Synthetic RGB strip read");
        Require(reconstructed.SequenceEqual(frame), "RGB bit order and tolerated channel levels");
        Require(receiver.ReadFrame(reconstructed, out complete) == RelayFrameState.Connected, "Valid frame");
        Require((complete is null) == (index != 0), "Emit only after all fragments arrive");
        Require(receiver.ReadFrame(reconstructed, out var duplicate) == RelayFrameState.Connected && duplicate is null,
            "Repeated fragment or message emitted only once");
    }
    var expected = string.Concat(Enumerable.Repeat("Привет, Azeroth! こんにちは ☀ ", 8)) + "done";
    Require(complete is { Channel: "Say", Author: "Алёна-Test" } && complete.Text == expected,
        "Multilingual text and metadata survive out-of-order fragments");
    Require(receiver.ReadFrame(vectors[^2], out var named) == RelayFrameState.Connected &&
        named is { Channel: "Торговля", Text: "Всем привет" }, "Numbered channel label");
    const int locatorStride = PixelRelayProtocol.LocatorWidth * 4;
    var locator = vectors[^1];
    var imageLocator = RenderPixelRelay(locator, PixelRelayProtocol.LocatorColumns, 1);
    Require(PixelRelayProtocol.TryReadLocator(imageLocator, locatorStride, out var x, out var y) &&
        x == 1772 && y == 1016, "Arbitrary physical strip coordinates");
    locator[^1] ^= 1;
    Require(!PixelRelayProtocol.TryReadLocator(RenderPixelRelay(locator, PixelRelayProtocol.LocatorColumns, 1),
        locatorStride, out _, out _), "Damaged locator rejected");
    return Task.CompletedTask;
}

static byte[] RenderPixelRelay(byte[] packet, int columns, int rows)
{
    var stride = columns * PixelRelayProtocol.CellSize * 4;
    var image = new byte[stride * rows * PixelRelayProtocol.CellSize];
    for (var bit = 0; bit < packet.Length * 8; bit++)
    {
        var cell = bit / 3;
        var channel = 2 - bit % 3;
        var x = cell % columns * PixelRelayProtocol.CellSize;
        var y = cell / columns * PixelRelayProtocol.CellSize;
        var level = (packet[bit / 8] & (128 >> (bit % 8))) == 0 ? (byte)18 : (byte)235;
        for (var row = 0; row < PixelRelayProtocol.CellSize; row++)
        for (var column = 0; column < PixelRelayProtocol.CellSize; column++)
            image[(y + row) * stride + (x + column) * 4 + channel] = level;
    }
    return image;
}

static async Task TestTranslationAsync()
{
    const string item = "|cffa335ee|Hitem:42|h[Spellbook]|h|r";
    var dropMarker = false;
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        Require(request.RequestUri?.AbsoluteUri == "http://127.0.0.1:11434/api/chat", "Loopback API");
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        Require(body.GetProperty("stream").ValueKind == JsonValueKind.False, "Non-streaming");
        Require(body.GetProperty("think").ValueKind == JsonValueKind.False, "Translation without thinking");
        var messages = body.GetProperty("messages");
        Require(messages[0].GetProperty("role").GetString() == "system", "Separate prompt from user text");
        using var source = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        Require(source.RootElement.GetProperty("targetLanguage").GetString() == "Russian", "Target language");
        var text = source.RootElement.GetProperty("text").GetString()!;
        Require(!text.Contains("Spellbook"), "Item link masked");
        var placeholders = Regex.Matches(text, @"RLTERM\d+END").Select(match => match.Value).ToArray();
        var translated = "Куплю " + string.Concat(dropMarker ? placeholders.Skip(1) : placeholders);
        return Response(new { done = true, message = new { content = JsonSerializer.Serialize(new { translation = translated }) } });
    }));
    var ollama = new OllamaTranslator(http);
    var result = await ollama.TranslateAsync($"WTB {item}", "Russian", "qwen3:4b-instruct", default);
    Require(result == $"Куплю {item}", "Exact markup restored");
    dropMarker = true;
    await ThrowsAsync<InvalidDataException>(() => ollama.TranslateAsync($"WTB {item}", "Russian", "qwen3:4b-instruct", default));
}

static async Task TestModelsAsync()
{
    using var http = new HttpClient(new TestHttp((request, _) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/tags")
        {
            return Task.FromResult(Response(new { models = new[]
            {
                new { name = "gpt-oss:120b-cloud", size = 1L },
                new { name = "qwen3:4b-instruct", size = 2500000000L }
            } }));
        }
        Require(request.RequestUri?.AbsolutePath == "/api/pull", "Model pull endpoint");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"status\":\"downloading\",\"completed\":7,\"total\":10}\n{\"status\":\"success\"}\n")
        });
    }));
    var ollama = new OllamaTranslator(http);
    Require((await ollama.ListModelsAsync(default)).Single().Name == OllamaTranslator.RecommendedModel, "Only local models");
    var progress = new InlineProgress<ModelDownload>();
    await ollama.DownloadAsync(progress, default);
    Require(progress.Items.SequenceEqual([new ModelDownload("downloading", 7, 10), new ModelDownload("success", 0, 0)]),
        "NDJSON download progress");
}

static async Task TestErrorsAsync()
{
    using var http = new HttpClient(new TestHttp((_, token) =>
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }));
    var ollama = new OllamaTranslator(http);
    await ThrowsAsync<ModelMissingException>(() => ollama.TranslateAsync("Test", "Russian", "test", default));
    using var canceled = new CancellationTokenSource();
    await canceled.CancelAsync();
    await ThrowsAsync<OperationCanceledException>(() => ollama.TranslateAsync("Test", "Russian", "test", canceled.Token));

    using var cloudAlias = new HttpClient(new TestHttp((request, _) =>
    {
        Require(request.RequestUri?.AbsolutePath == "/api/show", "Do not pass text to a remote model alias");
        return Task.FromResult(Response(new { remote_host = "https://ollama.com", remote_model = "cloud" }));
    }));
    await ThrowsAsync<ModelMissingException>(() => new OllamaTranslator(cloudAlias)
        .TranslateAsync("Test", "Russian", "alias", default));
}

static HttpResponseMessage Response(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
{
    try
    {
        await action();
    }
    catch (T)
    {
        return;
    }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

sealed class TestHttp(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> response) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        response(request, cancellationToken);
}

sealed class InlineProgress<T> : IProgress<T>
{
    public List<T> Items { get; } = [];
    public void Report(T value) => Items.Add(value);
}
