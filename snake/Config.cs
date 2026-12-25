// The one CONFIG block. All sizes are logical px (100% scaling) unless said otherwise.
using System;

namespace SnakeHud
{
    static class Cfg
    {
        // ---- sizes ----
        public const double BodyHalf = 7.0;          // body thickness 14
        public const double HeadLen = 24;
        public const double HeadHalf = 7.6;          // head width 15.2
        public const double TailLen = 96;
        public const double RingBlack = 4.6, RingCream = 5.6;
        public const double NeckEnd = 28;            // first band starts here (head, cap, cream, black)
        public const double NamePx = 10.6;
        public const double CapHeight = 0.71, NameFill = 0.86;      // capitals per em; how much of the body's width they may take
        public const double BandPad = 20, BandPadAnti = 13, TickWidth = 9;
        public const double FatExtra = 3.0, FatFrom = 0.45, FatTo = 1.0;
        public const double WaveAmp = 4, WaveLen = 98, TurnRadius = 7.4;
        public const double Height = 32;             // whole window, also while turning
        public const double CentreY = 15.2;
        public const double SkinHalf = 15;           // skin reaches this far across (body + shadow)
        public const double SkinEnd = 4;             // skin reaches this far past snout and tail
        public const double ShadowSigma = 2.1, ShadowDrop = 2.3, ShadowStrength = 0.62;
        public const double TongueLen = 10;
        public const double LiftGrow = 0.22, LiftRise = 1.5;
        public const double SleepSnoutY = 21;        // how far the sleeping head peeks out
        public const int MaxBands = 6, NameLetters = 12;
        public static readonly string[] Fonts = { "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiBold", "Bahnschrift" };

        // ---- colours (0xRRGGBB) ----
        public const int Black = 0x1B1614, Cream = 0xE6D3A8, HeadDark = 0x2A201C, Cap = 0x1E1714, Snout = 0xB79A74;
        public const int Working = 0xA9492B, WorkingInk = 0xFAEFD6;
        public const int Needs = 0xDD9E22, NeedsInk = 0x1D1208;
        public const int Done = 0x456F33, DoneInk = 0xF4F0DC;
        public const int Anti = 0x3C5A78, AntiInk = 0xEAF1F8;
        public const int Failed = 0x201412, FailedInk = 0xFF8A76;
        public const int EyeRim = 0x120D0B, EyeAmber = 0xD9952F, Pupil = 0x0B0807, Tongue = 0xB3202A;

        // ---- movement ----
        public const double CrawlSpeed = 15, TurnSpeed = 90, ReturnSpeed = 160;   // px per second
        public const double MiddleFrom = 0.2, MiddleTo = 0.8;                     // crawl range, share of screen width
        public const double RestEveryMin = 12, RestEveryMax = 30, RestMin = 3, RestMax = 6;   // seconds
        public const double DodgeDist = 70;
        public const double DodgeGoal = 40;          // slide this far past 70 px, so a cursor that keeps coming does not stay inside
        public const double DodgeMargin = 12;        // a target stays good while it is at least this far past 70 px
        public const double SlideTau = 0.085;        // ease-out of a dodge: the gap to the target shrinks by 1/e in this time
        public const double SlideMinSpeed = 700;     // px per second, so the last part does not crawl in
        public const double HideSeconds = 0.22, ReturnAfter = 3.0;
        public const double EdgeMargin = 3;

        // ---- timings ----
        public const double CrawlFps = 15, FastFps = 60;
        public const double CursorSlow = 0.200, CursorFast = 0.030, CursorNearTop = 250;
        public const double FlickMin = 4, FlickMax = 8, FlickSeconds = 0.40;
        public const double TopmostEvery = 2.0;
        public const double DataEvery = 2.0, KeysEvery = 0.06, FullScreenEvery = 1.0;

        // ---- what is shown, seconds ----
        public const double DoneSeconds = 60, AntiDoneSeconds = 60, FailedSeconds = 1800;
        public const double RemindEvery = 180; public const int Reminders = 2;   // "needs you" sound again, at most this often and this many times
        public const double StaleSeconds = 15;                  // data older than this is never shown as live
        public const double ErrorSeconds = 30, ErrorsForgotten = 600; public const int MaxErrors = 3;
        public const double CollectorRetry = 60;                // no data: try to start the collector again, at most this often
        public static readonly string[] ShellClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow" };

