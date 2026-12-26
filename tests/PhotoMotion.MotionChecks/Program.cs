using System.Drawing;
using PhotoMotion.P0;

var motion = new Motion(new(Motion.MinimumZoom, -1, 1), new(Motion.MaximumZoom, 1, -1), PanAxis.UpRight);
Size[] images = [new(1, 1), new(28, 8100), new(8192, 31), new(4000, 3000), new(2160, 3840)];
Size[] displays = [new(1080, 1920), new(2560, 1440), new(3840, 2160), new(5120, 1440)];
int checkedCrops = 0;

foreach (Size image in images)
foreach (Size display in displays)
{
    Check(motion.GetSourceCrop(image, display, -1) == motion.GetSourceCrop(image, display, 0), "Clamp motion start");
    Check(motion.GetSourceCrop(image, display, 2) == motion.GetSourceCrop(image, display, 1), "Clamp motion end");
    for (int i = 0; i <= 1000; i++)
    {
        RectangleF crop = motion.GetSourceCrop(image, display, i / 1000d);
        const float edgeTolerance = 0.001f;
        Check(crop.Width > 0 && crop.Height > 0 &&
            crop.Left >= -edgeTolerance && crop.Top >= -edgeTolerance &&
            crop.Right <= image.Width + edgeTolerance && crop.Bottom <= image.Height + edgeTolerance,
            $"Crop exceeds {image}, viewport {display}, progress {i}");
        double displayRatio = (double)display.Width / display.Height;
        Check(Math.Abs((crop.Width / crop.Height) / displayRatio - 1) < 0.00001, "Crop aspect ratio");
        checkedCrops++;
    }
}

Check(Motion.Ease(-1) == 0 && Motion.Ease(0) == 0 && Motion.Ease(0.5) == 0.5 &&
    Motion.Ease(1) == 1 && Motion.Ease(2) == 1, "Fade easing endpoints");

var random = new Random(123);
var seenAxes = new HashSet<PanAxis>();
var seenZoomDirections = new HashSet<bool>();
PanAxis? previousAxis = null;
for (int i = 0; i < 100; i++)
{
    Motion generated = Motion.Create(previousAxis, random);
    Check(generated.Axis != previousAxis, "Consecutive slides must change pan axis");
    Check(generated.Start.PanX == -generated.End.PanX && generated.Start.PanY == -generated.End.PanY,
        "Pan must cross the center");
    Check(Math.Max(Math.Abs(generated.End.PanX), Math.Abs(generated.End.PanY)) == 1,
        "Pan must reach the allowed endpoint on an active axis");
    seenAxes.Add(generated.Axis);
    seenZoomDirections.Add(generated.Start.Zoom < generated.End.Zoom);
    previousAxis = generated.Axis;
}
Check(seenAxes.Count == Enum.GetValues<PanAxis>().Length && seenZoomDirections.Count == 2,
    "Pan axis and zoom direction must vary");

TransitionKind? previousKind = null;
var seenKinds = new HashSet<TransitionKind>();
for (int i = 0; i < 100; i++)
{
    TransitionKind chosen = Transition.Choose(previousKind, random);
    Check(chosen != previousKind, "Consecutive transitions must change kind");
    seenKinds.Add(chosen);
    previousKind = chosen;
}
Check(seenKinds.Count == Enum.GetValues<TransitionKind>().Length, "All transition kinds must be selectable");

int checkedTransitions = 0;
foreach (Size display in displays.Append(new Size(1, 1)))
{
    var viewport = new Rectangle(-11, 17, display.Width, display.Height);
    foreach (TransitionKind kind in Enum.GetValues<TransitionKind>())
    {
        for (int i = 0; i <= 100; i++)
        {
            TransitionFrame frame = Transition.GetFrame(kind, viewport, i / 100d);
            Rectangle first = Rectangle.Intersect(frame.Outgoing, viewport);
            Rectangle second = Rectangle.Intersect(frame.Incoming, frame.IncomingClip);
            Rectangle overlap = Rectangle.Intersect(first, second);
            Check(Area(first) + Area(second) - Area(overlap) == Area(viewport), "Transition must cover viewport");
            Check(frame.IncomingOpacity is >= 0 and <= 1, "Transition opacity range");
            if (kind == TransitionKind.Push)
                Check(Area(overlap) == 0, "Pushed layers must share a boundary without overlap");
            if (i == 0)
                Check(frame.IncomingOpacity == 0 || Area(second) == 0, "Transition should start fully outgoing");
            if (i == 100)
                Check(frame.IncomingOpacity == 1 && second == viewport, "Transition should finish fully incoming");
            checkedTransitions++;
        }
    }
}
Console.WriteLine($"Passed {checkedCrops} crop samples, {checkedTransitions} transition samples, and variation checks.");
var original = new Size(6000, 4000);
var landscape = new Size(1920, 1080);
var portraitScreen = new Size(1080, 1920);
Check(PhotoSizing.HasOppositeOrientation(landscape, portraitScreen) &&
    PhotoSizing.HasOppositeOrientation(portraitScreen, landscape) &&
    !PhotoSizing.HasOppositeOrientation(new Size(1080, 1080), portraitScreen),
    "Only opposite landscape and portrait orientations use the blurred composition");
