using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RuneLingo.Core;
using RuneLingo.Companion;

if (args is ["--model-benchmark"])
{
    await ModelBenchmark.RunAsync();
    return;
}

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

        const string draft = "Как сказать, что я хочу есть?";
        var translatedDraft = await ollama.TranslateAsync(draft, "English", model.Name, default);
        Require(translatedDraft.StartsWith("How ", StringComparison.OrdinalIgnoreCase) && translatedDraft.EndsWith('?'),
            $"Expected the full question, got: {translatedDraft}");
        Console.WriteLine($"{model.Name}: {draft} → {translatedDraft}");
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
    ("Translation queue preemption, bounded background work, cancellation and cache", TestTranslationQueueAsync),
    ("Ollama request and format preservation over simulated HTTP", TestTranslationAsync),
    ("Short level achievements and literal hashtags", TestLevelAchievementAsync),
    ("Enchant lists preserve stats and amounts", TestEnchantListsAsync),
    ("Multilingual glossary, custom terms and cache revision", TestGlossaryAsync),
    ("Glossary packs, contextual hints and outgoing voice", TestGlossaryPacksAsync),
    ("Automatic source language and preserving chat in the target language", TestLanguageSelectionAsync),
    ("WoW named item colors and visible link labels", TestWowMarkupAsync),
    ("Ollama model listing, cloud exclusion and pull progress", TestModelsAsync),
    ("Ollama shutdown unloads models used for translation", TestModelUnloadAsync),
    ("Translation prompts for Hy-MT3 and TranslateGemma", TestSpecializedModelsAsync),
    ("Ollama cancellation, missing model and remote model alias", TestErrorsAsync),
    ("Release source, download integrity and interrupted update safety", TestReleaseDownloadsAsync)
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

static async Task TestReleaseDownloadsAsync()
{
    const string repo = "example/runelingo";
    const string asset = "RuneLingoSetup.exe";
    const string url = $"https://github.com/{repo}/releases/download/v0.13.1/{asset}";
    byte[] verified = "Verified test payload"u8.ToArray();
    var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(verified)).ToLowerInvariant();
    var assetUrl = url;
    var prerelease = false;
    byte[] content = verified;
    using var http = new HttpClient(new TestHttp((request, _) =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = request.RequestUri!.Host == "api.github.com"
                ? JsonContent.Create(new { tag_name = "v0.13.1", prerelease, assets = new[]
                { new { name = asset, size = verified.Length, digest, browser_download_url = assetUrl } } })
                : new ByteArrayContent(content)
        };
        return Task.FromResult(response);
    }));

    prerelease = true;
    Require(await ReleasePackage.LatestAsync(http, repo, asset, default) is null, "Preview releases are ignored");
    prerelease = false;
    assetUrl = url.Replace("example", "unexpected");
    await ThrowsAsync<InvalidDataException>(() => ReleasePackage.LatestAsync(http, repo, asset, default));
    assetUrl = url;
    var package = await ReleasePackage.LatestAsync(http, repo, asset, default)
        ?? throw new InvalidOperationException("Expected a verified release asset.");
    var name = $"test-update-{Guid.NewGuid():N}.bin";
    var path = Path.Combine(Path.GetTempPath(), "RuneLingo", name);
    try
    {
        var progress = new Progress<int>();
        await package.DownloadAsync(http, name, progress, default);
        Require((await File.ReadAllBytesAsync(path)).SequenceEqual(verified), "Verified bytes became available");
        content = new byte[verified.Length];
        await ThrowsAsync<InvalidDataException>(() => package.DownloadAsync(http, name, progress, default));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await ThrowsAsync<OperationCanceledException>(() => package.DownloadAsync(http, name, progress, canceled.Token));
        Require((await File.ReadAllBytesAsync(path)).SequenceEqual(verified) &&
            !Directory.EnumerateFiles(Path.GetDirectoryName(path)!, name + ".*.tmp").Any(),
            "A corrupt download cannot replace an existing verified file");
    }
    finally { File.Delete(path); }
}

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
    var data = vectors[..^15];
    var metadata = vectors[^15..];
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
    Require(complete is { Channel: "Say", Author: "Алёна-Test", IsRelayTest: false } && complete.Text == expected,
        "Multilingual text and metadata survive out-of-order fragments");
    Require(receiver.ReadFrame(metadata[0], out var named) == RelayFrameState.Connected &&
        named is { Channel: "Торговля", Text: "Всем привет", AuthorRgb: null }, "Numbered channel label and legacy color fallback");
    const int locatorStride = PixelRelayProtocol.LocatorWidth * 4;
    var locator = metadata[1];
    var imageLocator = RenderPixelRelay(locator, PixelRelayProtocol.LocatorColumns, 1);
    Require(PixelRelayProtocol.TryReadLocator(imageLocator, locatorStride, out var x, out var y) &&
        x == 1772 && y == 1016, "Arbitrary physical strip coordinates");
    locator[^1] ^= 1;
    Require(!PixelRelayProtocol.TryReadLocator(RenderPixelRelay(locator, PixelRelayProtocol.LocatorColumns, 1),
        locatorStride, out _, out _), "Damaged locator rejected");
    var overlayImage = RenderPixelRelay(metadata[2], PixelRelayProtocol.Columns, PixelRelayProtocol.Rows);
    Require(PixelRelayProtocol.TryReadPixels(overlayImage, stride, reconstructed) &&
        receiver.ReadFrame(reconstructed, out var overlayMessage, out var overlayBounds) == RelayFrameState.Connected &&
        overlayMessage is null && overlayBounds == new RelayOverlayAnchor(3500, 4200, 7200, 8500),
        "Opening the addon window supplies only normalized geometry");
    Require(receiver.ReadFrame(metadata[3], out var closeMessage, out var closedOverlay) == RelayFrameState.Connected &&
        closeMessage is null && closedOverlay is { IsOpen: false }, "Closing the addon window clears the overlay");
    Require(receiver.ReadFrame(metadata[4], out _, out var fontOverlay) == RelayFrameState.Connected &&
        fontOverlay is { IsOpen: true, FontPixels: 24 }, "Addon geometry carries an optional physical font size");
    Require(receiver.ReadFrame(metadata[5], out var chat, out _, out var draft) == RelayFrameState.Connected &&
        chat is null && draft is { Text: "Привет", Language: "English", CopyOnly: false }, "Draft translation is separate from incoming chat");
    Require(receiver.ReadFrame(metadata[5], out _, out _, out var repeatedDraft) == RelayFrameState.Connected &&
        repeatedDraft is null, "Draft retransmission is deduplicated");
    Require(receiver.ReadFrame(metadata[6], out var copyChat, out _, out var copy) == RelayFrameState.Connected &&
        copyChat is null && copy is { Text: "Привет", Language: "English", CopyOnly: true }, "Copy is an explicit independent request");
    var coloredReceiver = new PixelRelayReceiver();
    Require(coloredReceiver.ReadFrame(metadata[7], out var colored) == RelayFrameState.Connected &&
        colored is { Channel: "Say", Author: "Алёна-Test", Text: "Свет!", AuthorRgb: 0xf58cba } &&
        colored.ToString().EndsWith("[Say] Алёна-Test: Свет!", StringComparison.Ordinal),
        "Class color arrives as separate metadata without altering the original text");
    Require(receiver.ReadFrame(metadata[8], out _, out var scrolled) == RelayFrameState.Connected &&
        scrolled is { FontPixels: 24, FontBold: false, Scroll: { Count: 65535, Reset: 2 } },
        "Legacy scroll frames retain their font size and use regular weight");
    Require(receiver.ReadFrame(metadata[9], out var trade) == RelayFrameState.Connected &&
        trade is { Channel: "Торговля", AuthorRgb: 0xf58cba, MessageRgb: 0xffc0c0, Text: "Свет!" },
        "The trade color, nickname color, and text are separately preserved");
    Require(receiver.ReadFrame(metadata[10], out var say) == RelayFrameState.Connected &&
        say is { Channel: "Say", AuthorRgb: null, MessageRgb: 0xffffff }, "A chat color can arrive with no class color");
    Require(receiver.ReadFrame(metadata[11], out _, out var bold) == RelayFrameState.Connected &&
        bold is { FontPixels: 24, FontBold: true, Scroll: { Count: 65535, Reset: 2 } },
        "Bold weight arrives with the same font size and scroll state");
    Require(receiver.ReadFrame(metadata[12], out var occlusionChat, out var clipped) == RelayFrameState.Connected &&
        occlusionChat is null && clipped is { FontBold: true, Occlusions: [var cut] } &&
        cut == new RelayOverlayOcclusion(3700, 4200, 5500, 7200), "An overlapping panel is decoded separately from chat");
    Require(receiver.ReadFrame(metadata[13], out var clearChat, out _, out var clearDraft) == RelayFrameState.Connected &&
        clearChat is null && clearDraft is { Clear: true, Text: "" }, "A clear command carries no chat text");
    var testReceiver = new PixelRelayReceiver();
    var testImage = RenderPixelRelay(metadata[14], PixelRelayProtocol.Columns, PixelRelayProtocol.Rows);
    Require(PixelRelayProtocol.TryReadPixels(testImage, stride, reconstructed) &&
        testReceiver.ReadFrame(reconstructed, out var diagnostic) == RelayFrameState.Connected &&
        diagnostic is { IsRelayTest: true, Channel: "Test", Author: "RuneLingo" },
        "The addon diagnostic is distinguishable from ordinary chat");
    Require(testReceiver.ReadFrame(reconstructed, out var repeatedTest) == RelayFrameState.Connected &&
        repeatedTest is null, "A repeated diagnostic frame is acknowledged once");
    var clock = new RelayTestClock();
    var idle = new PixelRelayReceiver(clock);
    idle.ReadFrame(data[0], out var partial);
    Require(partial is null, "Incomplete message is held");
    clock.Seconds = 14;
    idle.ExpireIncomplete();
    Require(idle.IncompleteMessages == 0, "A recent fragment is retained during idle");
    clock.Seconds = 15;
    idle.ExpireIncomplete();
    Require(idle.IncompleteMessages == 1, "Idle expiry is visible without another frame");
    return Task.CompletedTask;
}