        // ---- roaming (screen px; turn radius and wave are times the snake's size) ----
        public const double RoamSpeed = 40, HurrySpeed = 160, RoamAccel = 60;   // px/s, px/s, px/s per second
        public const double RoamRadius = 45, RoamMargin = 20;
        public const double RoamWiggle = 0.19;                                 // radians to each side: about 3 px of wave
        public const double RoamPitch = 0.44;                                  // headings stay mostly this close to level
        public const double RoamFps = 25, GrowPerSecond = 0.6, FadeSeconds = 0.2;
        public static readonly double[] Sizes = { 1.0, 1.5, 2.2 };              // small, medium, large
        public static readonly string[] WayNames = { "Roam", "Top edge", "Still", "Edge patrol", "Corner coil" };
        public static readonly string[] WayKeys = { "roam", "top", "still", "edge", "corner" }, SizeKeys = { "small", "medium", "large" };
        public const int SizeDefault = 1;
        public const double CrossMin = 20, CrossMax = 60;        // seconds on a screen before it may go over to the next
        // size of the snake while it is out, and of the letters on it, in percent (100 = medium); the panel steps through them
        public const int Usual = 100, PercentStep = 10, SizeMin = 60, SizeMax = 150, NamesMin = 70, NamesMax = 130;
        public static double SizeOf(int percent) { return Sizes[SizeDefault] * percent / 100.0; }
        public static double Biggest { get { return Math.Max(Sizes[Sizes.Length - 1], SizeOf(SizeMax)); } }

        // the next step up or down (direction 0 = back to usual), never past the ends
        public static int Stepped(int percent, int direction, int min, int max)
        {
            int next = direction == 0 ? Usual : direction > 0 ? (percent / PercentStep + 1) * PercentStep : ((percent + PercentStep - 1) / PercentStep - 1) * PercentStep;
            return Math.Max(min, Math.Min(max, next));
        }

        // small, medium, large or a number of percent; -1 = not a size
        public static int Percent(object value)
        {
            int i = Array.IndexOf(SizeKeys, value as string), n;
            if (i >= 0) return (int)Math.Round(100 * Sizes[i] / Sizes[SizeDefault]);
            if (value is double) return (int)Math.Round((double)value);
            return int.TryParse(value as string, out n) ? n : -1;
        }

        // ---- the mouse: how a roaming snake takes it (distances from the body edge in screen px; speeds are times size / medium) ----
        public const double NoticeDist = 200, GlideDist = 130;            // and DodgeDist = 70 for the startle
        public const double NoticeSpeed = 40, FastApproach = 450;         // how fast the mouse comes at it, px per second
        public const double GlideSpeed = 70, FleeSpeed = 380, FleeMax = 900;
        public const double BoltPeak = 2700, BoltAim = 0.36;              // strongest burst; seconds it would like to take
        public const double RecoilSeconds = 0.07, RecoilWave = 5.5;         // the neck draws into an S (body units)
        public const double BoltRadius = 34, GlideRadius = 34, ExitRadius = 14;
        public const double OpenWay = 230;                                 // less room than this every way = cornered
        public const double Weave = 0.45, WeaveLength = 190;              // radians to each side, px along the path
        public const double WhipWave = 4;                                 // the tail's last curve while it bolts
        public const double LookBack = 0.35, SettleSeconds = 1.1, CalmAfter = 0.8;
        public const double WarySeconds = 10, WaryReach = 1.25, WarySpeed = 1.3;
        public const double ComeBackAfter = 3.0;

        // ---- natural movement (lengths in body units = px at Small; speeds in screen px per second) ----
        public const double ShapeStep = 3, WaveStep = 3;
        public const double WaveAngleMin = 0.66, WaveAngleMax = 1.14;      // radians to each side of the way it goes
        public const double WaveRadiusMin = 24, WaveRadiusMax = 42;        // 1.5 to 3 body widths
        public const double WavePeakMin = 12, WavePeakMax = 56;            // half height of a curve, no two alike
        public const double NaturalRadius = 125, NaturalFleeRadius = 160, NaturalAhead = 150, NaturalMargin = 90;
        public const double NaturalTightRadius = 75;
        public const double FrontFrom = 0.25, FrontTo = 0.55, StraightenBy = 0.68;      // the front that reaches forward
        public const double ReachMin = 0.9, ReachMax = 1.3, GatherMin = 1.0, GatherMax = 1.5;
        public const double ReplanSeconds = 0.7;
        public const double StopChance = 0.14, StopMin = 1.2, StopMax = 3.0, GainRate = 0.45;
        public const double HeadStiff = 26, HeadFollow = 0.45, SearchAngle = 0.35, AnchorAt = 210, NatLookMax = 1.7;
        public const double ThreatTo = 150, ThreatBend = 1.75;
        public const double CoilInner = 36, CoilOuter = 56, CoilSeconds = 4, CoilChance = 0.35;
        public const double MoveMin = 60, MoveMax = 100, LieMin = 8, LieMax = 18, CoilMin = 20, CoilMax = 60;
        public const double BoltTop = 550, BoltAccel = 3200, BoltHold = 1.1, BoltFade = 0.9, NaturalGlide = 85;
        public const double FlinchSeconds = 0.15, BubbleExtra = 22, BulgeLength = 170, FlinchSpeed = 850, FlinchBack = 260;
        public const double ClearBy = 12;                          // it flees until all of it is this far past the 70 px
        public const int RoundPasses = 1500;
        public const double GapsFrom = 48, GapsFull = 22;          // bend radius (units) where gaps start to show, and are fully open
        public const double MinBendWidths = 1.8;
        public const double OffsetSlope = 0.55;                      // how fast a flinch may change along the body
        public const int OffsetSpread = 8;                             // joints it is averaged over, each side                     // no corner anywhere: bend radius at least this many body widths
        public const double NaturalGap = 14, NaturalTongueLen = 13, QuickFlick = 0.17;
        public const int NaturalTongue = 0x6E2A28;

