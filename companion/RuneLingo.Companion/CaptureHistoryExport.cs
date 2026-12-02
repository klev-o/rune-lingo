using System.Text;
using RuneLingo.Core;

namespace RuneLingo.Companion;

internal static class CaptureHistoryExport
{
    internal static async Task WriteAsync(string path, IReadOnlyList<(ChatMessage Message, string? Translation)> messages,
        CancellationToken token)
    {
        var directory = Path.GetDirectoryName(path) ?? throw new IOException("Invalid export path.");
        var temporary = Path.Combine(directory, $".runelingo-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.Asynchronous))
            {
                created = true;
                await using var writer = new StreamWriter(file, new UTF8Encoding(false));
                foreach (var (message, translation) in messages)
                {
                    await writer.WriteLineAsync(WowMarkup.ToExportText(message.ToString()).AsMemory(), token);
                    if (translation is not null)
                        await writer.WriteLineAsync($"↳ {WowMarkup.ToExportText(translation)}".AsMemory(), token);
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