Check(PhotoSizing.FitCentered(landscape, portraitScreen) == new Rectangle(0, 656, 1080, 608) &&
    PhotoSizing.FitCentered(portraitScreen, landscape) == new Rectangle(656, 0, 608, 1080),
    "Opposite orientation foreground fits and centers on each axis");
var smallPhoto = new Size(800, 600);
Check(PhotoSizing.FitCentered(smallPhoto, landscape, maximumScale: 1) == new Rectangle(560, 240, 800, 600) &&
    PhotoSizing.FitCentered(smallPhoto, landscape) == new Rectangle(240, 0, 1440, 1080),
    "Centered small photos stay at native size while fit can enlarge them");
var animated = DisplayAppearance.Default.GetTarget(portraitScreen);
var staticFill = new DisplayAppearance(false, WallpaperLayout.Fill).GetTarget(portraitScreen);
Check(animated != staticFill && animated.ResolveLayout(landscape) == WallpaperLayout.Fit &&
    staticFill.ResolveLayout(landscape) == WallpaperLayout.Fill &&
    new DisplayAppearance(true, WallpaperLayout.Stretch).GetTarget(portraitScreen) == animated,
    "Same-size monitors can use different static layouts, and motion uses automatic framing");
RectangleF cover = PhotoSizing.GetCoverCrop(landscape, portraitScreen);
Check(Math.Abs(cover.Width / cover.Height - 1080f / 1920f) < 0.001f && cover.Height == 1080 &&
    Math.Abs(cover.Left + cover.Right - landscape.Width) < 0.001f,
    "Blur background uses a centered cover crop");
foreach (int seconds in new[] { 1, 3, 4, 41, 60, 90, PlaybackInterval.MaximumSeconds })
{
    var interval = new PlaybackInterval(seconds, UseMinutes: true);
    Check(PlaybackInterval.FromAmount(interval.Amount, minutes: true) == interval,
        "Changing units must preserve the interval in seconds");
}
Check(PlaybackInterval.FromAmount(1.5m, minutes: true).Seconds == 90 &&
    StartupOptions.Parse(["--duration", "90", "one.jpg"]) is { Duration: 90 } &&
    StartupOptions.Parse(["--duration", "0", "one.jpg"]) is null,
    "Custom intervals convert and accept valid CLI bounds");
Size small = PhotoSizing.GetOutputSize(original, new Size(1280, 720), 2);
Size large = PhotoSizing.GetOutputSize(original, new Size(3840, 2160), 2);
Size portrait = PhotoSizing.GetOutputSize(original, new Size(1080, 1920), 2);
Check(small.Width < portrait.Width && portrait.Width < large.Width, "Per-display cover allocation");
Check(large.Width >= 3840 && portrait.Height >= 1920, "Physical pixels and zoom allowance");
foreach (Size display in displays)
{
    Size image = PhotoSizing.GetOutputSize(new Size(16000, 16000), display, 4);
    Check(Area(new Rectangle(Point.Empty, image)) <= 8_000_000L && image.Width <= 8192 && image.Height <= 8192,
        "Combined texture size cap");
}
Check(PhotoSizing.GetOutputSize(new Size(10, 20), new Size(3840, 2160), 1) == new Size(10, 20),
    "Decoder must not enlarge the source image");
Console.WriteLine("Passed per-display texture sizing and memory budget checks.");
StartupOptions? startup = StartupOptions.Parse(
    ["--duration", "3", "--independent", "--assign", "1=2,3", "--assign", "2=1", "--sources", "folder one", "竖图"]);
Check(startup is { Duration: 3, SourceMode: true } &&
    startup.Paths.SequenceEqual(["folder one", "竖图"]) &&
    startup.DisplayCommands.SequenceEqual(["assign 1 2 3", "assign 2 1", "mode independent"]),
    "Bind sources before selecting independent mode");