static async Task TestTranslationQueueAsync()
{
    var calls = new System.Collections.Concurrent.ConcurrentQueue<string>();
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var attempts = 0;
    var queue = new TranslationQueue(new TestTranslator(async (text, language, model, token) =>
    {
        calls.Enqueue(text);
        if (text == "captured" && Interlocked.Increment(ref attempts) == 1)
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }
        return $"{model}/{language}/{text}";
    }));
    var background = queue.TranslateAsync("captured", "Russian", "model", false, default);
    await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
    var foreground = queue.TranslateAsync("manual", "Russian", "model", true, default);
    await Task.WhenAll(background, foreground).WaitAsync(TimeSpan.FromSeconds(3));
    Require(calls.SequenceEqual(["captured", "manual", "captured"]), "Manual work interrupts automatic and goes first");
    var cached = await queue.TranslateAsync("captured", "Russian", "model", true, default);
    Require(cached == await background && calls.Count == 3, "Equivalent request reused");
    await queue.TranslateAsync("captured", "German", "model", false, default);
    await queue.TranslateAsync("captured", "Russian", "different model", false, default);
    Require(calls.Count == 5, "Cache is keyed by language and model");

    var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var bounded = new TranslationQueue(new TestTranslator(async (text, _, _, token) =>
    {
        if (text == "hold")
        {
            holding.SetResult();
            await release.Task.WaitAsync(token);
        }
        return text;
    }));
    var active = bounded.TranslateAsync("hold", "Russian", "model", true, default);
    await holding.Task.WaitAsync(TimeSpan.FromSeconds(3));
    using var cancellation = new CancellationTokenSource();
    var pending = Enumerable.Range(0, 33).Select(index =>
        bounded.TranslateAsync(index.ToString(), "Russian", "model", false, cancellation.Token)).ToArray();
    await ThrowsAsync<TranslationDiscardedException>(() => pending[0]);
    cancellation.Cancel();
    await ThrowsAsync<OperationCanceledException>(() => pending[^1]);
    release.SetResult();
    await active.WaitAsync(TimeSpan.FromSeconds(3));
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