        // ---- names of a natural snake that is out: true = on its body, false = small tags beside it ----
        public static readonly bool NaturalNamesOnBody = true;
        public static readonly string[] BrainKeys = { "normal", "fly", "cpg" }, BrainNames = { "Classic", "Fly brain", "Snake CPG" };

        // ---- the settings part of the panel ----
        public static readonly int[] PanelWays = { 0, 3, 4 };                 // roam, edge patrol, corner coil (values of Way)
        public static readonly string[] PanelWayNames = { "Roam", "Edges", "Coil" };
        public static readonly string[] PanelWayHints = { "Wanders the whole screen, dodging your pointer", "Patrols the screen edges, clear of work", "Curls up and rests in one corner" };
        public static readonly string[] CalmHints = { "Always out, moving the way picked under Move", "Rests in a corner until needed" };
        public static readonly string[] MouseHints = { "Your mouse is left alone, unnoticed", "Moves out of your mouse's way" };
        public static readonly string[] MotionKeys = { "wavy", "smooth" }, MotionNames = { "Wavy", "Smooth" };
        public static readonly string[] MotionHints = { "Snake-like waves along the way it goes", "Glides straight, without the side wave" };
        public static readonly string[] BrainHints = { "Simple wandering and dodging, the original way", "A fruit fly's escape circuit steers it", "Snake-like wave that bows aside for you" };
        public static readonly string[] CornerKeys = { "tl", "tr", "bl", "br" }, CornerNames = { "Top L", "Top R", "Low L", "Low R" };

        // ---- the Snake CPG brain (lengths in body units = px at size 1) ----
        public const double CpgWaves = 1.4;              // whole waves along the body
        public const double CpgWiggle = 0.30;            // radians the path swings to each side
        public const double CpgEdgeWave = 0.75;          // share of that while patrolling the edges
        public const double CpgHeadReach = 220, CpgBodyReach = 40, CpgBowMost = 60, CpgBowPatience = 0.2, CpgPulse = 2;
        public const double CpgCoilInner = 16, CpgWindSpeed = 70;
        public const double NameFlipFrom = 0.08, NameFlipTo = 0.28;       // slope (0 upright, 1 level) where such a name fades to turn round
        public const double NameBlendOut = 7, NameBlendIn = 6;            // the light runs over from the name's part to the skin beside it

        // ---- session tags beside a natural snake (logical px) ----
        public const double TagHeight = 18, TagPad = 7, TagMark = 11, TagGap = 9, TagFollow = 4.5, TagDead = 5, TagClear = 9;
        public const int TagBack = 0x17130F, TagEdge = 0x6A6258, TagText = 0xF4EEE0, TagFailed = 0xFF8A76, TagNeeds = 0xF0B030, TagDone = 0x86BE68;

        // ---- details panel ----
        public const float PanelWidth = 430, PanelHeader = 56, PanelRow = 52, PanelNestedRow = 28, PanelFooter = 30;
        public const float PanelChoiceLine = 26;
        public const float PanelMargin = 12, PanelBottomGap = 56;
        public const string PanelFont = "Bahnschrift", TerminalClass = "CASCADIA_HOSTING_WINDOW_CLASS";
        public const int PanelBack = 0x17130F, PanelEdge = 0x40372E, PanelLine = 0x2E2822, PanelTrack = 0x332D27;
        public const int PanelText = 0xF1E9D6, PanelMuted = 0xA89E8C, PanelIdle = 0x5A524A;
        public const int PanelWorking = 0xC4593A, PanelWorkingInk = 0xEC9169, PanelDone = 0x5E8F45, PanelDoneInk = 0x9CCB7E;
        public const int PanelAnti = 0x6F9BC8, PanelAntiInk = 0x9CC0E8;

        // ---- keys: Ctrl+Alt+Shift + ... (registered, so the app in front does not get them too) ----
        public const uint KeyMods = 0x4000 | 0x0001 | 0x0002 | 0x0004;      // no repeat, Alt, Ctrl, Shift
        public const int KeyPanel = 0x48 /* H */, KeyAll = 0x4A /* J */, KeyHold = 0x4D /* M */;

        // ---- paths (relative to the folder above the exe, except the crash log in --test) ----
        public const string HudFile = "hud.json", SettingsFile = "hud-settings.json", CrashFile = "crash.log";
        public const string WindowClass = "SnakeHudWindow", MutexName = "Local\\SnakeHud", CollectorFile = "collector.py";
        public const string OutboxFromBase = "outbox";
    }
}
