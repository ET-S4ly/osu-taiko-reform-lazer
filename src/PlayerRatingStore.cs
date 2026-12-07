using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TaikoLazerPreview;

internal sealed record RatedPlayer(string Nickname, int? OnlineId);

internal sealed record RatedBeatmap(
    string Title,
    string Artist,
    string Difficulty,
    string Checksum,
    int? OnlineBeatmapId = null,
    int? OnlineBeatmapSetId = null,
    double? OriginalOd = null);

internal sealed record RatedMod(string Acronym, IReadOnlyDictionary<string, object?> Settings);

internal sealed record PlayerRating(
    decimal Rating,
    RatedPlayer Player,
    DateTimeOffset RatedAtUtc,
    RatedBeatmap Beatmap,
    IReadOnlyList<RatedMod> Mods,
    double EffectiveOd,
    double? ClockRate = null,
    double? AppliedOd = null);

internal static class PlayerRatingStore
{
    private static readonly JsonSerializerOptions serializer_options = new(JsonSerializerDefaults.Web);
    private static readonly JsonWriterOptions writer_options = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Indented = true,
    };

    public static Task AppendAsync(string path, PlayerRating entry) => Task.Run(async () =>
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Keep the lock file in place so app instances always contend on the same file.
        using var writeLock = await acquireLock(path + ".lock").ConfigureAwait(false);
        using var existing = readExisting(path);
        string stagedPath = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            using (var staged = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var writer = new Utf8JsonWriter(staged, writer_options);
                writer.WriteStartArray();
                if (existing is not null)
                {
                    foreach (var rating in existing.RootElement.EnumerateArray())
                        rating.WriteTo(writer);
                }

                JsonSerializer.Serialize(writer, entry with { RatedAtUtc = entry.RatedAtUtc.ToUniversalTime() }, serializer_options);
                writer.WriteEndArray();
                writer.Flush();
                staged.Flush(flushToDisk: true);
            }

            if (existing is null)
                File.Move(stagedPath, path);
            else
                File.Replace(stagedPath, path, null);
        }
        finally
        {
            if (File.Exists(stagedPath))
                File.Delete(stagedPath);
        }
    });

    private static async Task<FileStream> acquireLock(string path)
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(3))
            {
                await Task.Delay(40).ConfigureAwait(false);
            }
        }
    }

    private static JsonDocument? readExisting(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var existing = JsonDocument.Parse(file);
            if (existing.RootElement.ValueKind == JsonValueKind.Array &&
                existing.RootElement.EnumerateArray().All(record => record.ValueKind == JsonValueKind.Object))
                return existing;

            existing.Dispose();
            throw new JsonException("Expected a JSON array of rating objects.");
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"The ratings file is invalid. Fix the JSON or move it aside before trying again. {path}", error);
        }
    }
}