static async Task TestWowMarkupAsync()
{
    const string guildName = "\"Лунный дозор\"";
    var recruiting = new WowMarkup($"Гильдия {guildName} ищет хила.");
    Require(recruiting.Text == "Гильдия RLTERM0END ищет хила." &&
        recruiting.Restore("Guild RLTERM0END is looking for a healer.") == $"Guild {guildName} is looking for a healer.",
        "Keep a quoted guild name in its original language");
    var recruitingWithNameFirst = new WowMarkup($"{guildName} ведут набор.");
    Require(recruitingWithNameFirst.Text == "RLTERM0END ведут набор." &&
        recruitingWithNameFirst.Restore("RLTERM0END is recruiting.") == $"{guildName} is recruiting.",
        "Keep a quoted guild name before a recruitment phrase");
    const string plainQuest = "[[60] Следы на снегу (12345)]";
    var lfgQuest = new WowMarkup($"{plainQuest} есть кто?");
    Require(lfgQuest.Text == "RLTERM0END есть кто?" && lfgQuest.Restore("Anyone up for RLTERM0END?") == $"Anyone up for {plainQuest}?",
        "Keep a plain quest title, level and ID together");
    Require(await lfgQuest.TranslateTextAsync(source =>
    {
        Require(source == lfgQuest.Text, "The model sees the quest marker even next to just one short fragment");
        return Task.FromResult("Anyone up for RLTERM0END?");
    }) == $"Anyone up for {plainQuest}?", "A short quest invitation keeps its object");
    const string link = "|cnIQ1:|Hitem:208800::::::::30:1488:::::::::|h[Бакстан: о разрушительной магии]|h|r";
    const string label = "[Бакстан: о разрушительной магии]";
    var raw = $"{link} куда эти книги";
    Require(WowMarkup.ToDisplayText(raw) == $"{label} куда эти книги", "Named item color and hyperlink are removed for display");
    var markup = new WowMarkup(raw);
    Require(markup.Text == "RLTERM0END куда эти книги", "Entire named-color link is masked as one token");
    Require(markup.Restore("Где взять RLTERM0END?") == $"Где взять {link}?", "The original link is restored byte for byte");
    Require(WowMarkup.ToDisplayText("|| |cffa335ee|Hitem:42|h[|cnIQ1:Книга|r]|h|r {moon} https://example.com") ==
        "| [Книга] {moon} https://example.com", "Escaped pipe, nested color, raid marker and URL");
    const string bow = "|cnIQ3:|Hitem:22318:664:::::::55:1485::1::1:28:2180:::::|h[Длинный лук Мальдена]|h|r это?";
    Require(WowMarkup.ToExportText(bow) ==
        "[Длинный лук Мальдена] (https://www.wowhead.com/forever/ru/item=22318) это?", "Export uses the base item ID");
    Require(WowMarkup.ToExportText("|Hquest:22318|h[Задание]|h |Hitem:0|h[Нулевой]|h |Hitem:x|h[Без ID]|h") ==
        "[Задание] [Нулевой] [Без ID]", "Export falls back to readable labels for other or invalid links");
    Require(WowMarkup.ToDisplayText(bow) == "[Длинный лук Мальдена] это?", "Capture remains compact");
    var interactive = WowMarkup.Describe($"🙂 {bow} |Hspell:837:0|h[Ледяная стрела]|h |Hspell:1240965|h[Алхимия]|h " +
        "|Htrade:Player-42:2259:0|h[Профессия игрока]|h |Hitem:20?wrong|h[Недопустимый ID]|h");
    Require(interactive.Links.Select(entry => interactive.Text.Substring(entry.Start, entry.Length))
        .SequenceEqual(["[Длинный лук Мальдена]", "[Ледяная стрела]", "[Алхимия]"]), "Supported links match exact names");
    Require(interactive.Links.Select(entry => entry.Address.AbsolutePath)
        .SequenceEqual(["/forever/ru/item=22318", "/forever/ru/spell=837", "/forever/ru/spell=1240965"]), "Item and spell routes");
    Require(interactive.Text.Contains("[Профессия игрока] [Недопустимый ID]"), "Unmapped links remain readable");
}

static async Task TestTranslationAsync()
{
    const string item = "|cffa335ee|Hitem:42|h[Spellbook]|h|r";
    const string bow = "|cnIQ3:|Hitem:22318:664:::::::55:1485::1::1:28:2180:::::|h[Длинный лук Мальдена]|h|r";
    var dropMarker = false;
    var requests = new List<string>();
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
        Require(messages[0].GetProperty("content").GetString()!.Contains("Translate the entire source as written"),
            "Ask for every clause, including a question asking how to say something");
        var content = messages[1].GetProperty("content").GetString()!;
        using var source = JsonDocument.Parse(content);
        Require(source.RootElement.GetProperty("targetLanguage").GetString() == "Russian", "Target language");
        var text = source.RootElement.GetProperty("text").GetString()!;
        if (text.Contains("проверка"))
            Require(content.Contains("проверка"), "The model receives Cyrillic directly inside the user JSON");
        requests.Add(text);
        var translated = text switch
        {
            "RLGLOSS0END RLTERM0END, проверка" when dropMarker => "RLGLOSS0END, проверка",
            "RLGLOSS0END RLTERM0END, проверка" => "RLGLOSS0END RLTERM0END, проверка",
            ", проверка" => ", проверка",
            "this?" => "это?",
            _ => throw new InvalidOperationException($"Unexpected model input: {text}")
        };
        return Response(new { done = true, message = new { content = JsonSerializer.Serialize(new { alreadyInTargetLanguage = false, translation = translated }) } });
    }));
    var ollama = new OllamaTranslator(http);
    var result = await ollama.TranslateAsync($"WTB {item}, проверка", "Russian", "qwen3:4b-instruct", default);
    Require(result == $"куплю {item}, проверка", "Exact markup and glossary value restored");
    Require(requests.SequenceEqual(["RLGLOSS0END RLTERM0END, проверка"]), "Translate around the item in context");

    requests.Clear();
    dropMarker = true;
    result = await ollama.TranslateAsync($"WTB {item}, проверка", "Russian", "qwen3:4b-instruct", default);
    Require(result == $"куплю {item}, проверка", "Fallback preserves the exact game link and spacing");
    Require(requests.SequenceEqual(["RLGLOSS0END RLTERM0END, проверка", ", проверка"]), "Translate the abbreviation locally during the markup retry");

    requests.Clear();
    result = await ollama.TranslateAsync($"{bow} this?", "Russian", "qwen3:4b-instruct", default);
    Require(result == $"{bow} это?", "Translate the short phrase and keep the localized item link");
    Require(requests.SequenceEqual(["this?"]), "Send only the words after the link");

    requests.Clear();
    result = await ollama.TranslateAsync($"{bow}?", "Russian", "qwen3:4b-instruct", default);
    Require(result == $"{bow}?" && requests.Count == 0, "Link and punctuation need no model generation");
}

