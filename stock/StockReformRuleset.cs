using System.Runtime.Loader;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Taiko;
using osu.Game.Rulesets.UI;
using osu.Game.Screens.Select;

namespace TaikoLazerPreview;

public sealed class StockReformRuleset : Ruleset
{
    private readonly TaikoRuleset taiko = new TaikoRuleset();

    public override string ShortName => "reform-preview";
    public override string Description => "Reform Preview";
    public override string RulesetAPIVersionSupported => CURRENT_RULESET_API_VERSION;

    public override IEnumerable<Mod> GetModsFor(ModType type) => taiko.GetModsFor(type);

    public override IBeatmapConverter CreateBeatmapConverter(IBeatmap beatmap) => taiko.CreateBeatmapConverter(beatmap);

    public override DifficultyCalculator CreateDifficultyCalculator(IWorkingBeatmap beatmap) => taiko.CreateDifficultyCalculator(beatmap);

    public override DrawableRuleset CreateDrawableRulesetWith(IBeatmap beatmap, IReadOnlyList<Mod>? mods = null)
        => taiko.CreateDrawableRulesetWith(beatmap, mods);

    public override Drawable CreateIcon() => new PreviewIcon(taiko.CreateIcon());
}

internal partial class PreviewIcon : CompositeDrawable
{
    public PreviewIcon(Drawable icon)
    {
        icon.RelativeSizeAxes = Axes.Both;
        AddInternal(icon);
    }

    [BackgroundDependencyLoader(true)]
    private void load(OsuGame? game, GameHost? host)
    {
        if (game is not null && host is not null)
            StockMount.Schedule(game, host);
    }
}

internal static class StockMount
{
    private const string supportDirectory = "ReformPreview-2026.1117.0";

    public static void Schedule(OsuGame game, GameHost host)
    {
        host.UpdateThread.Scheduler.Add(() =>
        {
            try
            {
                if (game.ScreenStack?.Parent is not Container<Drawable> screen)
                {
                    Logger.Log("Reform Preview is waiting for the song selection container.");
                    return;
                }

                if (screen.Children.OfType<StockReformHost>().Any())
                    return;

                string rulesets = Path.GetDirectoryName(typeof(StockReformRuleset).Assembly.Location)!;
                string directory = Path.Combine(rulesets, supportDirectory);
                string ratingFile = Path.Combine(rulesets, "ReformPreview-data", "ratings.json");
                var context = AssemblyLoadContext.GetLoadContext(typeof(StockReformRuleset).Assembly)!;
                foreach (string name in new[] { "Acornima.dll", "Jint.dll" })
                    context.LoadFromAssemblyPath(Path.Combine(directory, name));

                screen.Add(new StockReformHost(game, directory, ratingFile));
                Logger.Log("Reform Preview attached to stock song selection.");
            }
            catch (Exception exception)
            {
                Logger.Log($"Reform Preview could not attach to song selection. {exception.Message}", level: LogLevel.Important);
            }
        });
    }
}

internal partial class StockReformHost : CompositeDrawable
{
    private readonly OsuGame game;
    private readonly ReformPanel panel;

    public StockReformHost(OsuGame game, string directory, string ratingFile)
    {
        this.game = game;
        RelativeSizeAxes = Axes.Both;
        Depth = -0.5f;
        AddInternal(panel = new ReformPanel(directory, ratingFile));
    }

    protected override void Update()
    {
        base.Update();
        var selection = game.ScreenStack.CurrentScreen as SoloSongSelect;
        panel.Attach(selection is { IsLoaded: true } ? selection : null);
    }
}
