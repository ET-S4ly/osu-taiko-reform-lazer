using osu.Game.Beatmaps;
using osu.Game.Online.API;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Taiko;
using osu.Game.Scoring;
using osu.Game.Screens.Select;
using osu.Game.Utils;

namespace TaikoLazerPreview;

internal static class RatingInput
{
    public static RatedPlayer? GetProfilePlayer(IAPIProvider api)
    {
        var user = api.LocalUser.Value;
        return api.IsLoggedIn && user is { Id: > 0 } && !string.IsNullOrWhiteSpace(user.Username)
            ? new RatedPlayer(user.Username, user.Id)
            : null;
    }

    public static PlayerRating Capture(SoloSongSelect select, IAPIProvider api, decimal rating, string? offlineNickname)
    {
        var ruleset = select.Ruleset.Value;
        if (select.Beatmap.IsDefault || ruleset.ShortName != TaikoRuleset.SHORT_NAME)
            throw new InvalidOperationException("Select an osu!taiko difficulty before saving.");

        var player = GetProfilePlayer(api);
        if (player is null)
        {
            if (string.IsNullOrWhiteSpace(offlineNickname))
                throw new ArgumentException("Enter a player nickname.", nameof(offlineNickname));

            player = new RatedPlayer(offlineNickname.Trim(), null);
        }

        var working = select.Beatmap.Value;
        var info = working.BeatmapInfo;
        var metadata = working.Metadata;
        var selection = new RatedBeatmap(
            Title: string.IsNullOrWhiteSpace(metadata.TitleUnicode) ? metadata.Title : metadata.TitleUnicode,
            Artist: string.IsNullOrWhiteSpace(metadata.ArtistUnicode) ? metadata.Artist : metadata.ArtistUnicode,
            Difficulty: info.DifficultyName,
            Checksum: info.Hash,
            OnlineBeatmapId: info.OnlineID > 0 ? info.OnlineID : null,
            OnlineBeatmapSetId: working.BeatmapSetInfo.OnlineID > 0 ? working.BeatmapSetInfo.OnlineID : null,
            OriginalOd: info.Difficulty.OverallDifficulty);

        var mods = select.Mods.Value;
        var ratedMods = mods.Select(mod => new RatedMod(mod.Acronym, snapshotSettings(mod))).ToArray();
        double? clockRate = mods.OfType<IApplicableToRate>().All(mod => mod is ModRateAdjust)
            ? ModUtils.CalculateRateWithMods(mods)
            : null;
        var appliedDifficulty = new BeatmapDifficulty(info.Difficulty);
        foreach (var mod in mods.OfType<IApplicableToDifficulty>())
            mod.ApplyToDifficulty(appliedDifficulty);
        double effectiveOd = ruleset.CreateInstance().GetAdjustedDisplayDifficulty(info, mods).OverallDifficulty;

        return new PlayerRating(rating, player, DateTimeOffset.UtcNow, selection, ratedMods, effectiveOd, clockRate, appliedDifficulty.OverallDifficulty);
    }

    private static IReadOnlyDictionary<string, object?> snapshotSettings(Mod mod)
    {
        // Include the actual values of default settings as well as custom settings.
        var settings = ((IConfiguredMod)mod).Settings.ToDictionary(
            setting => setting.Key,
            setting => setting.Value is Enum option ? option.ToString() : (object?)setting.Value,
            StringComparer.Ordinal);

        // Also cover rate-adjusting mods that do not expose a configurable speed in the UI.
        if (mod is ModRateAdjust rate)
            settings["speed_change"] = rate.SpeedChange.Value;

        return settings;
    }
}