static async Task TestLevelAchievementAsync()
{
    const string shortAchievement = "Фух, 59й взял";
    const string expandedAchievement = "Фух, взял 59-й уровень";
    const string expected = "Phew, I hit level 59!";
    var achievementRequests = 0;
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        var messages = body.GetProperty("messages");
        using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        var source = data.RootElement.GetProperty("text").GetString();
        string translation;
        if (source == expandedAchievement)
        {
            Require(data.RootElement.GetProperty("sourceLanguageHint").GetString() == "ru", "The achievement determines the source language");
            if (++achievementRequests == 1)
                translation = "Phew, #59 got it";
            else
            {
                var rules = messages[0].GetProperty("content").GetString()!;
                Require(rules.Contains("exactly 0 hashtags") && rules.Contains("character levels without adding #"),
                    "Explain how to avoid a false hashtag on the retry");
                translation = expected;
            }
        }
        else
            translation = source switch
            {
                "Взяла 58-й уровень!" => "I hit level 58!",
                "Взял 59-й заказ" => "I took the 59th order",
                "Проверь метку #59" => "Check tag #59",
                _ => throw new InvalidOperationException($"Unexpected model input: {source}")
            };
        return Response(new { done = true, message = new { content = JsonSerializer.Serialize(new
            { alreadyInTargetLanguage = false, translation }) } });
    }));
    var translator = new OllamaTranslator(http);
    async Task<string> Translate(string source) =>
        await translator.TranslateAsync(source, "English", OllamaTranslator.RecommendedModel, default);
    Require(await Translate(shortAchievement) == expected && achievementRequests == 2, "Expand an implicit character level");
    Require(await Translate("Взяла 58-й!") == "I hit level 58!", "Keep the number and inflected verb");
    Require(await Translate("Взял 59-й заказ") == "I took the 59th order", "Keep a specified ordinal object");
    Require(await Translate("Проверь метку #59") == "Check tag #59", "Keep a numeric hashtag from the source");
}

static async Task TestEnchantListsAsync()
{
    const string source = "чарки перчатки+4ловкости (2,5г) нагрудник+8выносливости (3г)";
    const string expected = "Gloves +4 agility (2.5g); chest +8 stamina (3g).";
    const string compactOffer = "Инчант275: 33спд на запы, +24бх";
    const string expectedOffer = "Enchanting 275: 33 spell power on bracers, +24 healing power.";
    var requests = 0;
    var alwaysWrong = false;
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        var messages = body.GetProperty("messages");
        var content = messages[1].GetProperty("content").GetString()!;
        using var data = JsonDocument.Parse(content);
        var text = data.RootElement.GetProperty("text").GetString();
        if (text == "чары (навык 285) на оружие")
            return Response(new { done = true, message = new { content =
                """{"alreadyInTargetLanguage":false,"translation":"285 Enchanting, offering weapon enchants."}""" } });
        var reference = data.RootElement.GetProperty("referenceData");
        Require(reference.GetProperty("examples").GetArrayLength() == 0,
            "The model must not copy amounts from reference examples");
        if (text == "Инчант 275: 33 RLGLOSS0END на запы, +24 RLGLOSS1END")
        {
            Require(content.Contains("+24") && reference.GetProperty("terms").EnumerateArray()
                .Any(term => term.GetString() == "RLGLOSS1END stands for healing power"),
                "Send a literal plus and protect the stat name in a compact enchant list");
            return Response(new { done = true, message = new { content =
                """{"alreadyInTargetLanguage":false,"translation":"Enchanting 275: 33 RLGLOSS0END on bracers, +24 RLGLOSS1END (healing power)."}""" } });
        }
        Require(text ==
            "чарки перчатки +4 ловкости (2,5г); нагрудник +8 выносливости (3г)", "Separate compact stat and price groups");
        requests++;
        if (requests == 2)
            Require(messages[0].GetProperty("content").GetString()!.Contains("4 / 2.5 / 8 / 3"),
                "The retry asks for the original amounts in order");
        var translated = requests == 1 || alwaysWrong ? "Gloves +4 agility (2g), chest +8 stamina (9g)." : expected;
        return Response(new { done = true, message = new { content = JsonSerializer.Serialize(new
            { alreadyInTargetLanguage = false, translation = translated }) } });
    }));
    var ollama = new OllamaTranslator(http);
    Require(await ollama.TranslateAsync(compactOffer, "English", OllamaTranslator.RecommendedModel, default) == expectedOffer,
        "Keep spell power and bonus healing as different stats");
    Require(await ollama.TranslateAsync("чары 285 lvl на оружие", "English", OllamaTranslator.RecommendedModel, default) ==
        "285 Enchanting, offering weapon enchants.", "Interpret the number in the heading as a profession skill");
    Require(await ollama.TranslateAsync(source, "English", OllamaTranslator.RecommendedModel, default) == expected &&
        requests == 2, "Retry bad amounts and accept equivalent decimal punctuation");
    alwaysWrong = true;
    requests = 0;
    await ThrowsAsync<InvalidDataException>(() =>
        ollama.TranslateAsync(source, "English", OllamaTranslator.RecommendedModel, default));
    Require(requests == 2, "Reject changed amounts after one retry");
}

