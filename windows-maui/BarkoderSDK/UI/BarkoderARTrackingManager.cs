using Barkoder.Windows.Config;
using Barkoder.Windows.Models;
using Barkoder.Windows.Tracking;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Barkoder.Windows.UI
{
    /// <summary>What BarkoderView does for the AR manager (Android BarkoderARManager.Host).</summary>
    internal interface IARTrackingHost
    {
        /// <summary>The success beep (BarkoderConfig.BeepOnSuccessEnabled is checked by the manager).</summary>
        void ArBeep();

        /// <summary>Results to the app (the result callback).</summary>
        void ArDeliverResults(ARPayload payload);

        /// <summary>The result limit ends the session with these results (deferred mode).</summary>
        void ArEndSession(ARPayload payload);

        /// <summary>The result limit in InteractiveDisabled with ContinueScanningOnLimit: the session starts over.</summary>
        void ArResetSession();

        /// <summary>The result limit ends the session; the results were sent one by one already.</summary>
        void ArStopWithoutEmit();

        /// <summary>The result limit was reached on a frozen picture: scanning goes on.</summary>
        void ArUnfreeze();

        /// <summary>A barcode's thumbnail cut out of a frame (BGRA, size first, as BarkoderView's thumbnails).</summary>
        byte[]? ArCropThumbnail(byte[] frame, int width, int height, double[] points);
    }

    /// <summary>What goes to the app with AR results.</summary>
    internal sealed class ARPayload
    {
        public BarcodeResult[] Results = Array.Empty<BarcodeResult>();
        public byte[][]? Thumbnails;
        /// <summary>ARConfig.ImageResultEnabled: the newest decoded frame (BGRA).</summary>
        public byte[]? Image;
        public int ImageWidth, ImageHeight;
        /// <summary>LocationInImageResultEnabled: the results drawn into the image, where they are in it; null: none.</summary>
        public BarcodeResult[]? ImageResults;
    }

    /// <summary>
    /// AR with tracking (bktrack): Android BarkoderARManager's tracked path, on Windows. Each decoded result goes to the
    /// tracker, which keeps one instance per barcode; the boxes are drawn where the tracker has its instance on every
    /// camera frame (the frame on the screen: Windows draws the overlay into it), smoothed, gliding through the
    /// corrections decodes make, appearing and fading as on Android and iOS.
    /// <para>
    /// Coordinates: the overlay is drawn into the camera frame, so image and overlay coordinates are the same (frame
    /// pixels). Threads: camera frames (push, tick, draw list), decodes and taps come from different threads; every
    /// call takes the manager's lock.
    /// </para>
    /// </summary>
    internal sealed class BarkoderARTrackingManager
    {
        // ---------------------------------------------------------------------------------------------------------
        // Constants (Android BarkoderARManager)
        // ---------------------------------------------------------------------------------------------------------

        private static readonly double[] None = Array.Empty<double>();
        private const long NoDate = long.MinValue;

        /// <summary>A box appears over this long (s) unless AppearDurationMs is set.</summary>
        internal const double AppearDurationDefault = 0.15;
        /// <summary>A new code's box starts this much larger unless AppearStartPercent is set.</summary>
        internal const double AppearScaleDefault = 0.08;
        /// <summary>A LOST box stays fully drawn this long before it fades (ms).</summary>
        internal const double LostHoldMs = 100;
        /// <summary>A visible box never disappears faster than this (s): it fades out instead.</summary>
        internal const double FadeOutMin = 0.15;
        /// <summary>
        /// A box lost while moving faster than this (image widths per second) with nothing carrying it keeps moving with
        /// its last velocity, slowing down with time constant LostCarry, and fades out over FadeOutMin.
        /// </summary>
        internal const double FastLossSpeed = 0.6;
        internal const double LostCarry = 0.25;
        /// <summary>Corrections up to this many code sizes glide; larger ones re-appear in place (ARConfig.GlideMaxJump default).</summary>
        internal const double GlideMaxJumpDefault = 2.0;
        /// <summary>A box already gone from the screen glides back from where it was last drawn only this close (code sizes).</summary>
        internal const double ResumeHiddenMaxJump = 0.5;
        /// <summary>A box hidden at most this long (s) that comes back near where it was drawn glides from there.</summary>
        internal const double RecentShownWindow = 0.5;
        /// <summary>Most corrections a box glides through at once; beyond, the oldest is folded into the newest.</summary>
        internal const int GlideMaxLayers = 32;
        /// <summary>Longest glide (at the lowest LocationTransitionSpeed, 0.1), s.</summary>
        internal const double GlideMaxDuration = 0.5;
        /// <summary>A tracked box is drawn ahead by at most this share of the image.</summary>
        internal const double PredictionMaxShare = 0.1;
        /// <summary>A code the decoder skips is read again at least this often (ARConfig.SkipTrackedRegions).</summary>
        internal const int SkipRefreshMsDefault = 1500;
        /// <summary>An edge of the decode region this close to the visible frame's edge (share per axis) is the screen's.</summary>
        internal const double ScanAreaOpenEdge = 0.005;
        /// <summary>Hysteresis of the outside test: this share of the region's shorter side.</summary>
        internal const double ScanAreaMargin = 0.02;

        private static readonly int[] IdentityOrder = { 0, 1, 2, 3 };

        // ---------------------------------------------------------------------------------------------------------
        // Cache items
        // ---------------------------------------------------------------------------------------------------------

        internal sealed class Glide
        {
            public readonly double[] From;
            public readonly double Start;
            public readonly double Duration;

            public Glide(double[] from, double start, double duration)
            {
                From = from;
                Start = start;
                Duration = duration;
            }
        }

        internal sealed class Item
        {
            public BarcodeResult? Result;
            public string Id = "";
            public bool Selected;
            public long SelectedAt = NoDate;
            public bool Visible;
            public bool WasThumbnailSent;
            /// <summary>Still being confirmed: shown as not selected, can't be selected or returned.</summary>
            public bool IsPending;
            public long TimeLastDetected;
            public double[] RawLocationPoints = None;
            public double[] CurrentLocation = None;
            public double[] TargetLocation = None;
            /// <summary>Overlay (frame) coordinates of the drawn corners; null when not drawn.</summary>
            public double[]? ViewLocation;
            /// <summary>Drawn scaled by this about its centre (a new code settling onto it); 1: as is.</summary>
            public double ViewZoom = 1;
            public byte[]? Thumbnail;

            // Tracking
            public uint TrackId;
            public float Alpha = 1;
            public OneEuroFilter[] TrackFilter = Array.Empty<OneEuroFilter>();
            public long TrackFilterTs;
            public int TrackState = -1;
            public double TrackCreatedAt;
            public double TrackAppear;
            public double TrackAppearTime;
            public bool TrackAppearPop;
            public List<Glide> Glides = new();
            public double[] TrackGlide = None;
            public double[] TrackRaw = None;
            public double[] TrackCorrection = None;
            public double TrackVelX, TrackVelY;
            public double[] LostAnchor = None;
            public double LostStart;
            public bool LostFast;
            public double[] LastShown = None;
            public double LastShownAt;
            /// <summary>The instance expired: the result stays (selected results are cumulative), its box is gone.</summary>
            public bool TrackDead;
            /// <summary>Tight header edge drawn last, -1 before the first draw.</summary>
            public int HeaderEdgeIndex = -1;
            /// <summary>ARConfig.HideOutsideScanArea: its code is outside the part of the frame the decoder reads.</summary>
            public bool OutsideScanArea;

            public bool IsMatched => Result?.IsMatched == true;

            /// <summary>Keeps where and how the box is drawn from old (a pending result confirmed now replaces its item).</summary>
            public void KeepTracking(Item old)
            {
                CurrentLocation = old.CurrentLocation;
                TargetLocation = old.TargetLocation;
                ViewLocation = old.ViewLocation;
                Visible = old.Visible;
                TrackId = old.TrackId;
                Alpha = old.Alpha;
                TrackFilter = old.TrackFilter;
                TrackFilterTs = old.TrackFilterTs;
                TrackState = old.TrackState;
                TrackCreatedAt = old.TrackCreatedAt;
                TrackAppear = old.TrackAppear;
                TrackAppearTime = old.TrackAppearTime;
                TrackAppearPop = old.TrackAppearPop;
                Glides = old.Glides;
                TrackGlide = old.TrackGlide;
                TrackRaw = old.TrackRaw;
                TrackCorrection = old.TrackCorrection;
                TrackVelX = old.TrackVelX;
                TrackVelY = old.TrackVelY;
                LostAnchor = old.LostAnchor;
                LostStart = old.LostStart;
                LostFast = old.LostFast;
                LastShown = old.LastShown;
                LastShownAt = old.LastShownAt;
                TrackDead = old.TrackDead;
                HeaderEdgeIndex = old.HeaderEdgeIndex;
                OutsideScanArea = old.OutsideScanArea;
            }

            /// <summary>Lists what is kept per corner in a new order (corner k takes what corner order[k] had).</summary>
            public void ReorderCorners(int[] order)
            {
                TrackRaw = Re(TrackRaw, order);
                TargetLocation = Re(TargetLocation, order);
                CurrentLocation = Re(CurrentLocation, order);
                TrackGlide = Re(TrackGlide, order);
                var g = new List<Glide>(Glides.Count);
                foreach (var l in Glides) g.Add(new Glide(Re(l.From, order), l.Start, l.Duration));
                Glides = g;
                LostAnchor = Re(LostAnchor, order);
                LastShown = Re(LastShown, order);
                if (TrackFilter.Length == 8)
                {
                    var f = new OneEuroFilter[8];
                    for (int k = 0; k < 4; k++)
                    {
                        f[2 * k] = TrackFilter[2 * order[k]];
                        f[2 * k + 1] = TrackFilter[2 * order[k] + 1];
                    }
                    TrackFilter = f;
                }
            }

            private static double[] Re(double[] a, int[] order)
            {
                if (a.Length != 8) return a;
                var output = new double[8];
                for (int k = 0; k < 4; k++)
                {
                    output[2 * k] = a[2 * order[k]];
                    output[2 * k + 1] = a[2 * order[k] + 1];
                }
                return output;
            }

            public Item Copy()
            {
                var c = new Item
                {
                    Result = Result,
                    Id = Id,
                    Selected = Selected,
                    SelectedAt = SelectedAt,
                    Visible = Visible,
                    WasThumbnailSent = WasThumbnailSent,
                    IsPending = IsPending,
                    TimeLastDetected = TimeLastDetected,
                    RawLocationPoints = RawLocationPoints,
                    Thumbnail = Thumbnail
                };
                c.KeepTracking(this);
                return c;
            }
        }

        /// <summary>A box drawn anew on its code: its old box fades out where it was drawn (crossfade).</summary>
        private sealed class Ghost
        {
            public AROverlayEntry Entry = new();
            public float FromAlpha;
            public double Start;
            public double Duration;
        }

        /// <summary>The part of the frame the decoder reads, as one tick sees it (frame pixels).</summary>
        internal sealed class ScanArea
        {
            public double[] R = None;
            public bool[] Open = new bool[4];
            public int Line;
            public bool Center;
            public double CenterTolerance;
            public double Margin;
        }

        // ---------------------------------------------------------------------------------------------------------
        // State
        // ---------------------------------------------------------------------------------------------------------

        private readonly object _lock = new();
        private readonly IARTrackingHost _host;
        private readonly Func<string, int> _customOption;
        private BarkoderConfig _config;
        private BarkoderARTracker? _tracker;
        private readonly List<Item> _items = new();
        private readonly HashSet<uint> _confirmedInstances = new();
        private readonly List<Ghost> _ghosts = new();
        private Dictionary<string, AROverlayEntry> _lastDrawn = new();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        private int _imageWidth, _imageHeight;
        private bool _hasImageSize;
        private long _lastSnapshotTs;
        private long _lastDecodeTs;
        private byte[]? _lastDecodedImage;
        private int _lastDecodedWidth, _lastDecodedHeight;
        private double[]? _scanRegion;
        private int _scanRegionWidth, _scanRegionHeight;
        private bool _isFrozen;
        private volatile bool _isPaused;
        private volatile bool _released;
        private BarkoderARMode? _lastArMode;
        private float[][]? _lastSkip;
        private long _lastSkipAt;

        // Scene motion check (diagnostics)
        private SceneMotionOverlay? _sceneMotion;
        private long _sceneLastTs;
        private double _sceneStepMs, _scenePushMs, _sceneFps;

        /// <summary>The visible part of the frame (frame pixels x0, y0, x1, y1): the screen's edges; null: not known.</summary>
        public double[]? VisibleFrameRect { get; set; }

        /// <summary>The tracker, for diagnostics and tests.</summary>
        internal BarkoderARTracker? Tracker => _tracker;

        public BarkoderARTrackingManager(IARTrackingHost host, BarkoderConfig config, BarkoderARTracker tracker,
            Func<string, int> customOption)
        {
            _host = host;
            _config = config;
            _tracker = tracker;
            _customOption = customOption;
        }

        private static double MediaTime => Clock.Elapsed.TotalSeconds;
        private static long ElapsedMs => Clock.ElapsedMilliseconds;

        private BarkoderARConfig Ar => _config.ARConfig;

        internal static string InstanceKey(uint id) => "instance-" + id.ToString(CultureInfo.InvariantCulture);

        private static string CacheId(BarcodeResult? r) =>
            (r?.TextualData ?? "") + "_" + (r?.BarcodeTypeName ?? "");

        public BarkoderConfig Config
        {
            get => _config;
            set
            {
                lock (_lock) _config = value;
            }
        }

        public bool IsReleased => _released;

        private double AppearDuration() => Ar.AppearDurationMs > 0 ? Ar.AppearDurationMs / 1000.0 : AppearDurationDefault;

        private double AppearScale() => Ar.AppearStartPercent > 0 ? Ar.AppearStartPercent / 100.0 - 1 : AppearScaleDefault;

        private double AppearSettled(double p) => BarkoderARManager.AppearSettled(p, Ar.AppearCurve);

        private int EffectiveResultLimit() => Math.Max(0, Ar.ResultLimit);

        // ---------------------------------------------------------------------------------------------------------
        // Glides
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>The order in which current lists previous's corners (shift: the camera motion in between).</summary>
        internal static int[] CornerOrder(double[] previous, double[] current, double shiftX, double shiftY)
        {
            if (previous.Length != 8 || current.Length != 8) return IdentityOrder;
            double identityCost = OrderCost(IdentityOrder, previous, current, shiftX, shiftY);
            int[] best = IdentityOrder;
            double bestCost = identityCost;
            for (int r = 0; r < 4; r++)
            {
                foreach (bool mirrored in new[] { false, true })
                {
                    var order = new int[4];
                    for (int k = 0; k < 4; k++) order[k] = mirrored ? (r + 4 - k) % 4 : (r + k) % 4;
                    double c = OrderCost(order, previous, current, shiftX, shiftY);
                    if (c < bestCost)
                    {
                        best = order;
                        bestCost = c;
                    }
                }
            }
            return bestCost < 0.5 * identityCost ? best : IdentityOrder;
        }

        private static double OrderCost(int[] order, double[] previous, double[] current, double shiftX, double shiftY)
        {
            double cost = 0;
            for (int k = 0; k < 4; k++)
            {
                double dx = previous[2 * order[k]] + shiftX - current[2 * k];
                double dy = previous[2 * order[k] + 1] + shiftY - current[2 * k + 1];
                cost += dx * dx + dy * dy;
            }
            return cost;
        }

        /// <summary>Adds a glide of offset to its code, on its own curve (glides already running go on as they were).</summary>
        private void AddGlide(Item item, double[] offset, double now)
        {
            double duration = BarkoderARManager.TransitionDuration(Ar.LocationTransitionSpeed);
            if (!(duration > 0) || offset.Length != 8) return;
            double[] from = offset;
            if (item.Glides.Count >= GlideMaxLayers)
            {
                var oldest = item.Glides[0];
                item.Glides.RemoveAt(0);
                double left = 1 - BarkoderARManager.TransitionEase(Math.Max(0, (now - oldest.Start) / oldest.Duration),
                    Ar.LocationTransitionAcceleration, Ar.LocationTransitionDeceleration);
                var f = new double[8];
                for (int k = 0; k < 8; k++) f[k] = from[k] + oldest.From[k] * left;
                from = f;
            }
            item.Glides.Add(new Glide(from, now, duration));
        }

        /// <summary>A visible box far from its code is drawn anew there: its current box fades out where it is drawn.</summary>
        private void CrossfadeOut(Item item)
        {
            if (_lastDrawn.TryGetValue(item.Id, out var drawn))
            {
                _lastDrawn.Remove(item.Id);
                _ghosts.Add(new Ghost { Entry = drawn, FromAlpha = drawn.Alpha, Start = MediaTime, Duration = AppearDuration() });
            }
            item.HeaderEdgeIndex = -1;
        }

        private static void ClearGlides(Item item)
        {
            item.Glides = new List<Glide>();
            item.TrackGlide = None;
        }

        // ---------------------------------------------------------------------------------------------------------
        // ARConfig.HideOutsideScanArea
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>The scan area of a tick (r: the decode's region; v: the visible frame, null when not known).</summary>
        internal static ScanArea MakeScanArea(double[] r, double[]? v, int imageWidth, int imageHeight, int singleLineScan,
            int centerOnlyScan)
        {
            double ex = ScanAreaOpenEdge * imageWidth, ey = ScanAreaOpenEdge * imageHeight;
            var open = v == null ? new bool[4]
                : new[] { r[0] <= v[0] + ex, r[1] <= v[1] + ey, r[2] >= v[2] - ex, r[3] >= v[3] - ey };
            bool center = centerOnlyScan > 0;
            return new ScanArea
            {
                R = r,
                Open = open,
                Line = singleLineScan,
                Center = center,
                CenterTolerance = center ? centerOnlyScan / 100.0 * Math.Min(imageWidth, imageHeight) : 0,
                Margin = ScanAreaMargin * Math.Min(r[2] - r[0], r[3] - r[1])
            };
        }

        /// <summary>How deep inside the scan area a box is (px; negative: outside; +infinity: never outside).</summary>
        internal static double ScanAreaDepth(double[] c, ScanArea a)
        {
            var r = a.R;
            double minX = c[0], maxX = c[0], minY = c[1], maxY = c[1], cx = 0, cy = 0;
            for (int k = 0; k < 4; k++)
            {
                minX = Math.Min(minX, c[2 * k]);
                maxX = Math.Max(maxX, c[2 * k]);
                minY = Math.Min(minY, c[2 * k + 1]);
                maxY = Math.Max(maxY, c[2 * k + 1]);
                cx += c[2 * k] / 4;
                cy += c[2 * k + 1] / 4;
            }
            double midX = (r[0] + r[2]) / 2, midY = (r[1] + r[3]) / 2;
            bool openLeft = a.Open[0], openTop = a.Open[1], openRight = a.Open[2], openBottom = a.Open[3];
            double d = double.PositiveInfinity;
            if (a.Line == 1)
            {
                d = Math.Min(midY - minY, maxY - midY);
                if (!openLeft) d = Math.Min(d, cx - r[0]);
                if (!openRight) d = Math.Min(d, r[2] - cx);
            }
            else if (a.Line == 2)
            {
                d = Math.Min(midX - minX, maxX - midX);
                if (!openTop) d = Math.Min(d, cy - r[1]);
                if (!openBottom) d = Math.Min(d, r[3] - cy);
            }
            if (a.Center)
            {
                d = Math.Min(d, SignedDistanceToBox(midX, midY, c) + a.CenterTolerance);
            }
            else if (a.Line != 1 && a.Line != 2)
            {
                if (!openLeft) d = Math.Min(d, cx - r[0]);
                if (!openRight) d = Math.Min(d, r[2] - cx);
                if (!openTop) d = Math.Min(d, cy - r[1]);
                if (!openBottom) d = Math.Min(d, r[3] - cy);
            }
            return d;
        }

        /// <summary>Outside with hysteresis: it goes out deeper than margin past the edge and comes back as deep inside.</summary>
        internal static bool OutsideScanArea(double depth, bool wasOutside, double margin) =>
            !double.IsPositiveInfinity(depth) && (wasOutside ? depth < margin : depth < -margin);

        /// <summary>Distance from (px, py) to the nearest edge of the box c: positive inside, negative outside.</summary>
        internal static double SignedDistanceToBox(double px, double py, double[] c)
        {
            double best = double.PositiveInfinity;
            bool inside = false;
            for (int k = 0; k < 4; k++)
            {
                double ax = c[2 * k], ay = c[2 * k + 1], bx = c[2 * ((k + 1) % 4)], by = c[2 * ((k + 1) % 4) + 1];
                double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
                double u = len2 > 0 ? Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / len2)) : 0;
                best = Math.Min(best, Math.Sqrt((px - (ax + u * dx)) * (px - (ax + u * dx)) + (py - (ay + u * dy)) * (py - (ay + u * dy))));
                if ((ay > py) != (by > py) && px < ax + (py - ay) * dx / dy) inside = !inside;
            }
            return inside ? best : -best;
        }

        private ScanArea? CurrentScanArea()
        {
            var r = _scanRegion;
            int w = _imageWidth, h = _imageHeight;
            if (r == null || _scanRegionWidth != w || _scanRegionHeight != h) return null;
            int line = 0, center = 0;
            try
            {
                line = _customOption("single_line_scan");
                center = _customOption("center_only_scan");
            }
            catch
            {
                // not known: no line, no centre
            }
            return MakeScanArea(r, VisibleFrameRect, w, h, line, center);
        }

        // ---------------------------------------------------------------------------------------------------------
        // Tracker lifecycle
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The camera restarts (resume after pause): what moved meanwhile is unknown. Boxes hide until a decode places
        /// each barcode again; within ResultDisappearanceDelayMs it keeps its instance, result and selection.
        /// </summary>
        public void CameraRestarted()
        {
            lock (_lock)
            {
                if (_tracker == null) return;
                _tracker.MarkDiscontinuity();
                foreach (var item in _items)
                {
                    if (item.TrackId == 0 || item.TrackDead) continue;
                    item.Visible = false;
                    item.ViewLocation = null;
                    item.Alpha = 0;
                }
                _lastSnapshotTs = 0;
            }
        }

        /// <summary>Expired instances: their results stay in the list, their boxes go; a result still being confirmed goes.</summary>
        private void RetireInstances(Func<Item, bool> gone)
        {
            _items.RemoveAll(item => item.TrackId != 0 && item.IsPending && gone(item));
            foreach (var item in _items)
            {
                if (item.TrackId == 0 || !gone(item)) continue;
                item.TrackDead = true;
                item.Visible = false;
                item.ViewLocation = null;
                item.Alpha = 0;
            }
        }

        /// <summary>Drops every tracked instance (stop, session reset, mode change, result-limit reset).</summary>
        public void ResetTracking()
        {
            lock (_lock)
            {
                _sceneMotion = null;
                _tracker?.Reset();
                _confirmedInstances.Clear();
                _lastSnapshotTs = 0;
                _lastDecodeTs = 0;
            }
        }

        /// <summary>Every result and instance dropped, the overlay cleared (stop, ResetARSession, RestartARSession).</summary>
        public void Clear()
        {
            lock (_lock)
            {
                _items.Clear();
                _ghosts.Clear();
                _lastDrawn = new Dictionary<string, AROverlayEntry>();
                ResetTracking();
            }
        }

        public void SetPaused(bool paused) => _isPaused = paused;

        /// <summary>
        /// Resume after a pause (Android unpauseScanning): what moved meanwhile is unknown, the boxes show again once
        /// their codes are decoded; codes still being confirmed start over.
        /// </summary>
        public void Unpause()
        {
            _isPaused = false;
            CameraRestarted();
            lock (_lock)
            {
                _items.RemoveAll(i => i.IsPending);
                foreach (var item in _items)
                {
                    if (!item.Visible) continue;
                    item.Visible = false;
                    item.ViewLocation = null;
                }
                _ghosts.Clear();
            }
        }

        public bool IsFrozen
        {
            get
            {
                lock (_lock) return _isFrozen;
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // Camera thread
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>A camera frame: tracked now, before it is drawn (BGRA, frame pixels).</summary>
        public void PushFrame(byte[] bgra, int width, int height, long timestampNs)
        {
            var t = _tracker;
            if (t == null || _released || _isPaused) return;
            t.PushAndStep(bgra, width, height, timestampNs);
        }

        // ---------------------------------------------------------------------------------------------------------
        // Decoder results
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The results of one decoded frame (with its timestamp and the part of it the decode read: decodeRegion, frame
        /// pixels x0, y0, x1, y1; null or all 0: the whole frame). Delivers the newly selected results.
        /// </summary>
        public void OnDecoderResults(BarcodeResult[] results, byte[] frame, int width, int height, long frameTimestampNs,
            float[]? decodeRegion)
        {
            if (_released || results.Length == 0) return;
            lock (_lock)
            {
                if (_released || _tracker == null || _isPaused || _isFrozen) return;
                bool added = ProcessTrackedResults(results, frame, width, height, frameTimestampNs, decodeRegion);
                if (added) DeliverAddedResults();
            }
        }

        private bool ProcessTrackedResults(BarcodeResult[] allResults, byte[] frame, int width, int height,
            long frameTimestampNs, float[]? decodeRegion)
        {
            var tracker = _tracker!;
            CheckARModeChange();
            // OCR text is not AR-bound: never tracked, no AR box
            var decoderResults = allResults.Where(r => r != null && !BarkoderARTracker.IsUntracked(r.BarcodeTypeName)).ToList();
            _imageWidth = width;
            _imageHeight = height;
            _hasImageSize = true;
            tracker.Update(_config);
            if (decoderResults.Count > 0)
            {
                bool region = decodeRegion != null && decodeRegion.Length >= 4;
                tracker.SetDecodeRegion(region ? decodeRegion![0] : 0, region ? decodeRegion![1] : 0,
                    region ? decodeRegion![2] : 0, region ? decodeRegion![3] : 0);
                // ARConfig.HideOutsideScanArea: the same region, the newest non-empty one, with its frame's size
                if (region && decodeRegion![2] > decodeRegion[0] && decodeRegion[3] > decodeRegion[1])
                {
                    _scanRegion = new double[] { decodeRegion[0], decodeRegion[1], decodeRegion[2], decodeRegion[3] };
                    _scanRegionWidth = width;
                    _scanRegionHeight = height;
                }
            }
            var assignments = tracker.AddDetections(decoderResults, frameTimestampNs);
            // The image results and thumbnails come from every frame with results, OCR text included
            if (allResults.Length > 0)
            {
                _lastDecodeTs = frameTimestampNs;
                _lastDecodedImage = frame;
                _lastDecodedWidth = width;
                _lastDecodedHeight = height;
            }
            bool returnableResultAdded = false;
            var indexById = IndexById();
            int selectedCount = _items.Count(i => i.Selected);
            bool returnAllForMatchFilter = ShouldReturnAllResultsForActiveMatchFilter();

            for (int i = 0; i < decoderResults.Count && i < assignments.Length; i++)
            {
                var newResult = decoderResults[i];
                var a = assignments[i];
                if (a.Id == 0) continue;
                if (a.ConfirmedNow) _confirmedInstances.Add(a.Id);
                string key = InstanceKey(a.Id);
                int? existingIndex = indexById.TryGetValue(key, out var ei) ? ei : null;
                if (existingIndex != null && _items[existingIndex.Value].TrackDead) continue;
                // A new instance of a code whose box expired earlier: it takes that result over, selected or not
                int? reviveIndex = null;
                if (existingIndex == null)
                {
                    string cid = CacheId(newResult);
                    for (int k = _items.Count - 1; k >= 0; k--)
                    {
                        var c = _items[k];
                        if (c.TrackDead && cid == CacheId(c.Result))
                        {
                            reviveIndex = k;
                            break;
                        }
                    }
                    if (reviveIndex != null) _confirmedInstances.Add(a.Id);   // its result was confirmed already
                }
                int? previousIndex = existingIndex ?? reviveIndex;
                bool wasReturnableBefore = previousIndex != null && IsReturnable(_items[previousIndex.Value]);
                bool? wasMatchedBefore = previousIndex != null ? _items[previousIndex.Value].IsMatched : null;
                string? revivedKey = reviveIndex != null ? _items[reviveIndex.Value].Id : null;
                int updatedIndex = AddResultToCache(newResult, existingIndex, !_confirmedInstances.Contains(a.Id), key,
                    reviveIndex, ref selectedCount);
                if (updatedIndex < 0) continue;
                if (existingIndex == null)
                {
                    if (revivedKey != null) indexById.Remove(revivedKey);
                    indexById[key] = updatedIndex;
                    _items[updatedIndex].TrackId = a.Id;
                    _items[updatedIndex].TrackCreatedAt = MediaTime;
                }
                var updatedItem = _items[updatedIndex];
                bool becameReturnable = !wasReturnableBefore && IsReturnable(updatedItem);
                bool matchStateChanged = wasMatchedBefore != null && wasMatchedBefore != updatedItem.IsMatched;
                if (becameReturnable || (returnAllForMatchFilter && matchStateChanged)) returnableResultAdded = true;
            }
            return returnableResultAdded;
        }

        /// <summary>The selected results go to the app (streaming mode) with the thumbnails not sent yet; then the limit.</summary>
        private void DeliverAddedResults()
        {
            var selectedItems = GetReturnCacheItems(true);
            var selectedResults = ResultsOf(selectedItems);
            byte[][]? thumbnailsToSend = null;
            if (Ar.BarcodeThumbnailOnResult && !Ar.EmitResultsAtSessionEndOnly)
            {
                var unsent = new List<byte[]>();
                foreach (var item in selectedItems)
                {
                    if (item.Thumbnail == null || item.WasThumbnailSent) continue;
                    unsent.Add(item.Thumbnail);
                    item.WasThumbnailSent = true;
                }
                thumbnailsToSend = unsent.ToArray();
            }
            if (!Ar.EmitResultsAtSessionEndOnly)
                _host.ArDeliverResults(Payload(selectedResults, thumbnailsToSend, false, null));
            EnforceSelectedResultsLimit();
        }

        private Dictionary<string, int> IndexById()
        {
            var m = new Dictionary<string, int>();
            for (int i = 0; i < _items.Count; i++) m[_items[i].Id] = i;
            return m;
        }

        private static double[] PointsOf(BarcodeLocation loc) => new double[]
        {
            loc.TopLeft.X, loc.TopLeft.Y, loc.TopRight.X, loc.TopRight.Y,
            loc.BottomRight.X, loc.BottomRight.Y, loc.BottomLeft.X, loc.BottomLeft.Y
        };

        /// <summary>
        /// Adds a decoder result to the cache (or updates it): isPending, still being confirmed; reviveIndex, a result
        /// whose box expired that this new instance takes over. Returns the item's index, -1 without a location.
        /// </summary>
        private int AddResultToCache(BarcodeResult newResult, int? existingIndex, bool isPending, string key,
            int? reviveIndex, ref int selectedCount)
        {
            string uniqueId = key;
            long now = ElapsedMs;
            bool filterEnabled = IsMatchFilterModeActive();
            if (!BarkoderARTracker.HasFourPoints(newResult)) return -1;
            var points = PointsOf(newResult.Location!);

            bool thumbnailsEnabled = Ar.BarcodeThumbnailOnResult && HasPixels();
            // A pending barcode that is now confirmed goes through the new-result path below (selection, beep, thumbnail)
            int? promotedIndex = !isPending && existingIndex != null && _items[existingIndex.Value].IsPending ? existingIndex : null;

            if (existingIndex != null && promotedIndex == null)
            {
                var item = _items[existingIndex.Value];
                item.Result = newResult;
                if (!isPending && (filterEnabled || Ar.ARMode == BarkoderARMode.MatchFilter))
                {
                    bool wasSelected = item.Selected;
                    bool shouldBeSelected = newResult.IsMatched;
                    if (shouldBeSelected && !wasSelected && EffectiveResultLimit() > 0 && selectedCount >= EffectiveResultLimit())
                        shouldBeSelected = false;
                    item.Selected = shouldBeSelected;
                    item.SelectedAt = shouldBeSelected ? (item.SelectedAt != NoDate ? item.SelectedAt : now) : NoDate;
                    if (shouldBeSelected != wasSelected) selectedCount += shouldBeSelected ? 1 : -1;
                    if (!shouldBeSelected) item.WasThumbnailSent = false;
                    if (!wasSelected && shouldBeSelected) PlayBeep();
                }
                if (!isPending && item.Thumbnail == null && IsReturnable(item) && thumbnailsEnabled)
                    item.Thumbnail = MakeThumbnail(points);
                item.RawLocationPoints = points;
                item.TimeLastDetected = now;
                // With tracking the box is drawn where the tracker places it (the decode's own points are an older frame's)
                return existingIndex.Value;
            }
            if (reviveIndex != null && !isPending)
            {
                // The code's earlier result (its box expired): a new box takes it over as it was, not a new result
                var old = _items[reviveIndex.Value];
                var thumbnail = old.Thumbnail ?? (IsReturnable(old) && thumbnailsEnabled ? MakeThumbnail(points) : null);
                var item = NewItem(newResult, uniqueId, old.Selected, old.SelectedAt, now, points, thumbnail);
                item.WasThumbnailSent = old.WasThumbnailSent;
                _items[reviveIndex.Value] = item;
                return reviveIndex.Value;
            }
            if (isPending)
            {
                var item = NewItem(newResult, uniqueId, false, NoDate, now, points, null);
                item.IsPending = true;
                _items.Add(item);
                return _items.Count - 1;
            }
            {
                bool defaultSelected = filterEnabled ? newResult.IsMatched : ShouldAutoSelectNewResultsByDefault();
                if (defaultSelected && EffectiveResultLimit() > 0 && selectedCount >= EffectiveResultLimit())
                    defaultSelected = false;
                long selectedAt = defaultSelected ? now : NoDate;
                var thumbnail = (defaultSelected || ShouldReturnAllResultsForActiveMatchFilter()) && thumbnailsEnabled
                    ? MakeThumbnail(points) : null;
                var item = NewItem(newResult, uniqueId, defaultSelected, selectedAt, now, points, thumbnail);
                if (defaultSelected) selectedCount++;
                if (defaultSelected) PlayBeep();
                if (promotedIndex != null)
                {
                    item.KeepTracking(_items[promotedIndex.Value]);
                    _items[promotedIndex.Value] = item;
                    return promotedIndex.Value;
                }
                _items.Add(item);
                return _items.Count - 1;
            }
        }

        private static Item NewItem(BarcodeResult result, string id, bool selected, long selectedAt, long now,
            double[] points, byte[]? thumbnail) => new()
        {
            Result = result,
            Id = id,
            Selected = selected,
            SelectedAt = selectedAt,
            Visible = true,
            WasThumbnailSent = false,
            TimeLastDetected = now,
            RawLocationPoints = points,
            CurrentLocation = points,
            TargetLocation = points,
            ViewLocation = points,
            Thumbnail = thumbnail
        };

        private bool HasPixels() => _lastDecodedImage != null && _lastDecodedWidth > 0 && _lastDecodedHeight > 0 &&
            _lastDecodedImage.Length >= _lastDecodedWidth * _lastDecodedHeight * 4;

        private byte[]? MakeThumbnail(double[] points)
        {
            if (!HasPixels() || points.Length != 8) return null;
            try
            {
                return _host.ArCropThumbnail(_lastDecodedImage!, _lastDecodedWidth, _lastDecodedHeight, points);
            }
            catch (Exception e)
            {
                Debug.WriteLine($"[Barkoder] AR thumbnail failed: {e.Message}");
                return null;
            }
        }

        /// <summary>A change of the AR mode clears the cache (iOS arMode didSet).</summary>
        private void CheckARModeChange()
        {
            var mode = Ar.ARMode;
            if (_lastArMode == null)
            {
                _lastArMode = mode;
                return;
            }
            if (_lastArMode == mode) return;
            _lastArMode = mode;
            if (_items.Count > 0)
            {
                _items.Clear();
                _ghosts.Clear();
                ResetTracking();
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // Overlay tick
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Overlay tick (each drawn frame): positions and visibility from the tracker's newest snapshot.
        /// displayedFrameTs: the timestamp of the frame the overlay is drawn on (0: not known): a box is drawn ahead
        /// by its velocity when the snapshot is older than it (ARConfig.PredictionMaxMs).
        /// </summary>
        public void Tick(long displayedFrameTs)
        {
            lock (_lock)
            {
                if (_released || _tracker == null || _isFrozen) return;
                CheckARModeChange();
                UpdateFromTracker(_tracker, displayedFrameTs);
            }
        }

        private void UpdateFromTracker(BarkoderARTracker tracker, long displayedFrameTs)
        {
            if (!_hasImageSize) return;
            var ar = Ar;
            double nowMedia = MediaTime;
            var snap = tracker.GetSnapshot();
            var instances = snap.Instances;
            long ts = snap.TimestampNs;
            var expired = tracker.TakeExpired();
            _lastSnapshotTs = ts;

            // Expired instances, and any item whose instance the tracker no longer has
            var liveIds = new HashSet<uint>(instances.Select(i => i.Id));
            var expiredIds = new HashSet<uint>(expired);
            bool orphaned = _items.Any(item => item.TrackId != 0 && !item.TrackDead && !liveIds.Contains(item.TrackId));
            if (expired.Length > 0 || orphaned)
                RetireInstances(item => !item.TrackDead && (expiredIds.Contains(item.TrackId) || !liveIds.Contains(item.TrackId)));

            var indexById = IndexById();
            double minCutoff = OneEuroFilter.MinCutoff(ar.LocationTransitionSpeed);
            double glideMaxJump = ar.GlideMaxJump >= 0 ? ar.GlideMaxJump : GlideMaxJumpDefault;
            if (ar.ShowSceneMotion)
            {
                var motion = tracker.GetSceneMotion();
                if (motion != null) UpdateSceneMotion(motion, tracker.Stats(), ts);
            }
            else
            {
                _sceneMotion = null;
            }
            double t = ts / 1e9;
            double lead = displayedFrameTs > ts && ts > 0
                ? Math.Min(Math.Max(0, ar.PredictionMaxMs) / 1000.0, (displayedFrameTs - ts) / 1e9) : 0;
            double maxShift = PredictionMaxShare * Math.Max(_imageWidth, _imageHeight);
            double lostFade = Math.Max(tracker.LostFadeMs, 1);
            var scanArea = ar.HideOutsideScanArea ? CurrentScanArea() : null;

            // Camera motion since the last snapshot: median motion of the boxes tracked in both
            var moveX = new List<double>();
            var moveY = new List<double>();
            foreach (var inst in instances)
            {
                if (inst.State != BarkoderARTracker.STATE_TRACKED) continue;
                if (!indexById.TryGetValue(InstanceKey(inst.Id), out int idx)) continue;
                var it = _items[idx];
                if (it.TrackRaw.Length != 8 || it.TrackState != BarkoderARTracker.STATE_TRACKED) continue;
                double mx = 0, my = 0;
                for (int k = 0; k < 4; k++)
                {
                    mx += inst.Corners[2 * k] - it.TrackRaw[2 * k];
                    my += inst.Corners[2 * k + 1] - it.TrackRaw[2 * k + 1];
                }
                moveX.Add(mx / 4);
                moveY.Add(my / 4);
            }
            double medianMoveX = 0, medianMoveY = 0;
            if (moveX.Count > 0)
            {
                moveX.Sort();
                moveY.Sort();
                medianMoveX = moveX[moveX.Count / 2];
                medianMoveY = moveY[moveY.Count / 2];
            }

            foreach (var inst in instances)
            {
                // A retired result never gets its box back
                if (!indexById.TryGetValue(InstanceKey(inst.Id), out int idx) || _items[idx].TrackDead) continue;
                var item = _items[idx];
                bool tracked = inst.State == BarkoderARTracker.STATE_TRACKED;
                bool wasTracked = item.TrackState == BarkoderARTracker.STATE_TRACKED;
                if (item.TrackFilterTs != ts)
                {
                    // The same corners listed in another order: what is kept per corner follows
                    var order = CornerOrder(item.TrackRaw, inst.Corners, medianMoveX, medianMoveY);
                    bool identity = order.SequenceEqual(IdentityOrder);
                    if (!identity) item.ReorderCorners(order);
                    // How far the tracker placed it again since the last snapshot, apart from following the scene
                    var correction = new double[8];
                    if (item.TrackCorrection.Length == 8 && identity)
                        for (int k = 0; k < 8; k++) correction[k] = inst.Correction[k] - item.TrackCorrection[k];
                    item.TrackCorrection = inst.Correction;
                    double size = Hypot(inst.Corners[4] - inst.Corners[0], inst.Corners[5] - inst.Corners[1]);
                    // Back while still drawn, or hidden only a moment ago, close to where it was drawn: it glides on
                    double[]? shownFrom = item.Alpha > 0.05f && item.CurrentLocation.Length == 8 ? item.CurrentLocation
                        : (nowMedia - item.LastShownAt <= RecentShownWindow && item.LastShown.Length == 8 ? item.LastShown : null);
                    double resumeJump = double.PositiveInfinity;
                    if (shownFrom != null)
                    {
                        resumeJump = 0;
                        for (int k = 0; k < 4; k++)
                            resumeJump = Math.Max(resumeJump, Hypot(shownFrom[2 * k] - inst.Corners[2 * k],
                                shownFrom[2 * k + 1] - inst.Corners[2 * k + 1]));
                    }
                    bool stillDrawn = item.Alpha > 0.05f && item.CurrentLocation.Length == 8;
                    bool resuming = tracked && !wasTracked && item.TrackFilter.Length > 0 && shownFrom != null
                        && resumeJump <= (stillDrawn ? glideMaxJump : Math.Min(glideMaxJump, ResumeHiddenMaxJump)) * size;
                    // A new instance, or one back from out of view or a long loss, starts on its true position
                    bool appearing = item.TrackFilter.Length == 0 || (tracked && !wasTracked && !resuming);
                    if (resuming)
                    {
                        item.TrackFilter = Array.Empty<OneEuroFilter>();
                        item.TrackAppearPop = false;
                        ClearGlides(item);
                        var offset = new double[8];
                        for (int k = 0; k < 8; k++) offset[k] = shownFrom![k] - inst.Corners[k];
                        AddGlide(item, offset, nowMedia);
                    }
                    else if (!appearing && tracked && wasTracked && item.Alpha > 0.05f && item.TrackFilter.Length == 8)
                    {
                        // A visible box the tracker placed again glides by exactly that correction; by more than
                        // GlideMaxJump it is drawn anew there, crossfading. Following the scene stays immediate.
                        double jump = 0;
                        for (int k = 0; k < 4; k++) jump = Math.Max(jump, Hypot(correction[2 * k], correction[2 * k + 1]));
                        if (jump > 0.25 && jump > glideMaxJump * size)
                        {
                            item.TrackFilter = Array.Empty<OneEuroFilter>();
                            ClearGlides(item);
                            CrossfadeOut(item);
                            item.TrackAppear = 0;
                            item.TrackAppearPop = false;
                        }
                        else if (jump > 0.25)
                        {
                            for (int k = 0; k < 4; k++)
                            {
                                item.TrackFilter[2 * k].Shift(correction[2 * k]);
                                item.TrackFilter[2 * k + 1].Shift(correction[2 * k + 1]);
                            }
                            var offset = new double[8];
                            for (int k = 0; k < 8; k++) offset[k] = -correction[k];
                            AddGlide(item, offset, nowMedia);
                        }
                    }
                    if (appearing)
                    {
                        ClearGlides(item);
                        // A new code's box, and one back after it was lost: settling from larger; from out of view only fades in
                        item.TrackAppearPop = item.TrackRaw.Length == 0 || item.TrackState == BarkoderARTracker.STATE_LOST;
                        if (item.TrackAppearPop && item.Alpha <= 0.05f) item.TrackAppear = 0;
                        if (tracked && !wasTracked && item.TrackFilter.Length > 0)
                        {
                            item.TrackFilter = Array.Empty<OneEuroFilter>();
                            if (item.Alpha > 0.05f)
                            {
                                CrossfadeOut(item);
                                item.TrackAppear = 0;
                            }
                        }
                    }
                    if (item.TrackFilter.Length == 0)
                    {
                        item.TrackFilter = new OneEuroFilter[8];
                        for (int k = 0; k < 8; k++) item.TrackFilter[k] = new OneEuroFilter();
                    }
                    var pts = new double[8];
                    for (int k = 0; k < 8; k++) pts[k] = item.TrackFilter[k].Filter(inst.Corners[k], t, minCutoff);
                    // Velocity while tracked, without the corrections
                    if (tracked && wasTracked && item.TrackRaw.Length == 8 && item.TrackFilterTs > 0 && ts > item.TrackFilterTs)
                    {
                        double dt = (ts - item.TrackFilterTs) / 1e9;
                        double dx = 0, dy = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            dx += inst.Corners[2 * k] - item.TrackRaw[2 * k] - correction[2 * k];
                            dy += inst.Corners[2 * k + 1] - item.TrackRaw[2 * k + 1] - correction[2 * k + 1];
                        }
                        item.TrackVelX = item.TrackVelX * 0.5 + dx / 4 / dt * 0.5;
                        item.TrackVelY = item.TrackVelY * 0.5 + dy / 4 / dt * 0.5;
                    }
                    else if (appearing)
                    {
                        item.TrackVelX = 0;
                        item.TrackVelY = 0;
                    }
                    item.TrackFilterTs = ts;
                    item.TrackRaw = inst.Corners;
                    item.RawLocationPoints = inst.Corners;
                    item.TargetLocation = pts;
                }
                // The glide takes TransitionDuration along the curve set by acceleration and deceleration
                if (item.Glides.Count > 0)
                {
                    item.Glides.RemoveAll(g => nowMedia - g.Start >= g.Duration || g.From.Length != 8);
                    var left = new double[8];
                    foreach (var g in item.Glides)
                    {
                        double k = 1 - BarkoderARManager.TransitionEase(Math.Max(0, (nowMedia - g.Start) / g.Duration),
                            ar.LocationTransitionAcceleration, ar.LocationTransitionDeceleration);
                        for (int c = 0; c < 8; c++) left[c] += g.From[c] * k;
                    }
                    item.TrackGlide = item.Glides.Count == 0 ? None : left;
                }
                else
                {
                    item.TrackGlide = None;
                }
                if (item.TrackGlide.Length == 0)
                {
                    item.CurrentLocation = item.TargetLocation;
                }
                else
                {
                    var cur = new double[item.TargetLocation.Length];
                    for (int k = 0; k < cur.Length && k < 8; k++) cur[k] = item.TargetLocation[k] + item.TrackGlide[k];
                    item.CurrentLocation = cur;
                }
                // While lost, the box is drawn where the tracker places it; lost in a fast move it leaves with the scene
                if (inst.State == BarkoderARTracker.STATE_LOST)
                {
                    if (item.LostAnchor.Length != 8)
                    {
                        item.LostAnchor = item.CurrentLocation;
                        item.LostStart = nowMedia;
                        item.LostFast = !ar.UseGyroscope
                            && Hypot(item.TrackVelX, item.TrackVelY) > FastLossSpeed * Math.Max(_imageWidth, _imageHeight);
                    }
                    if (item.LostFast)
                    {
                        double k = LostCarry * (1 - Math.Exp(-(nowMedia - item.LostStart) / LostCarry));
                        var cur = new double[item.LostAnchor.Length];
                        for (int c = 0; c < cur.Length / 2; c++)
                        {
                            cur[2 * c] = item.LostAnchor[2 * c] + item.TrackVelX * k;
                            cur[2 * c + 1] = item.LostAnchor[2 * c + 1] + item.TrackVelY * k;
                        }
                        item.CurrentLocation = cur;
                    }
                }
                else
                {
                    item.LostAnchor = None;
                    item.LostFast = false;
                }
                if (item.Alpha > 0.3f && item.CurrentLocation.Length == 8)
                {
                    item.LastShown = item.CurrentLocation;
                    item.LastShownAt = nowMedia;
                }
                item.TrackState = inst.State;

                // ARConfig.HideOutsideScanArea: hidden while its code is outside where the decoder reads
                bool wasOutside = item.OutsideScanArea;
                item.OutsideScanArea = scanArea != null && OutsideScanArea(
                    ScanAreaDepth(item.CurrentLocation.Length == 8 ? item.CurrentLocation : inst.Corners, scanArea),
                    wasOutside, scanArea.Margin);
                if (item.OutsideScanArea) item.TrackAppearPop = false;

                // Fade out: LOST is held for a moment, then fades over lostFadeMs; out of view (or outside) hides
                double target;
                if (item.OutsideScanArea) target = 0;
                else if (inst.State == BarkoderARTracker.STATE_TRACKED) target = 1;
                else if (inst.State == BarkoderARTracker.STATE_LOST && !item.LostFast)
                {
                    double held = inst.MsInState - LostHoldMs;
                    target = held <= 0 ? 1 : Math.Max(0, 1 - held / lostFade);
                }
                else target = 0;
                double tickDt = item.TrackAppearTime > 0 ? Math.Max(0, nowMedia - item.TrackAppearTime) : 0;
                item.TrackAppearTime = nowMedia;
                item.TrackAppear = target > item.TrackAppear ? Math.Min(target, item.TrackAppear + tickDt / AppearDuration())
                    : Math.Max(target, item.TrackAppear - tickDt / FadeOutMin);
                double p = item.TrackAppear;
                double eased = p * p * (3 - 2 * p);
                // A new code's box fades in quickly at first and slowing down while it settles from larger onto the code
                float alpha = target >= 1 && item.TrackAppearPop ? (float)(1 - (1 - p) * (1 - p)) : (float)eased;
                item.Alpha = alpha;
                item.Visible = alpha > 0.01f;
                if (item.Visible)
                {
                    var drawn = item.CurrentLocation;
                    if (inst.State == BarkoderARTracker.STATE_TRACKED && lead > 0 && drawn.Length == 8)
                    {
                        // Ahead to the drawn frame
                        double sx = item.TrackVelX * lead, sy = item.TrackVelY * lead;
                        double len = Hypot(sx, sy);
                        if (len > maxShift)
                        {
                            sx = sx * maxShift / len;
                            sy = sy * maxShift / len;
                        }
                        drawn = new double[8];
                        for (int k = 0; k < 4; k++)
                        {
                            drawn[2 * k] = item.CurrentLocation[2 * k] + sx;
                            drawn[2 * k + 1] = item.CurrentLocation[2 * k + 1] + sy;
                        }
                    }
                    item.ViewZoom = eased < 1 && target >= 1 && item.TrackAppearPop && drawn.Length == 8
                        ? 1 + AppearScale() * (1 - AppearSettled(p)) : 1;
                    item.ViewLocation = drawn.Length == 8 ? drawn : null;
                }
                else
                {
                    item.ViewLocation = null;
                }
                if (tracked) item.TimeLastDetected = ElapsedMs;
            }
        }

        private static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

        // ---------------------------------------------------------------------------------------------------------
        // Drawing
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>The boxes to draw now (frame pixels): crossfading old boxes first, then the shown ones.</summary>
        public AROverlayEntry[] DrawList(Func<BarcodeResult, string> headerText)
        {
            lock (_lock)
            {
                var ar = Ar;
                var output = new List<AROverlayEntry>();
                double now = MediaTime;
                if (!_isFrozen)
                {
                    _ghosts.RemoveAll(g => !((now - g.Start) / g.Duration < 1));
                    foreach (var g in _ghosts)
                    {
                        double u = (now - g.Start) / g.Duration;
                        float a = (float)(g.FromAlpha * (1 - u));
                        if (a <= 0.01f) continue;
                        output.Add(WithAlpha(g.Entry, a));
                    }
                }
                var drawn = new Dictionary<string, AROverlayEntry>();
                foreach (var item in _items)
                {
                    if (!IsDisplayable(item) || item.ViewLocation == null || item.ViewLocation.Length != 8)
                    {
                        item.HeaderEdgeIndex = -1;
                        continue;
                    }
                    var v = item.ViewLocation;
                    if (ar.LocationType == BarkoderARLocationType.Tight)
                        item.HeaderEdgeIndex = StableTopEdgeIndex(v, item.HeaderEdgeIndex);
                    bool selected = item.Selected && !item.IsPending;
                    bool headerShown = ar.HeaderShowMode == BarkoderARHeaderShowMode.Always ||
                                       (ar.HeaderShowMode == BarkoderARHeaderShowMode.OnSelected && selected);
                    var entry = EntryOf(v, selected, _isFrozen ? 1f : item.Alpha, _isFrozen ? 1f : (float)item.ViewZoom,
                        ar.LocationType == BarkoderARLocationType.Tight ? item.HeaderEdgeIndex : -1,
                        headerShown && item.Result != null ? headerText(item.Result) : "");
                    entry.Skipped = ar.ShowSkippedShade && SkippedNow(item);
                    output.Add(entry);
                    drawn[item.Id] = entry;
                }
                _lastDrawn = drawn;
                return output.ToArray();
            }
        }

        private static AROverlayEntry EntryOf(double[] v, bool selected, float alpha, float zoom, int headerEdge, string header)
        {
            float minX = (float)Math.Min(Math.Min(v[0], v[2]), Math.Min(v[4], v[6]));
            float maxX = (float)Math.Max(Math.Max(v[0], v[2]), Math.Max(v[4], v[6]));
            float minY = (float)Math.Min(Math.Min(v[1], v[3]), Math.Min(v[5], v[7]));
            float maxY = (float)Math.Max(Math.Max(v[1], v[3]), Math.Max(v[5], v[7]));
            return new AROverlayEntry
            {
                Left = minX,
                Top = minY,
                Right = maxX,
                Bottom = maxY,
                P0 = new Models.PointF((float)v[0], (float)v[1]),
                P1 = new Models.PointF((float)v[2], (float)v[3]),
                P2 = new Models.PointF((float)v[4], (float)v[5]),
                P3 = new Models.PointF((float)v[6], (float)v[7]),
                HasPolygon = true,
                IsSelected = selected,
                Alpha = alpha,
                Zoom = zoom,
                HeaderEdge = headerEdge,
                HeaderText = header
            };
        }

        private static AROverlayEntry WithAlpha(AROverlayEntry e, float alpha) => new()
        {
            Left = e.Left,
            Top = e.Top,
            Right = e.Right,
            Bottom = e.Bottom,
            P0 = e.P0,
            P1 = e.P1,
            P2 = e.P2,
            P3 = e.P3,
            HasPolygon = e.HasPolygon,
            IsSelected = e.IsSelected,
            Alpha = alpha,
            Zoom = e.Zoom,
            HeaderEdge = e.HeaderEdge,
            HeaderText = e.HeaderText,
            Skipped = e.Skipped
        };

        /// <summary>The scene motion check of the newest tick (ARConfig.ShowSceneMotion); null when off.</summary>
        public SceneMotionOverlay? SceneMotion
        {
            get
            {
                lock (_lock) return _isFrozen ? null : _sceneMotion;
            }
        }

        /// <summary>
        /// The header edge sticks (corners keep their order per instance): another edge takes over only when its middle
        /// is higher by more than 10 % of its length.
        /// </summary>
        internal static int StableTopEdgeIndex(double[] points, int previous)
        {
            int candidate = FindTopEdgeIndex(points);
            if (previous < 0 || previous > 3 || previous == candidate) return candidate;
            double length = Hypot(points[2 * ((candidate + 1) % 4)] - points[2 * candidate],
                points[2 * ((candidate + 1) % 4) + 1] - points[2 * candidate + 1]);
            return MidY(points, candidate) < MidY(points, previous) - 0.1 * length ? candidate : previous;
        }

        private static double MidY(double[] points, int i) => (points[2 * i + 1] + points[2 * ((i + 1) % 4) + 1]) / 2;

        /// <summary>Header edge of a quad: edge i runs from point i to point (i + 1) % 4 (iOS findTopEdgeIndex).</summary>
        internal static int FindTopEdgeIndex(double[] p)
        {
            double width1 = Hypot(p[2] - p[0], p[3] - p[1]);
            double width2 = Hypot(p[6] - p[4], p[7] - p[5]);
            double height1 = Hypot(p[4] - p[2], p[5] - p[3]);
            double height2 = Hypot(p[0] - p[6], p[1] - p[7]);
            double avgWidth = (width1 + width2) / 2;
            double avgHeight = (height1 + height2) / 2;
            double aspectRatio = avgWidth / avgHeight;
            if (aspectRatio > 0.8 && aspectRatio < 1.2)
            {
                int bestEdgeIndex = 0;
                double smallestMidY = double.MaxValue, smallestAbsDy = double.MaxValue;
                for (int i = 0; i < 4; i++)
                {
                    double sy = p[2 * i + 1], ey = p[2 * ((i + 1) % 4) + 1];
                    double mid = (sy + ey) / 2;
                    double absDy = Math.Abs(ey - sy);
                    bool isBetter = mid < smallestMidY || (Math.Abs(mid - smallestMidY) < 0.001 && absDy < smallestAbsDy);
                    if (isBetter)
                    {
                        smallestMidY = mid;
                        smallestAbsDy = absDy;
                        bestEdgeIndex = i;
                    }
                }
                return bestEdgeIndex;
            }
            if (avgWidth > avgHeight)
            {
                double midY01 = (p[1] + p[3]) / 2, midY23 = (p[5] + p[7]) / 2;
                return midY01 < midY23 ? 0 : 2;
            }
            double midY12 = (p[3] + p[5]) / 2, midY30 = (p[7] + p[1]) / 2;
            return midY12 < midY30 ? 1 : 3;
        }

        // ---------------------------------------------------------------------------------------------------------
        // Freeze
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Freeze: the boxes as they are in the frozen frame (the tracker has processed it), drawn without animation
        /// until Unfreeze; items the frame doesn't show are hidden. Taps still select.
        /// </summary>
        public void Freeze(long frameTimestampNs)
        {
            lock (_lock)
            {
                _isFrozen = true;
                _ghosts.Clear();
                _sceneMotion = null;
                if (_tracker == null || frameTimestampNs == 0 || !_hasImageSize) return;
                _tracker.Flush();
                foreach (var item in _items)
                {
                    if (item.TrackId == 0 || item.TrackDead) continue;
                    var pts = item.Visible && !item.OutsideScanArea ? _tracker.Corners(item.TrackId, frameTimestampNs) : null;
                    if (pts == null)
                    {
                        item.Visible = false;
                        item.ViewLocation = null;
                        continue;
                    }
                    item.CurrentLocation = pts;
                    item.RawLocationPoints = pts;
                    item.ViewLocation = pts;
                    item.ViewZoom = 1;
                }
            }
        }

        /// <summary>
        /// Scanning goes on after a freeze. The camera kept running (its frames kept being tracked), so the boxes go on
        /// from where the tracker has them now.
        /// </summary>
        public void Unfreeze()
        {
            lock (_lock)
            {
                _isFrozen = false;
                foreach (var item in _items) item.TrackAppearTime = 0;
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // Taps
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// A tap at (x, y), frame pixels; minTarget: the smallest tap target (frame pixels; the overlay draws in the
        /// frame, the view scales it). Returns whether it hit a box.
        /// </summary>
        public bool HandleTap(float x, float y, double minTarget)
        {
            lock (_lock)
            {
                if (IsNonInteractiveLikeMode() || _isPaused || !_hasImageSize) return false;
                int hit = HitTestIndex(x, y, minTarget);
                if (hit < 0) return false;
                ToggleSelection(hit);
                return true;
            }
        }

        /// <summary>Whether a touch at (x, y), frame pixels, is on a drawn box (Android isTapOnOverlay): no double-tap freeze there.</summary>
        public bool IsTapOnOverlay(float x, float y, double minTarget)
        {
            lock (_lock) return HitTestIndex(x, y, minTarget) >= 0;
        }

        /// <summary>The item a touch at (x, y) selects, or -1 (the drawn box, its header, at least minTarget square).</summary>
        private int HitTestIndex(float x, float y, double minSide)
        {
            var ar = Ar;
            int best = -1;
            double bestDistance = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                var polygon = item.ViewLocation;
                if (polygon == null || polygon.Length != 8) continue;
                if (!_isFrozen && (!item.Visible || item.Alpha <= 0.5f)) continue;
                if (_isFrozen && !item.Visible) continue;
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    minX = Math.Min(minX, polygon[2 * k]);
                    minY = Math.Min(minY, polygon[2 * k + 1]);
                    maxX = Math.Max(maxX, polygon[2 * k]);
                    maxY = Math.Max(maxY, polygon[2 * k + 1]);
                }
                bool hit = ar.LocationType == BarkoderARLocationType.BoundingBox
                    ? x >= minX && x <= maxX && y >= minY && y <= maxY
                    : PointInPolygon(polygon, x, y);
                if (!hit)
                {
                    double left = minX, top = minY, right = maxX, bottom = maxY;
                    bool headerShown = ar.HeaderShowMode == BarkoderARHeaderShowMode.Always ||
                                       (ar.HeaderShowMode == BarkoderARHeaderShowMode.OnSelected && item.Selected);
                    if (headerShown) top = Math.Min(top, minY - ar.HeaderHeight);
                    double w = right - left, h = bottom - top;
                    if (w < minSide)
                    {
                        left -= (minSide - w) / 2;
                        right += (minSide - w) / 2;
                    }
                    if (h < minSide)
                    {
                        top -= (minSide - h) / 2;
                        bottom += (minSide - h) / 2;
                    }
                    hit = x >= left && x <= right && y >= top && y <= bottom;
                }
                if (!hit) continue;
                double d = Hypot((minX + maxX) / 2 - x, (minY + maxY) / 2 - y);
                if (best < 0 || d < bestDistance)
                {
                    best = i;
                    bestDistance = d;
                }
            }
            return best;
        }

        private static bool PointInPolygon(double[] polygon, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = 3; i < 4; j = i++)
            {
                double ax = polygon[2 * i], ay = polygon[2 * i + 1], bx = polygon[2 * j], by = polygon[2 * j + 1];
                if ((ay > y) != (by > y) && x < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
            }
            return inside;
        }

        private void ToggleSelection(int index)
        {
            var ar = Ar;
            var item = _items[index];
            // Still being confirmed: selecting it would skip the confirmation
            if (item.IsPending) return;
            // A match filter: unmatched results are shown but can't be selected by hand
            if (IsMatchFilterModeActive() && !item.IsMatched && !item.Selected) return;
            int cap = EffectiveResultLimit();
            if (cap > 0 && !item.Selected && GetReturnCacheItems(false).Count >= cap)
            {
                EnforceSelectedResultsLimit();
                return;
            }
            bool wasSelected = item.Selected;
            item.Selected = !item.Selected;
            if (item.Selected)
            {
                item.SelectedAt = ElapsedMs;
            }
            else
            {
                item.SelectedAt = NoDate;
                item.WasThumbnailSent = false;
            }
            if (wasSelected && !item.Selected) item.Thumbnail = null;
            if (!wasSelected && item.Selected && item.Thumbnail == null && ar.BarcodeThumbnailOnResult)
                item.Thumbnail = MakeThumbnail(ThumbnailSourcePoints(item));
            if (!wasSelected && !IsNonInteractiveLikeMode()) PlayBeep();

            var selectedResults = GetReturnResults(false);
            var visibleItems = GetResultItemsForImageRendering();
            // Deselected, and nothing selected or visible: no image
            bool noImage = wasSelected && !item.Selected && visibleItems.Count == 0;
            if (!wasSelected && item.Selected)
            {
                var thumbs = ar.BarcodeThumbnailOnResult
                    ? (item.Thumbnail != null ? new[] { item.Thumbnail } : Array.Empty<byte[]>()) : null;
                if (!ar.EmitResultsAtSessionEndOnly)
                {
                    item.WasThumbnailSent = true;
                    _host.ArDeliverResults(Payload(selectedResults, thumbs, noImage, visibleItems));
                }
            }
            else if (wasSelected && !item.Selected)
            {
                if (!ar.EmitResultsAtSessionEndOnly)
                    _host.ArDeliverResults(Payload(selectedResults, null, noImage, visibleItems));
            }
            EnforceSelectedResultsLimit();
        }

        /// <summary>Selects every barcode now visible (as Android selectVisibleBarcodes).</summary>
        public void SelectVisibleBarcodes()
        {
            lock (_lock)
            {
                if (_isPaused || !_hasImageSize) return;
                var ar = Ar;
                var visibleItems = _items.Where(item => item.Visible && !item.IsPending &&
                    !(IsMatchFilterModeActive() && !item.IsMatched)).ToList();
                if (visibleItems.Count == 0) return;
                visibleItems.Sort((a, b) => b.TimeLastDetected.CompareTo(a.TimeLastDetected));
                int cap = EffectiveResultLimit();
                int alreadySelected = GetSelectedCacheItems().Count;
                int capacityRemaining = cap > 0 ? Math.Max(cap - alreadySelected, 0) : int.MaxValue;
                var newlySelected = new List<Item>();
                foreach (var item in visibleItems)
                {
                    if (item.Selected) continue;
                    if (capacityRemaining == 0) break;
                    item.Selected = true;
                    item.SelectedAt = ElapsedMs;
                    item.WasThumbnailSent = false;
                    newlySelected.Add(item);
                    capacityRemaining--;
                    if (item.Thumbnail == null && ar.BarcodeThumbnailOnResult)
                        item.Thumbnail = MakeThumbnail(ThumbnailSourcePoints(item));
                }
                if (newlySelected.Count == 0) return;
                if (!IsNonInteractiveLikeMode()) PlayBeep();
                var selectedResults = GetReturnResults(false);
                byte[][]? thumbs = null;
                if (ar.BarcodeThumbnailOnResult)
                    thumbs = newlySelected.Where(i => i.Thumbnail != null).Select(i => i.Thumbnail!).ToArray();
                if (!ar.EmitResultsAtSessionEndOnly)
                {
                    foreach (var item in newlySelected) item.WasThumbnailSent = true;
                    _host.ArDeliverResults(Payload(selectedResults, thumbs, false, null));
                }
                EnforceSelectedResultsLimit();
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // Result limit and emission
        // ---------------------------------------------------------------------------------------------------------

        private void EnforceSelectedResultsLimit()
        {
            var ar = Ar;
            int cap = EffectiveResultLimit();
            if (cap <= 0) return;
            var selected = GetReturnCacheItems(true);
            if (selected.Count < cap) return;
            var results = ResultsOf(selected);
            var thumbnails = ar.BarcodeThumbnailOnResult ? ThumbnailsOf(selected) : null;
            var payload = Payload(results, thumbnails, false, null);
            bool canReset = ar.ARMode == BarkoderARMode.InteractiveDisabled && ar.ContinueScanningOnLimit;
            if (canReset)
            {
                if (ar.EmitResultsAtSessionEndOnly) _host.ArDeliverResults(payload);
                // A moment so the last selection is seen before the reset clears the boxes
                _ = Task.Delay(250).ContinueWith(_ =>
                {
                    if (!_released) _host.ArResetSession();
                }, TaskScheduler.Default);
                if (_isFrozen)
                {
                    _ = Task.Delay(50).ContinueWith(_ =>
                    {
                        if (!_released) _host.ArUnfreeze();
                    }, TaskScheduler.Default);
                }
                return;
            }
            if (ar.EmitResultsAtSessionEndOnly) _host.ArEndSession(payload);
            else _host.ArStopWithoutEmit();
        }

        /// <summary>Deferred mode (EmitResultsAtSessionEndOnly): the selected results, once, at the end of the session.</summary>
        public bool EmitDeferredResults()
        {
            lock (_lock)
            {
                if (!Ar.EmitResultsAtSessionEndOnly) return false;
                var selected = GetReturnCacheItems(true);
                if (selected.Count == 0) return false;
                var results = ResultsOf(selected);
                var thumbnails = Ar.BarcodeThumbnailOnResult ? ThumbnailsOf(selected) : null;
                _host.ArDeliverResults(Payload(results, thumbnails, false, null));
                return true;
            }
        }

        /// <summary>
        /// What goes with the results: with ARConfig.ImageResultEnabled the newest decoded frame, and with
        /// LocationInImageResultEnabled the results to draw into it (visible: GetResultItemsForImageRendering).
        /// </summary>
        private ARPayload Payload(BarcodeResult[] results, byte[][]? thumbnails, bool noImage, List<Item>? visible)
        {
            var payload = new ARPayload { Results = results, Thumbnails = thumbnails };
            if (!noImage && Ar.ImageResultEnabled && HasPixels())
            {
                payload.Image = _lastDecodedImage;
                payload.ImageWidth = _lastDecodedWidth;
                payload.ImageHeight = _lastDecodedHeight;
                if (_config.LocationInImageResultEnabled)
                {
                    visible ??= GetResultItemsForImageRendering();
                    payload.ImageResults = visible.Where(i => i.Result != null && i.RawLocationPoints.Length == 8)
                        .Select(i => WithLocation(i.Result!, i.RawLocationPoints)).ToArray();
                }
            }
            return payload;
        }

        private static byte[][] ThumbnailsOf(List<Item> items) =>
            items.Where(i => i.Thumbnail != null).Select(i => i.Thumbnail!).ToArray();

        private BarcodeResult[] ResultsOf(List<Item> items) => items.Select(ResultWithTrackedLocation).ToArray();

        /// <summary>A copy of r with its location at the given corners.</summary>
        private static BarcodeResult WithLocation(BarcodeResult r, double[] p)
        {
            var loc = new BarcodeLocation(
                new Models.PointF((float)p[0], (float)p[1]), new Models.PointF((float)p[2], (float)p[3]),
                new Models.PointF((float)p[4], (float)p[5]), new Models.PointF((float)p[6], (float)p[7]));
            var copy = (BarcodeResult)r.Clone();
            copy.Location = loc;
            return copy;
        }

        /// <summary>A result's location is its instance's corners in the newest decoded frame (the image result's).</summary>
        private BarcodeResult ResultWithTrackedLocation(Item item)
        {
            var r = item.Result!;
            var tracked = TrackedPoints(item, _lastDecodeTs);
            // A copy: the app gets it on another thread while the cache keeps its own
            if (tracked != null && BarkoderARTracker.HasFourPoints(r))
                return WithLocation(r, tracked);
            return r;
        }

        private double[]? TrackedPoints(Item item, long timestampNs)
        {
            if (_tracker == null || item.TrackId == 0 || timestampNs == 0) return null;
            return _tracker.Corners(item.TrackId, timestampNs);
        }

        private double[] ThumbnailSourcePoints(Item item) => TrackedPoints(item, _lastDecodeTs) ?? item.RawLocationPoints;

        // ---------------------------------------------------------------------------------------------------------
        // Modes and payload selection
        // ---------------------------------------------------------------------------------------------------------

        private void PlayBeep()
        {
            if (_config.BeepOnSuccessEnabled) _host.ArBeep();
        }

        private bool IsMatchFilterModeActive() =>
            Ar.ARMode == BarkoderARMode.MatchFilter && !string.IsNullOrEmpty(_config.DecoderConfig.MatchFilter);

        private bool IsNonInteractiveLikeMode() =>
            Ar.ARMode == BarkoderARMode.NonInteractive || Ar.ARMode == BarkoderARMode.MatchFilter;

        private bool ShouldAutoSelectNewResultsByDefault() =>
            Ar.ARMode == BarkoderARMode.NonInteractive || Ar.ARMode == BarkoderARMode.InteractiveEnabled ||
            Ar.ARMode == BarkoderARMode.MatchFilter;

        private bool ShouldDisplayOnlyMatchedResultsForActiveMatchFilter() =>
            IsMatchFilterModeActive() && Ar.DisplayOnlyMatchedResults;

        private bool IsDisplayable(Item item)
        {
            if (!item.Visible) return false;
            if (ShouldDisplayOnlyMatchedResultsForActiveMatchFilter()) return item.IsMatched;
            return true;
        }

        private bool ShouldReturnAllResultsForActiveMatchFilter() =>
            IsMatchFilterModeActive() && !Ar.ReturnOnlyMatchedResults;

        private bool IsReturnable(Item item)
        {
            if (item.IsPending) return false;
            if (ShouldReturnAllResultsForActiveMatchFilter()) return true;
            return item.Selected;
        }

        private List<Item> GetReturnCacheItems(bool limit)
        {
            List<Item> items;
            if (ShouldReturnAllResultsForActiveMatchFilter())
            {
                items = _items.Where(i => !i.IsPending).ToList();
                items.Sort((a, b) =>
                {
                    if (a.Selected != b.Selected) return a.Selected ? -1 : 1;
                    long lhs = a.SelectedAt != NoDate ? a.SelectedAt : a.TimeLastDetected;
                    long rhs = b.SelectedAt != NoDate ? b.SelectedAt : b.TimeLastDetected;
                    return lhs.CompareTo(rhs);
                });
            }
            else
            {
                items = GetSelectedCacheItems();
            }
            if (!limit || EffectiveResultLimit() <= 0) return items;
            return items.Take(EffectiveResultLimit()).ToList();
        }

        private BarcodeResult[] GetReturnResults(bool limit) => ResultsOf(GetReturnCacheItems(limit));

        private List<Item> GetSelectedCacheItems() =>
            _items.Where(i => i.Selected && i.Result != null).OrderBy(i => i.SelectedAt).ToList();

        /// <summary>All selected results, oldest selection first.</summary>
        public BarcodeResult[] GetSelectedResults()
        {
            lock (_lock) return GetSelectedCacheItems().Select(i => i.Result!).ToArray();
        }

        /// <summary>The results the app gets now (selected; with a match filter returning all: every confirmed one).</summary>
        public int SelectedCount
        {
            get
            {
                lock (_lock) return GetSelectedCacheItems().Count;
            }
        }

        /// <summary>Items in the cache (results kept, with or without a box).</summary>
        public int Count
        {
            get
            {
                lock (_lock) return _items.Count;
            }
        }

        /// <summary>For tests: (key, text, selected, pending, visible, alpha, track id, view corners) of every item.</summary>
        internal List<(string Key, string Text, bool Selected, bool Pending, bool Visible, float Alpha, uint TrackId, double[]? View)> DebugItems()
        {
            lock (_lock)
                return _items.Select(i => (i.Id, i.Result?.TextualData ?? "", i.Selected, i.IsPending, i.Visible, i.Alpha,
                    i.TrackId, i.ViewLocation)).ToList();
        }

        /// <summary>The selected (or, with a match filter, displayed) items to draw into the image result, where they are in it.</summary>
        private List<Item> GetResultItemsForImageRendering()
        {
            var ar = Ar;
            double refreshInterval = ar.OverlayRefresh == BarkoderAROverlayRefresh.Normal ? 1.0 / 30.0 : 1.0 / 60.0;
            double timeWindowMs = refreshInterval * 10 * 1000;
            long now = ElapsedMs;
            var items = new List<Item>();
            foreach (var item in _items)
            {
                if (!item.Visible) continue;
                bool isRecent = _isFrozen || now - item.TimeLastDetected <= timeWindowMs;
                if (!isRecent) continue;
                if (ar.ARMode == BarkoderARMode.MatchFilter)
                {
                    if (!ar.DisplayOnlyMatchedResults || item.IsMatched) items.Add(item);
                    continue;
                }
                if (item.Selected) items.Add(item);
            }
            if (_tracker == null) return items;
            var output = new List<Item>();
            foreach (var item in items)
            {
                var pts = TrackedPoints(item, _lastDecodeTs);
                if (pts == null) continue;
                var copy = item.Copy();
                copy.RawLocationPoints = pts;
                output.Add(copy);
            }
            return output;
        }

        // ---------------------------------------------------------------------------------------------------------
        // Skip regions (ARConfig.SkipTrackedRegions)
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Regions of the frame about to be decoded that hold codes the tracker holds steadily, 8 floats each (frame
        /// pixels); empty when none. Any thread (the decode's), right before the decode.
        /// </summary>
        public float[][] SkipRegions(long frameTimestampNs)
        {
            var t = _tracker;
            var ar = Ar;
            int refreshMs = ar.SkipRefreshMs > 0 ? ar.SkipRefreshMs : SkipRefreshMsDefault;
            float maxSpeed = ar.SkipMaxSpeedPercent > 0 ? ar.SkipMaxSpeedPercent / 100f : 0.05f;
            // The boxes as they are: the decoder applies its own overlap rule
            var r = t != null && !_released ? t.SkipRegions(frameTimestampNs, refreshMs, false, maxSpeed, ar.SkipLookWhileMoving)
                : Array.Empty<float[]>();
            lock (_lock)
            {
                _lastSkip = r;
                _lastSkipAt = ElapsedMs;
            }
            return r;
        }

        /// <summary>A box whose centre is in a region the decoder skipped on its last frame (drawn a shade darker).</summary>
        private bool SkippedNow(Item item)
        {
            var regions = _lastSkip;
            if (regions == null || regions.Length == 0 || ElapsedMs - _lastSkipAt > 500) return false;
            var loc = item.TargetLocation;
            if (loc.Length != 8) return false;
            double cx = (loc[0] + loc[2] + loc[4] + loc[6]) / 4, cy = (loc[1] + loc[3] + loc[5] + loc[7]) / 4;
            foreach (var q in regions)
            {
                if (q == null || q.Length != 8) continue;
                int pos = 0, neg = 0;
                for (int k = 0; k < 4; k++)
                {
                    double ax = q[2 * k], ay = q[2 * k + 1], bx = q[(2 * k + 2) % 8], by = q[(2 * k + 3) % 8];
                    double cross = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                    if (cross > 0) pos++;
                    else if (cross < 0) neg++;
                }
                if (pos == 0 || neg == 0) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------------------------------------------------
        // Scene motion check (diagnostics)
        // ---------------------------------------------------------------------------------------------------------

        private void UpdateSceneMotion(BarkoderARTracker.SceneMotion motion, float[] stats, long snapshotTs)
        {
            // Overlay coordinates are the frame's: the motion is drawn as measured
            double w = _imageWidth, h = _imageHeight;
            var output = new SceneMotionOverlay { Tracking = motion.Source == BkTrackNative.SCENE_IMAGE };
            var p = new double[2];
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    int cell = row * 3 + col;
                    double vx = w * (col + 0.5) / 3, vy = h * (row + 0.5) / 3;
                    p[0] = vx;
                    p[1] = vy;
                    ApplyH(motion.FrameH, p);
                    output.Arrows[cell * 4] = (float)vx;
                    output.Arrows[cell * 4 + 1] = (float)vy;
                    output.Arrows[cell * 4 + 2] = (float)(vx + 6 * (p[0] - vx));
                    output.Arrows[cell * 4 + 3] = (float)(vy + 6 * (p[1] - vy));
                }
            }
            for (int i = 0; i < 18; i++) output.Dots[i] = (float)motion.Grid[i];
            var f = Measure(motion.FrameH, w / 2, h / 2);
            var tot = Measure(motion.TotalH, w / 2, h / 2);
            if (snapshotTs != _sceneLastTs)
            {
                double k = _sceneLastTs == 0 ? 1.0 : 0.1;
                _sceneStepMs += k * (stats[0] - _sceneStepMs);
                _scenePushMs += k * (stats[1] - _scenePushMs);
                if (_sceneLastTs != 0 && snapshotTs > _sceneLastTs)
                {
                    double fps = 1e9 / (snapshotTs - _sceneLastTs);
                    _sceneFps = _sceneFps == 0 ? fps : _sceneFps + 0.1 * (fps - _sceneFps);
                }
                _sceneLastTs = snapshotTs;
            }
            string state = motion.Source switch
            {
                BkTrackNative.SCENE_IMAGE => $"tracking (image motion), {motion.Inliers} points agree",
                BkTrackNative.SCENE_TOO_FAST => "TOO FAST: not tracked, positions cleared",
                BkTrackNative.SCENE_GYRO => "BLUR: not tracked (gyroscope only), positions cleared",
                _ => "NO MOTION: not tracked, positions cleared"
            };
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("frame dx ").Append(Signed(f[0], 1)).Append(" dy ").Append(Signed(f[1], 1))
                .Append(" px zoom ").Append(Signed((f[2] - 1) * 100, 2)).Append(" pct rot ").Append(Signed(f[3], 2)).Append(" deg\n");
            sb.Append("camera X ").Append(Signed(-tot[0], 0)).Append(" Y ").Append(Signed(-tot[1], 0))
                .Append(string.Format(ci, " px dist {0:0.000}x roll ", 1 / Math.Max(tot[2], 1e-3)))
                .Append(Signed(-tot[3], 1)).Append(" deg\n");
            sb.Append(state).Append(" (arrows = image motion x6)\n");
            sb.Append(string.Format(ci, "time per frame: step {0:0.0} ms + push {1:0.0} ms = {2:0.0} ms {3:0} fps dropped {4}",
                _sceneStepMs, _scenePushMs, _sceneStepMs + _scenePushMs, _sceneFps, (int)stats[2]));
            output.Text = sb.ToString();
            _sceneMotion = output;
        }

        /// <summary>"+1.5" / "-0.3" / "+0.0" (as %+.1f): rounded first, so a value rounding to 0 has no stray "-".</summary>
        internal static string Signed(double v, int decimals)
        {
            double r = Math.Round(v, decimals, MidpointRounding.AwayFromZero);
            if (r == 0 || double.IsNaN(r)) r = 0;
            var text = r.ToString("F" + decimals, CultureInfo.InvariantCulture);
            return r >= 0 ? "+" + text : text;
        }

        private static void ApplyH(double[] h, double[] p)
        {
            double x = p[0], y = p[1];
            double w = h[6] * x + h[7] * y + h[8];
            p[0] = (h[0] * x + h[1] * y + h[2]) / w;
            p[1] = (h[3] * x + h[4] * y + h[5]) / w;
        }

        /// <summary>dx, dy, scale, degrees of a motion at (cx, cy).</summary>
        private static double[] Measure(double[] h, double cx, double cy)
        {
            var p = new[] { cx, cy };
            ApplyH(h, p);
            double c1x = p[0], c1y = p[1];
            p[0] = cx + 100;
            p[1] = cy;
            ApplyH(h, p);
            double ex = p[0], ey = p[1];
            return new[] { c1x - cx, c1y - cy, Hypot(ex - c1x, ey - c1y) / 100, Math.Atan2(ey - c1y, ex - c1x) * 180 / Math.PI };
        }

        // ---------------------------------------------------------------------------------------------------------
        // Release
        // ---------------------------------------------------------------------------------------------------------

        /// <summary>Drops every result and instance and frees the tracker. Any thread.</summary>
        public void Release()
        {
            _released = true;
            lock (_lock)
            {
                _items.Clear();
                _ghosts.Clear();
                _confirmedInstances.Clear();
                _sceneMotion = null;
                _tracker?.Dispose();
                _tracker = null;
                _lastDecodedImage = null;
            }
        }
    }
}
