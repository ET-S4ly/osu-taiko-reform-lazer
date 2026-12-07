using System.Globalization;
using System.Text.Json;
using Jint;
using osu.Game.Beatmaps;
using osu.Game.Extensions;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Taiko.Objects;
using osu.Game.Utils;

namespace TaikoLazerPreview;

internal enum NoteKind
{
    Don,
    Kat,
    Roll,
    Swell,
}

internal readonly record struct PreviewNote(double Time, double End, NoteKind Kind, bool Strong);

internal sealed record ReformRating(double Dan, string Grade, string Keytype, double Nps);

internal sealed record PreviewChart(
    PreviewNote[] Notes,
    string ModLabel,
    double? Rate,
    double OverallDifficulty,
    ReformRating? Reform);

internal static class ReformAnalysis
{
    private static readonly JsonSerializerOptions json_options = new(JsonSerializerDefaults.Web);

    public static PreviewChart Load(WorkingBeatmap working, RulesetInfo ruleset, Mod[] mods, CancellationToken token, string algorithmDirectory)
    {
        var playable = working.GetPlayableBeatmap(ruleset, mods, token);
        double? rate = mods.OfType<IApplicableToRate>().All(mod => mod is ModRateAdjust)
            ? ModUtils.CalculateRateWithMods(mods)
            : null;
        double od = playable.Difficulty.OverallDifficulty;

        var notes = new List<PreviewNote>();
        foreach (var hitObject in playable.HitObjects)
        {
            token.ThrowIfCancellationRequested();
            switch (hitObject)
            {
                case Hit hit:
                    notes.Add(new PreviewNote(hit.StartTime, hit.StartTime, hit.Type == HitType.Rim ? NoteKind.Kat : NoteKind.Don, hit.IsStrong));
                    break;

                case DrumRoll roll:
                    notes.Add(new PreviewNote(roll.StartTime, roll.EndTime, NoteKind.Roll, roll.IsStrong));
                    break;

                case Swell swell:
                    notes.Add(new PreviewNote(swell.StartTime, swell.EndTime, NoteKind.Swell, false));
                    break;
            }
        }

        string modLabel = mods.Length == 0 ? "NM" : string.Join(" ", mods.Select(mod => mod.Acronym));
        if (rate.HasValue && rate.Value != 1)
            modLabel += $" {rate.Value.ToString("0.00", CultureInfo.InvariantCulture)}×";

        var hits = notes
                   .Where(note => note.Kind is NoteKind.Don or NoteKind.Kat)
                   .Select(note => new { note.Time, Colour = note.Kind == NoteKind.Kat ? 1 : 0, Big = note.Strong })
                   .ToArray();

        ReformRating? rating = null;
        var beatmapFile = working.BeatmapSetInfo.Files.FirstOrDefault(file => file.File.Hash == working.BeatmapInfo.Hash)?.File;
        if (rate.HasValue && hits.Length > 0 && beatmapFile is not null)
        {
            using var stream = working.GetStream(beatmapFile.GetStoragePath());
            if (stream is not null)
            {
                using var reader = new StreamReader(stream);
                var request = JsonSerializer.Serialize(new { Osu = reader.ReadToEnd(), Rate = rate.Value, Od = od, Hits = hits }, json_options);
                rating = Evaluate(request, token, algorithmDirectory);
            }
        }

        return new PreviewChart(notes.OrderBy(note => note.Time).ToArray(), modLabel, rate, od, rating);
    }

    private static ReformRating? Evaluate(string request, CancellationToken token, string algorithmDirectory)
    {
        using var engine = new Engine(options =>
        {
            options.EnableModules(algorithmDirectory);
            options.CancellationToken(token);
        });
        var module = engine.Modules.Import("./reform/evaluate.mjs");
        string result = engine.Invoke(module.Get("evaluateJson"), request).AsString();
        return JsonSerializer.Deserialize<ReformRating>(result, json_options);
    }
}