static async Task TestGlossaryAsync()
{
    var requests = new List<string>();
    var dropMarker = false;
    var portalResponse = "";
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        var messages = body.GetProperty("messages");
        using var source = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        var reference = source.RootElement.GetProperty("referenceData").GetRawText();
        var text = source.RootElement.GetProperty("text").GetString()!;
        requests.Add(text);
        string translated;
        if (text == "Don't pull yet")
        {
            Require(reference.Contains("pull = пулить"), "Give the model matching contextual hints");
            Require(!reference.Contains("Deadmines ="), "Omit terms unrelated to the current chat");
            translated = "Пока не пуль";
        }
        else if (text == "RLGLOSS0END the recipe")
            translated = dropMarker ? "рецепт" : "RLGLOSS0END рецепт";
        else if (text == "WTB the recipe")
        {
            Require(reference.Contains("WTB = куплю"), "Retain the glossary when retrying without markers");
            translated = "куплю рецепт";
        }
        else if (text == "RLGLOSS0END порт в дарнас")
        {
            Require(reference.Contains("порт = portal"), "Resolve the portal abbreviation in a trade request");
            translated = portalResponse;
        }
        else if (text == "куплю порт в дарнас")
            translated = "Want to buy a portal to Darnassus.";
        else if (text == "prewtbpost and frobnicate")
        {
            Require(!reference.Contains("WTB =") && !reference.Contains("куплю"), "Whole-word boundaries");
            translated = "перевод по смыслу";
        }
        else
            throw new InvalidOperationException($"Unexpected model input: {text}");
        return Response(new { done = true, message = new { content = JsonSerializer.Serialize(new
        {
            alreadyInTargetLanguage = false, translation = translated
        }) } });
    }));
    var ollama = new OllamaTranslator(http);
    const string model = OllamaTranslator.RecommendedModel;
    Require(WowGlossary.Default.Entries.Count == GlossaryPack.BuiltIn.Entries.Length &&
        WowGlossary.Default.Entries.SelectMany(entry => entry.Forms.Keys).Distinct().Count() == 12 &&
        WowGlossary.Default.Entries.Count > WowGlossary.LegacyEntries.Count, "Embedded community glossary covers all Companion languages");
    foreach (var (text, target, expected) in new[]
    {
        (" wTb! ", "Russian", "куплю!"), ("ХИЛ", "English", "healer"),
        ("CaC", "Russian", "мили"), ("Heiler", "Russian", "хил"), ("mazmorra", "Russian", "подземелье"),
        ("灭团", "Russian", "вайп"), ("全滅", "Russian", "вайп"), ("дякую", "English", "thanks"),
        ("Данж!", "Russian", "Данж!"), ("спасибо!", "Ukrainian", "дякую!"),
        ("го", "English", "Let's go"), ("Го!", "English", "Let's go!"), ("Го!", "Russian", "Го!"),
        ("виклик", "English", "weekly quest"), ("уиклики", "English", "weekly quests"),
        ("дэйлик", "English", "daily quest"), ("дейлики", "English", "daily quests"),
        ("ку", "English", "hi"), ("пон", "English", "got it"), ("сум плс", "English", "summon please"),
        ("кк", "English", "okay")
    })
        Require(await ollama.TranslateAsync(text, target, model, default) == expected, $"Glossary {text} to {target}");
    Require(requests.Count == 0, "Standalone known expressions use the local dictionary only");
    Require(!ollama.CanSkipTranslation("го", "English") && ollama.CanSkipTranslation("го", "Russian"),
        "Short invitations reach the incoming translation path for a different target language");
    Require(await ollama.TranslateAsync("Don't pull yet", "Russian", model, default) == "Пока не пуль", "Contextual term");
    Require(await ollama.TranslateAsync("prewtbpost and frobnicate", "Russian", model, default) == "перевод по смыслу", "Unknown phrasing");
    Require(await ollama.TranslateAsync("WTB the recipe", "Russian", model, default) == "куплю рецепт", "Exact glossary term in a sentence");
    dropMarker = true;
    Require(await ollama.TranslateAsync("WTB the recipe", "Russian", model, default) == "куплю рецепт", "Fallback when a model drops a marker");
    Require(requests.TakeLast(2).SequenceEqual(["RLGLOSS0END the recipe", "WTB the recipe"]), "One retry when markers are missing");
    foreach (var duplicate in new[] { "Want to buy, Darnassus", "WTB a portal to Darnassus",
        "stands for WTB a portal to Darnassus", "means want to buy a portal to Darnassus" })
    {
        portalResponse = $"RLGLOSS0END {duplicate}";
        Require(await ollama.TranslateAsync("куплю порт в дарнас", "English", model, default) == "Want to buy a portal to Darnassus.",
            "Retry when the model repeats the wording of a marker");
        Require(requests.TakeLast(2).SequenceEqual(["RLGLOSS0END порт в дарнас", "куплю порт в дарнас"]),
            "Retry a repeated substitution once without markers");
    }

    var queue = new TranslationQueue(ollama, () => ollama.Glossary.Revision);
    Require(await queue.TranslateAsync("LFM", "Russian", model, true, default) == "ищем игроков", "Cache built-in output");
    var lfm = WowGlossary.Default.Entries.Single(entry => entry.Id == "lfm");
    var forms = new Dictionary<string, GlossaryForm>(lfm.Forms) { ["ru"] = new("добираем в группу", ["лфм"]) };
    ollama.Glossary = new WowGlossary(WowGlossary.Default.Entries.Select(entry => entry.Id == lfm.Id ? entry with { Forms = forms } : entry), 1);
    Require(await queue.TranslateAsync("LFM", "Russian", model, true, default) == "добираем в группу", "Saved custom preference replaces a cached translation");
}