Check(StartupOptions.Parse([]) is { Configure: true, SourceMode: true, Paths.Length: 0, LegacySettings: false } &&
    StartupOptions.Parse(["--legacy-settings"]) is { Configure: true, SourceMode: true, LegacySettings: true } &&
    StartupOptions.Parse(["--probe"]) is { Configure: false, SourceMode: false, Paths.Length: 0 } &&
    StartupOptions.Parse(["--duration", "3", "one.jpg"]) is { Duration: 3, SourceMode: false },
    "Open settings by default and preserve explicit probe and image modes");
Check(StartupOptions.Parse(["--independent", "one.jpg"]) is null &&
    StartupOptions.Parse(["--assign", "1=0", "--sources"]) is null &&
    StartupOptions.Parse(["--sources", "--independent"]) is null, "Reject incomplete display options");
Check(StartupOptions.Parse(["--configure"]) is { Configure: true, SourceMode: true, Paths.Length: 0 } &&
    StartupOptions.Parse(["--configure", "--sources", "竖图"]) is { Configure: true, SourceMode: true },
    "Settings can open with or without preloaded directories");
Console.WriteLine("Passed startup option checks.");
var selection = new DisplaySelection();
string[] present = ["left", "right"];
selection.Set("right", enabled: false, only: false, present);
Check(selection.IsEnabled("left") && !selection.IsEnabled("right"), "Disable a single display");
selection.Set("right", enabled: true, only: true, present);
Check(!selection.IsEnabled("left") && selection.IsEnabled("RIGHT") && !selection.IsEnabled("new"),
    "Exclusive playback follows one display even when new displays are attached");
selection.Set("left", enabled: true, only: false, present);
Check(selection.IsEnabled("left") && selection.IsEnabled("right"), "Enable a second display after exclusive mode");
selection.Set("left", enabled: false, only: false, present);
selection.EnableAll();
Check(present.All(selection.IsEnabled), "Restore wallpaper on every display");
Console.WriteLine("Passed per-display and exclusive playback selection checks.");
var arrangementArea = new Rectangle(8, 8, 580, 180);
Rectangle[] arrangement = DisplayArrangement.Fit(
    [new Rectangle(-1080, -720, 1080, 1920), new Rectangle(0, 0, 2560, 1440),
        new Rectangle(200, -1840, 1920, 1080)], arrangementArea);
Check(arrangement.All(arrangementArea.Contains) &&
    arrangement[0].Right == arrangement[1].Left && arrangement[0].Top < arrangement[1].Top &&
    arrangement[2].Bottom < arrangement[1].Top &&
    arrangement[0].Height > arrangement[0].Width && arrangement[1].Width > arrangement[1].Height,
    "Display preview fits mixed orientations and preserves negative offsets and gaps");
Check(DisplayArrangement.Fit([], arrangementArea).Length == 0 &&
    DisplayArrangement.Fit([new Rectangle(0, 0, 1920, 1080)], Rectangle.Empty).Length == 0,
    "Display preview handles empty snapshots and viewports");
Console.WriteLine("Passed display arrangement checks.");
Check(StartupOptions.Parse(["--background"]) is { Configure: true, StartHidden: true, SourceMode: true },
    "Startup uses the configured sources without opening the settings window");
Check(StartupOptions.Parse(["--configure", "--metrics"]) is null,
    "The app no longer starts console metrics");
var clock = new PlaybackClock();
clock.SetPaused(true, 100);
Check(clock.IsPaused && clock.Read(1000) == 100, "Pause freezes logical slideshow time");
clock.SetPaused(false, 1000);
Check(clock.Read(1050) == 150, "Resume does not count paused time");
clock.SetPaused(true, 1070);
clock.SetPaused(true, 1090);
clock.SetPaused(false, 2070);
Check(clock.Read(2080) == 180, "Repeated pause events do not alter the freeze point");
Console.WriteLine("Passed playback clock checks.");
var secondary = new Rectangle(-1920, -120, 1920, 1080);
Check(FullscreenBounds.Covers(secondary, secondary) &&
    FullscreenBounds.Covers(Rectangle.Inflate(secondary, -2, -2), secondary),
    "Fullscreen bounds allow small DWM rounding differences on either axis");
Check(!FullscreenBounds.Covers(Rectangle.Inflate(secondary, -3, -3), secondary) &&
    !FullscreenBounds.Covers(new Rectangle(-1920, -120, 1920, 1040), secondary) &&
    !FullscreenBounds.Covers(Rectangle.Empty, secondary),
    "Fullscreen bounds reject smaller windows and empty rectangles");
SettingsChecks.Run();
SourceChecks.Run();

static long Area(Rectangle rectangle) => (long)rectangle.Width * rectangle.Height;

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
