using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Logging;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Taiko;
using osu.Game.Screens.Select;
using osuTK;
using osuTK.Graphics;

namespace TaikoLazerPreview;

internal partial class ReformPanel : CompositeDrawable
{
    [Resolved]
    private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

    [Resolved]
    private IAPIProvider api { get; set; } = null!;

    private readonly OsuSpriteText title;
    private readonly OsuSpriteText rating;
    private readonly OsuSpriteText details;
    private readonly OsuTextBox personalRating;
    private readonly OsuTextBox offlineNickname;
    private readonly RoundedButton saveButton;
    private readonly OsuSpriteText ratingStatus;
    private readonly string algorithmDirectory;
    private readonly string ratingFile;
    private SoloSongSelect? screen;
    private IBindable<APIState>? loginState;
    private IBindable<APIUser>? localUser;
    private ModSettingChangeTracker? modSettings;
    private ScheduledDelegate? debounce;
    private CancellationTokenSource? calculation;
    private bool loggedSuccessfulRating;
    private bool savingRating;
    private long selectionRevision;

    internal event Action<PreviewChart, StarDifficulty?>? Rendered;

    public ReformPanel(string? algorithmDirectory = null, string? ratingFile = null)
    {
        this.algorithmDirectory = algorithmDirectory ?? AppContext.BaseDirectory;
        this.ratingFile = ratingFile ?? Path.Combine(AppContext.BaseDirectory, "reform-ratings.json");
        Anchor = Anchor.BottomLeft;
        Origin = Anchor.BottomLeft;
        Position = new Vector2(18, -79);
        RelativeSizeAxes = Axes.X;
        Size = new Vector2(0.43f, 130);
        Depth = -0.5f;
        Alpha = 0;
        AddInternal(new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 8,
            Children =
            [
                new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(19, 24, 38, 238) },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(10),
                    Children =
                    [
                        title = text(17, 0),
                        rating = text(15, 22),
                        details = text(13, 41),
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 28,
                            Y = 62,
                            Children =
                            [
                                personalRating = new OsuTextBox
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Size = new Vector2(0.35f, 28),
                                    PlaceholderText = "体感定数",
                                    LengthLimit = 30,
                                    CommitOnFocusLost = false,
                                },
                                offlineNickname = new OsuTextBox
                                {
                                    RelativeSizeAxes = Axes.X,
                                    RelativePositionAxes = Axes.X,
                                    X = 0.38f,
                                    Size = new Vector2(0.36f, 28),
                                    PlaceholderText = "离线昵称",
                                    LengthLimit = 60,
                                    CommitOnFocusLost = false,
                                    Alpha = 0,
                                },
                                saveButton = new RoundedButton
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Anchor = Anchor.TopRight,
                                    Origin = Anchor.TopRight,
                                    Size = new Vector2(0.22f, 28),
                                    BackgroundColour = new Color4(41, 77, 115, 255),
                                    Text = "保存",
                                    Action = savePersonalRating,
                                },
                            ],
                        },
                        ratingStatus = text(12, 94),
                    ],
                },
            ],
        });

        personalRating.OnCommit += (_, _) => savePersonalRating();
        offlineNickname.OnCommit += (_, _) => savePersonalRating();
    }

    private static OsuSpriteText text(float size, float y) => new()
    {
        Font = FontUsage.Default.With(size: size),
        Y = y,
        AllowMultiline = false,
    };

    protected override void LoadComplete()
    {
        base.LoadComplete();
        loginState = api.State.GetBoundCopy();
        localUser = api.LocalUser.GetBoundCopy();
        loginState.BindValueChanged(_ => Scheduler.AddOnce(updateRatingPlayer));
        localUser.BindValueChanged(_ => Scheduler.AddOnce(updateRatingPlayer));
        updateRatingPlayer();
    }

    public void Attach(SoloSongSelect? selection)
    {
        if (ReferenceEquals(screen, selection))
            return;

        detachScreen();
        screen = selection;
        if (screen is not null)
        {
            screen.Beatmap.ValueChanged += beatmapChanged;
            screen.Ruleset.ValueChanged += rulesetChanged;
            screen.Mods.ValueChanged += modsChanged;
        }

        updateModSettings(clearDetails: true);
    }

    private void detachScreen()
    {
        if (screen is null)
            return;

        screen.Beatmap.ValueChanged -= beatmapChanged;
        screen.Ruleset.ValueChanged -= rulesetChanged;
        screen.Mods.ValueChanged -= modsChanged;
        screen = null;
    }

    private void beatmapChanged(ValueChangedEvent<WorkingBeatmap> _) => refresh(clearDetails: true);

    private void rulesetChanged(ValueChangedEvent<RulesetInfo> _) => refresh(clearDetails: true);

    private void modsChanged(ValueChangedEvent<IReadOnlyList<Mod>> _) => updateModSettings();

    private void updateModSettings(bool clearDetails = false)
    {
        modSettings?.Dispose();
        modSettings = null;
        if (screen is not null)
        {
            modSettings = new ModSettingChangeTracker(screen.Mods.Value);
            modSettings.SettingChanged += _ => refresh();
        }

        refresh(clearDetails);
    }

    private void refresh(bool clearDetails = false)
    {
        debounce?.Cancel();
        calculation?.Cancel();
        calculation = null;
        selectionRevision++;
        personalRating.Text = "";
        ratingStatus.Text = "";

        if (screen is null || screen.Beatmap.IsDefault || screen.Ruleset.Value?.ShortName != TaikoRuleset.SHORT_NAME)
        {
            Hide();
            return;
        }

        var working = screen.Beatmap.Value;
        var ruleset = screen.Ruleset.Value;
        var mods = screen.Mods.Value.Select(mod => mod.DeepClone()).ToArray();
        title.Text = working.BeatmapInfo.GetDisplayTitle();
        rating.Text = "Reform · calculating";
        if (clearDetails)
            details.Text = "";
        Show();
        debounce = Scheduler.AddDelayed(() => start(working, ruleset, mods), SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);
    }

    private void updateRatingPlayer()
    {
        bool needsNickname = RatingInput.GetProfilePlayer(api) is null;
        offlineNickname.Alpha = needsNickname ? 1 : 0;
        personalRating.Width = needsNickname ? 0.35f : 0.73f;
    }

    private void savePersonalRating()
    {
        if (savingRating || screen is null || screen.Beatmap.IsDefault || screen.Ruleset.Value?.ShortName != TaikoRuleset.SHORT_NAME)
            return;

        string input = personalRating.Text.Trim().Replace(',', '.');
        if (!decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) || value <= 0)
        {
            ratingStatus.Text = "请输入正数，例如 6.75";
            return;
        }

        string nickname = offlineNickname.Text.Trim();
        if (RatingInput.GetProfilePlayer(api) is null && nickname.Length == 0)
        {
            updateRatingPlayer();
            ratingStatus.Text = "离线时请填写昵称";
            return;
        }

        PlayerRating record;
        try
        {
            record = RatingInput.Capture(screen, api, value, nickname);
        }
        catch (Exception exception)
        {
            Logger.Log($"Taiko Reform could not capture the selected rating. {exception.Message}", level: LogLevel.Important);
            ratingStatus.Text = "读取谱面或 Mod 失败，详见运行日志";
            return;
        }

        setRatingSaving(true);
        ratingStatus.Text = "正在保存…";
        _ = writePersonalRating(record, selectionRevision);
    }

    private async Task writePersonalRating(PlayerRating record, long revision)
    {
        bool saved = false;
        try
        {
            await PlayerRatingStore.AppendAsync(ratingFile, record).ConfigureAwait(false);
            saved = true;
        }
        catch (Exception exception)
        {
            Logger.Log($"Taiko Reform could not save the personal rating. {exception.Message}", level: LogLevel.Important);
        }

        Scheduler.Add(() =>
        {
            setRatingSaving(false);
            if (revision != selectionRevision)
                return;

            if (saved)
                personalRating.Text = "";

            ratingStatus.Text = saved ? "已保存到本地" : "保存失败，详见运行日志";
        });
    }

    private void setRatingSaving(bool saving)
    {
        savingRating = saving;
        saveButton.Enabled.Value = !saving;
        personalRating.ReadOnly = saving;
        offlineNickname.ReadOnly = saving;
    }

    private void start(WorkingBeatmap working, RulesetInfo ruleset, Mod[] mods)
    {
        var request = new CancellationTokenSource();
        calculation = request;
        _ = calculate(working, ruleset, mods, request);
    }

    private async Task calculate(WorkingBeatmap working, RulesetInfo ruleset, Mod[] mods, CancellationTokenSource request)
    {
        try
        {
            var previewTask = Task.Run(() => ReformAnalysis.Load(working, ruleset, mods, request.Token, algorithmDirectory), request.Token);
            var difficultyTask = difficultyCache.GetDifficultyAsync(working.BeatmapInfo, ruleset, mods, request.Token);
            await Task.WhenAll(previewTask, difficultyTask).ConfigureAwait(false);
            finish(request, () => display(previewTask.Result, difficultyTask.Result));
        }
        catch (Exception) when (request.IsCancellationRequested)
        {
            finish(request, null);
        }
        catch (Exception exception)
        {
            Logger.Log($"Taiko Reform preview could not be calculated. {exception.Message}", level: LogLevel.Important);
            finish(request, () => rating.Text = "Reform · unavailable");
        }
    }

    private void finish(CancellationTokenSource request, Action? update)
    {
        Scheduler.Add(() =>
        {
            if (ReferenceEquals(calculation, request))
            {
                calculation = null;
                if (!request.IsCancellationRequested)
                    update?.Invoke();
            }

            request.Dispose();
        });
    }

    private void display(PreviewChart chart, StarDifficulty? difficulty)
    {
        rating.Text = chart.Reform is { } reform
            ? $"Reform · {reform.Grade}  {reform.Dan:0.00}    {reform.Keytype}"
            : chart.Rate.HasValue ? "Reform · unavailable" : "Reform · variable clock rate";
        if (chart.Reform is not null && !loggedSuccessfulRating)
        {
            Logger.Log("Reform Preview rendered its first Taiko rating.");
            loggedSuccessfulRating = true;
        }
        string officialRating = difficulty is { } values ? $"{values.Stars:0.00}★    " : "";
        if (difficulty?.PerformanceAttributes is { } performance)
            officialRating += $"{performance.Total:0} pp    ";
        details.Text = $"{officialRating}OD {chart.OverallDifficulty:0.0}    {chart.ModLabel}";
        Rendered?.Invoke(chart, difficulty);
    }

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing)
        {
            detachScreen();
            loginState?.UnbindAll();
            localUser?.UnbindAll();
            modSettings?.Dispose();
            debounce?.Cancel();
            calculation?.Cancel();
            calculation = null;
        }

        base.Dispose(isDisposing);
    }
}