static async Task TestGlossaryPacksAsync()
{
    using var resource = typeof(GlossaryPack).Assembly.GetManifestResourceStream("RuneLingo.Core.Resources.CommunityGlossary.json")!;
    using var raw = await JsonDocument.ParseAsync(resource);
    var dictionary = WowGlossary.Default;
    var inlineTrade = dictionary.Analyze("давай я тебе лодку продам за 30 серебра", "English", "ru");
    Require(inlineTrade.Terms.Any(term => term.Text == "продам" && !term.Exact),
        "A sale inside a sentence is a hint, so the model can translate it once in the right place");
    foreach (var check in raw.RootElement.GetProperty("validationCases").EnumerateArray())
    {
        var from = check.GetProperty("from").GetString();
        var to = check.GetProperty("to").GetString();
        var language = TranslationLanguages.All.Single(item => TranslationLanguages.TagFor(item.Name) == to).Name;
        var text = check.GetProperty("source").GetString()!;
        var id = check.GetProperty("id").GetString();
        var result = dictionary.Analyze(text, language, from);
        foreach (var entry in check.GetProperty("expectedHints").EnumerateArray())
            Require(result.RecognizedIds.Contains(entry.GetString()!), $"Expected {entry} in {id}");
        if (check.TryGetProperty("excludedHints", out var excluded))
            foreach (var entry in excluded.EnumerateArray())
                Require(!result.RecognizedIds.Contains(entry.GetString()!), $"Exclude {entry} from {id}");
        Require(result.Examples.All(example => !string.Equals(example.Source, text, StringComparison.OrdinalIgnoreCase)),
            $"Evaluation lines are independent of reference examples ({id})");
    }

    var first = new GlossaryPack(1, "share-one", 1, "wow-forever", "One", [
        new("lfm", "hint", new() { ["ru"] = new("ищем в рейд", ["лфм"]), ["es"] = new("buscamos gente", []) }),
        new("local.route", "hint", new() { ["en"] = new("book run", []), ["ru"] = new("ран за книгой", []) })
    ]);
    var second = first with { PackId = "share-two", Entries = [
        new("local.books", "hint", new() { ["en"] = new("book run", []), ["ru"] = new("забег за книгами", []) })
    ] };
    var personal = new GlossaryOverride("lfm", null, new() { ["ru"] = new("добор", ["добираем"]) });
    var backup = new GlossaryBackup(GlossaryPack.BackupKind, 1, [first, second], [personal]);
    var serialized = GlossaryPack.Parse(GlossaryPack.Serialize(backup)).Backup!;
    var merged = WowGlossary.FromPacks(serialized.Packs, serialized.Personal, 5);
    Require(merged.Entries.Single(entry => entry.Id == "lfm").Forms["ru"].Translation == "добор", "Personal translation wins");
    Require(merged.Entries.Single(entry => entry.Id == "lfm").Forms["es"].Translation == "buscamos gente", "Unedited package language survives");
    Require(merged.Find("book run", "Russian", "en").Single().Translation == "забег за книгами", "Higher-priority pack wins");
    Require(GlossaryPack.Parse(GlossaryPack.Serialize(first)).Pack?.PackId == first.PackId, "Portable pack round trip");
    await ThrowsAsync<InvalidDataException>(() => Task.Run(() => GlossaryPack.Parse(
        GlossaryPack.Serialize(first with { SchemaVersion = 2 }))));
    await ThrowsAsync<InvalidDataException>(() => Task.Run(() => GlossaryPack.Parse(
        """{"schemaVersion":1,"schemaVersion":2}"""u8.ToArray())));

    var requests = new List<string>();
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        var messages = body.GetProperty("messages");
        var rules = messages[0].GetProperty("content").GetString()!;
        using var data = JsonDocument.Parse(messages[1].GetProperty("content").GetString()!);
        var source = data.RootElement.GetProperty("text").GetString()!;
        requests.Add(source);
        Require(rules.Contains("player and guild names") && rules.Contains("Never add greetings"), "Shared chat style");
        if (source.Contains("BRD full run"))
        {
            var reference = data.RootElement.GetProperty("referenceData");
            var terms = reference.GetProperty("terms").EnumerateArray().Select(term => term.GetString()!).ToArray();
            Require(terms.Any(term => term.Contains("HoJ = Рука правосудия")), "Keep the ambiguous loot term within the hint budget");
            Require(terms.Count(term => !term.StartsWith("RLGLOSS", StringComparison.Ordinal)) <= 5, "Limit ordinary hints");
            Require(reference.GetProperty("examples").GetArrayLength() is > 0 and <= 2, "Include only relevant examples");
            Require(!rules.Contains("HoJ =") && !reference.GetRawText().Contains("Глас истины"), "Reference stays out of trusted instructions");
        }
        if (source.Contains("do RLGLOSS0END"))
            Require(data.RootElement.GetProperty("referenceData").GetProperty("examples").GetArrayLength() == 0,
                "Unresolved abbreviations must not pick potentially disambiguating examples");
        if (source.Contains("#boots"))
        {
            var repairing = rules.Contains("exactly 1 hashtags");
            if (repairing)
                Require(data.RootElement.GetProperty("referenceData").GetProperty("examples").GetArrayLength() == 0,
                    "The hashtag retry drops examples that could introduce unrelated details");
            var content = JsonSerializer.Serialize(new
                { alreadyInTargetLanguage = false, translation = repairing ? "Ищу зачарователя для #сапог" : "Ищу зачарователя" });
            return Response(new { done = true, message = new { content } });
        }
        var translation = source.Contains("LFG") && source.Contains("need a healer") ? "Ищу группу, нужен хил." :
            source.Contains("RLGLOSS0END") ? "Можно RLGLOSS0END" :
            rules.Contains("feminine agreement") ? "Я пришла" : "Я на месте";
        return Response(new { done = true, message = new { content = JsonSerializer.Serialize(new
            { alreadyInTargetLanguage = false, translation }) } });
    }));
    var translator = new OllamaTranslator(http);
    const string model = OllamaTranslator.RecommendedModel;
    await translator.TranslateAsync("LFM 1 tank 1 heal BRD full run, HR HoJ, pst", "Russian", model, default);
    Require(await translator.TranslateAsync("Can we do HoJ?", "Russian", model, default) == "Можно HoJ",
        "Preserve an unresolved abbreviation through a model request");
    Require(await translator.TranslateAsync("LFG DM, need a healer.", "Russian", model, default) == "ищу группу DM, нужен хил.",
        "Keep an unresolved abbreviation when the model drops it even on a retry");
    var queue = new TranslationQueue(translator);
    Require(await queue.TranslateAsync("I've arrived.", "Russian", model, true, default) == "Я на месте", "Default neutral voice");
    Require(await queue.TranslateAsync("I've arrived.", "Russian", model, true, default, TranslationVoice.Feminine) == "Я пришла",
        "Outgoing profile gets a separate cache entry");
    Require(await translator.TranslateAsync("Need an enchanter for #boots", "Russian", model, default) == "Ищу зачарователя для #сапог",
        "Retry an answer that lost a hashtag");
    Require(ChatLanguage.Analyze("Potrzebujemy dwóch łowców do grupy.", "Russian").SourceTag == "pl",
        "Use the Polish glossary when OS language detection mistakes Polish for English");
    Require(requests.Count == 8, "Successful requests plus two on the ambiguous message and one retry for a hashtag");
}

static async Task TestLanguageSelectionAsync()
{
    var requests = 0;
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        requests++;
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        using var data = JsonDocument.Parse(body.GetProperty("messages")[1].GetProperty("content").GetString()!);
        var source = data.RootElement.GetProperty("text").GetString();
        var target = data.RootElement.GetProperty("targetLanguage").GetString();
        var sourceHint = data.RootElement.GetProperty("sourceLanguageHint").GetString();
        var translation = (source, target) switch
        {
            ("bonjour tank", "French") => null,
            ("On cherche un soigneur pour le donjon.", "Russian") => "Ищем хила в подземелье.",
            ("Hallo zusammen, wer braucht einen Heiler?", "Russian") => "Всем привет, кому нужен хил?",
            ("v sredu reset", "Russian") => "в среду сброс",
            ("привет", "Ukrainian") when sourceHint == "ru" => "привіт",
            ("Привет!", "Ukrainian") when sourceHint == "ru" => "Привіт!",
            ("привіт", "Russian") when sourceHint == "uk" => "привет",
            ("Hello", "Ukrainian") when sourceHint == "en" => "Привіт",
            ("this?", "Russian") => "это?",
            ("Bad reply", "Russian") => "{}",
            _ => throw new InvalidOperationException($"Unexpected model input: {source} ({target})")
        };
        var content = source == "Bad reply" ? "{}" : JsonSerializer.Serialize(new
        {
            alreadyInTargetLanguage = translation is null, translation = translation ?? ""
        });
        return Response(new { done = true, message = new { content } });
    }));
    var ollama = new OllamaTranslator(http);
    const string bow = "|cnIQ3:|Hitem:22318|h[Длинный лук Мальдена]|h|r";
    foreach (var (text, target) in new[]
    {
        ("  спасибо! ", "Russian"),
        ("чисто идешь этот страт с рандомами где танк вайбит XDDDD", "Russian"),
        ($"где взять {bow}?", "Russian"),
        (bow, "English"),
        ("Привет!", "Russian"),
        ("Привіт!", "Ukrainian"),
        ("давай", "Ukrainian"),
        ("Merci beaucoup !", "French"),
        ("Vielen Dank!", "German")
    })
        Require(await ollama.TranslateAsync(text, target, "test", default) == text, "Preserve original for a known target-language message");
    Require(requests == 0, "Known target-language and link-only chat never reaches Ollama");

    foreach (var (text, target, expected) in new[]
    {
        ("bonjour tank", "French", "bonjour tank"),
        ("On cherche un soigneur pour le donjon.", "Russian", "Ищем хила в подземелье."),
        ("Hallo zusammen, wer braucht einen Heiler?", "Russian", "Всем привет, кому нужен хил?"),
        ("v sredu reset", "Russian", "в среду сброс"),
        ("привет", "Ukrainian", "привіт"),
        ("Привет!", "Ukrainian", "Привіт!"),
        ("спасибо", "Ukrainian", "дякую"),
        ("привіт", "Russian", "привет"),
        ("Hello", "Ukrainian", "Привіт"),
        ($"{bow} this?", "Russian", $"{bow} это?")
    })
        Require(await ollama.TranslateAsync(text, target, "test", default) == expected, "Use the target language without a separate detection request");
    Require(requests == 18, "One generation per ambiguous or foreign message outside the glossary");
    if (OperatingSystem.IsWindows())
    {
        foreach (var (text, target) in new[]
        {
            ("Ank Rid по средам после дт", "Russian"),
            ("On cherche un soigneur pour le donjon.", "French"),
            ("Hallo zusammen, wer braucht einen Heiler?", "German")
        })
            Require(ChatLanguage.CanSkipTranslation(text, target), "Windows detects longer chat already in the target language");
    }
    await ThrowsAsync<JsonException>(() => ollama.TranslateAsync("Bad reply", "Russian", "test", default));
    Require(!ChatLanguage.CanSkipTranslation("где знайти цей предмет?", "Russian"), "Ukrainian text can still be sent to the model");
    Require(!ChatLanguage.CanSkipTranslation("спасибо, can you heal?", "Russian"), "Mixed chat can still be sent to the model");
}

static async Task TestModelsAsync()
{
    var pulls = new List<string>();
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/tags")
        {
            return Response(new { models = new[]
            {
                new { name = "gpt-oss:120b-cloud", size = 1L },
                new { name = "qwen3:4b-instruct", size = 2500000000L }
            } });
        }
        Require(request.RequestUri?.AbsolutePath == "/api/pull", "Model pull endpoint");
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        Require(body.GetProperty("stream").GetBoolean(), "Pull progress is streamed");
        pulls.Add(body.GetProperty("model").GetString()!);
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"status\":\"downloading\",\"completed\":7,\"total\":10}\n{\"status\":\"success\"}\n")
        };
    }));
    var ollama = new OllamaTranslator(http);
    Require((await ollama.ListModelsAsync(default)).Single().Name == OllamaTranslator.RecommendedModel, "Only local models");
    var progress = new InlineProgress<ModelDownload>();
    await ollama.DownloadAsync(OllamaModelName.HyMtSmall, progress, default);
    Require(progress.Items.SequenceEqual([new ModelDownload("downloading", 7, 10), new ModelDownload("success", 0, 0)]),
        "NDJSON download progress");
    const string customModel = "custom/model:tag";
    await ollama.DownloadAsync(customModel, new InlineProgress<ModelDownload>(), default);
    await ThrowsAsync<ArgumentException>(() => ollama.DownloadAsync("gpt-oss:120b-cloud", progress, default));
    await ThrowsAsync<ArgumentException>(() => ollama.DownloadAsync("https://example.com/model", progress, default));
    Require(pulls.SequenceEqual([OllamaModelName.HyMtSmall, customModel]), "Pull the requested local model only");
    Require(OllamaModelName.Matches("registry.ollama.ai/library/qwen3:latest", "qwen3"), "Match the default namespace and tag");
    Require(OllamaModelName.Matches(OllamaModelName.HyMtSmall, OllamaModelName.HyMtSmall.ToLowerInvariant()), "Match installed HF case");
    Require(!OllamaModelName.Matches("qwen3:0.6b", "qwen3:4b-instruct"), "Keep different versions separate");
}

static async Task TestModelUnloadAsync()
{
    var unloaded = new System.Collections.Concurrent.ConcurrentBag<string>();
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        switch (request.RequestUri?.AbsolutePath)
        {
            case "/api/show":
                return Response(new { });
            case "/api/chat":
                return Response(new { done = true, message = new { content = "{\"alreadyInTargetLanguage\":false,\"translation\":\"We need a healer\"}" } });
            case "/api/generate":
                var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
                Require(body.GetProperty("prompt").GetString() == "" &&
                    body.GetProperty("keep_alive").GetInt32() == 0, "Request immediate unload without generating text");
                unloaded.Add(body.GetProperty("model").GetString()!);
                return Response(new { done = true, done_reason = "unload" });
            default:
                throw new InvalidOperationException("Unexpected Ollama endpoint.");
        }
    }));

    await new OllamaTranslator(http).UnloadUsedModelsAsync(default);
    Require(unloaded.IsEmpty, "A session without translations sends no unload requests");

    var ollama = new OllamaTranslator(http);
    const string source = "Нам срочно нужен опытный лекарь.";
    await ollama.TranslateAsync(source, "English", "qwen3:4b-instruct", default);
    await ollama.TranslateAsync(source, "English", "qwen3:0.6b", default);
    await ollama.UnloadUsedModelsAsync(default);
    Require(unloaded.Order().SequenceEqual(["qwen3:0.6b", "qwen3:4b-instruct"]),
        "Unload both models used in the session");
}

static async Task TestSpecializedModelsAsync()
{
    const string item = "|cnIQ3:|Hitem:22318|h[Длинный лук Мальдена]|h|r";
    var generations = 0;
    using var http = new HttpClient(new TestHttp(async (request, token) =>
    {
        if (request.RequestUri?.AbsolutePath == "/api/show")
            return Response(new { capabilities = new[] { "completion" } });
        var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken: token);
        var model = body.GetProperty("model").GetString();
        generations++;
        if (model == OllamaModelName.TranslateGemma)
        {
            Require(request.RequestUri?.AbsolutePath == "/api/chat", "TranslateGemma uses a chat template");
            var messages = body.GetProperty("messages");
            var prompt = messages[0].GetProperty("content").GetString()!;
            Require(messages.GetArrayLength() == 1 && messages[0].GetProperty("role").GetString() == "user", "One user prompt for TranslateGemma");
            Require(!body.TryGetProperty("format", out _), "Receive a plain translation");
            if (prompt.EndsWith("\n\n\nПривет, хил!"))
            {
                Require(prompt.Contains("хил = хіл"), "TranslateGemma sees relevant glossary hints");
                return Response(new { done = true, message = new { content = "Привіт, хіл!" } });
            }
            Require(prompt.Contains("Russian (ru) to Ukrainian (uk)") && prompt.EndsWith("\n\n\nПривет!"), "Use detected source and target tags");
            return Response(new { done = true, message = new { content = "Привіт!" } });
        }

        Require(request.RequestUri?.AbsolutePath == "/api/generate" && body.GetProperty("raw").GetBoolean(), "Hy-MT3 uses a raw template");
        var hyPrompt = body.GetProperty("prompt").GetString()!;
        var correctTemplate = model == OllamaModelName.HyMtSmall
            ? hyPrompt.StartsWith("<｜hy_begin▁of▁sentence｜><｜hy_User｜>") && hyPrompt.EndsWith("<｜hy_Assistant｜>")
            : hyPrompt.StartsWith("<|startoftext|>") && hyPrompt.EndsWith("<|extra_0|>");
        Require(correctTemplate, "Use the template specific to each Hy-MT3 model");
        Require(hyPrompt.Contains("into Russian") && hyPrompt.Contains("RLGLOSS0END stands for куплю") &&
            hyPrompt.Contains("RLGLOSS0END RLTERM0END, проверка"), "Target language, WoW glossary and protected link");
        return Response(new { done = true, response = "RLGLOSS0END RLTERM0END, проверка" });
    }));
    var ollama = new OllamaTranslator(http);
    foreach (var model in new[] { OllamaModelName.HyMtSmall, OllamaModelName.HyMtLarge })
        Require(await ollama.TranslateAsync($"WTB {item}, проверка", "Russian", model, default) == $"куплю {item}, проверка",
            "Restore an exact game link after Hy-MT3");
    Require(await ollama.TranslateAsync("Привет!", "Ukrainian", OllamaModelName.TranslateGemma, default) == "Привіт!",
        "TranslateGemma returns plain text");
    Require(await ollama.TranslateAsync("Привет, хил!", "Ukrainian", OllamaModelName.TranslateGemma, default) == "Привіт, хіл!",
        "TranslateGemma applies hints in a full sentence");
    Require(await ollama.TranslateAsync("Привіт!", "Ukrainian", OllamaModelName.TranslateGemma, default) == "Привіт!" &&
        generations == 4, "Preserve text already in the target language");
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

sealed class TestTranslator(Func<string, string, string, CancellationToken, Task<string>> translate) : ITranslator
{
    public Task<string> TranslateAsync(string text, string language, string model, CancellationToken cancellationToken) =>
        translate(text, language, model, cancellationToken);
}

sealed class RelayTestClock : TimeProvider
{
    public long Seconds { get; set; }
    public override long TimestampFrequency => 1;
    public override long GetTimestamp() => Seconds;
}
