using Barkoder.Windows.Config;
using Barkoder.Windows.Models;
using System.Diagnostics;

namespace Barkoder.Windows.UI
{
    /// <summary>
    /// Manages AR barcode result caching, position interpolation, and selection state.
    /// Analogous to BarkoderARManager (iOS) / LocationAROverlay cache (Android).
    /// </summary>
    internal class BarkoderARManager
    {
        // Android BarkoderARManager's constants
        /// <summary>Longest glide (at the lowest locationTransitionSpeed, 0.1), seconds.</summary>
        internal const double GlideMaxDuration = 0.5;
        /// <summary>A visible box never disappears faster than this (s): it fades out instead.</summary>
        internal const double FadeOutMin = 0.15;
        /// <summary>A box appears over this long (s) unless AppearDurationMs is set.</summary>
        internal const double DefaultAppearDuration = 0.15;
        /// <summary>A new code's box starts this much larger (0.08: 108 %) unless AppearStartPercent is set.</summary>
        internal const double DefaultAppearScale = 0.08;
        /// <summary>A box whose appearance is below this is treated as gone: it appears again in place.</summary>
        private const double HiddenAppear = 0.05;

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static double NowSeconds => Clock.Elapsed.TotalSeconds;

        private readonly Dictionary<string, ARCacheEntry> _cache = new();
        private readonly object _lock = new();

        /// <summary>
        /// Update the cache with new decode results. Existing entries glide to their new place; new entries are added
        /// and appear. Entries not seen fade out once ResultDisappearanceDelayMs has passed (but stay in the cache, so a
        /// barcode seen again keeps its selection). A barcode still being confirmed (isConfirmed false) is drawn but not
        /// auto-selected until it is confirmed.
        /// Returns the list of keys for entries that were auto-selected.
        /// </summary>
        public List<string> UpdateResults(BarcodeResult[] results, BarkoderARConfig arConfig,
            Func<BarcodeResult, bool>? isConfirmed = null)
        {
            var newlySelected = new List<string>();

            lock (_lock)
            {
                var now = DateTime.UtcNow;
                var t = NowSeconds;

                foreach (var result in results)
                {
                    if (result.Location == null) continue;

                    var key = $"{result.BarcodeTypeName}:{result.TextualData}";
                    var confirmed = isConfirmed?.Invoke(result) ?? true;
                    var targetLoc = ComputeOverlayRect(result.Location, arConfig.LocationType);

                    if (_cache.TryGetValue(key, out var entry))
                    {
                        // Already in cache — move it, no re-select
                        AdvanceEntry(entry, t, now, arConfig);
                        Retarget(entry, targetLoc, t, arConfig);
                        entry.LastDetectedTime = now;
                        entry.IsFadingOut = false;
                        entry.IsVisible = true;
                        entry.Result = result;
                        entry.BarcodeTypeName = result.BarcodeTypeName;

                        if (arConfig.ARMode == BarkoderARMode.MatchFilter)
                        {
                            // In MatchFilter mode, selection always follows native match state:
                            // matched => selected (green), non-matched => non-selected (red).
                            if (result.IsMatched)
                            {
                                if (!entry.IsSelected && confirmed && CanSelectMore(arConfig))
                                {
                                    entry.IsSelected = true;
                                    entry.SelectedAt = now;
                                    newlySelected.Add(key);
                                }
                            }
                            else if (entry.IsSelected)
                            {
                                entry.IsSelected = false;
                                entry.SelectedAt = null;
                                entry.WasThumbnailSent = false;
                            }
                            entry.AutoSelectDecided = entry.AutoSelectDecided || confirmed;
                        }
                        else if (!entry.AutoSelectDecided && confirmed)
                        {
                            // Confirmed only now: selected as a new barcode would have been
                            entry.AutoSelectDecided = true;
                            if (!entry.IsSelected && WantsAutoSelect(arConfig, result) && CanSelectMore(arConfig))
                            {
                                entry.IsSelected = true;
                                entry.SelectedAt = now;
                                newlySelected.Add(key);
                            }
                        }
                    }
                    else
                    {
                        // New barcode — auto-select based on mode, once confirmed
                        bool autoSelect = confirmed && WantsAutoSelect(arConfig, result) && CanSelectMore(arConfig);

                        var newEntry = new ARCacheEntry
                        {
                            Key = key,
                            Result = result,
                            TextualData = result.TextualData,
                            BarcodeTypeName = result.BarcodeTypeName,
                            CurrentLocation = targetLoc,
                            TargetLocation = targetLoc,
                            GlideFrom = targetLoc,
                            LastDetectedTime = now,
                            IsSelected = autoSelect,
                            SelectedAt = autoSelect ? now : null,
                            AutoSelectDecided = confirmed,
                            Alpha = 0f,
                            Appear = 0,
                            AppearTime = t,
                            AppearPop = true,
                            IsFadingOut = false,
                            IsVisible = true,
                            WasThumbnailSent = false
                        };
                        _cache[key] = newEntry;

                        if (autoSelect)
                            newlySelected.Add(key);
                    }
                }

                // Mark unseen entries past the disappearance delay as fading (kept in cache for re-detection)
                foreach (var entry in _cache.Values)
                    UpdateVisibility(entry, now, arConfig);
            }

            return newlySelected;
        }

        /// <summary>
        /// Advance every entry's glide, appearance and fade to now. Call before drawing.
        /// </summary>
        public void Advance(BarkoderARConfig arConfig)
        {
            lock (_lock)
            {
                var now = DateTime.UtcNow;
                var t = NowSeconds;
                foreach (var entry in _cache.Values)
                    AdvanceEntry(entry, t, now, arConfig);
            }
        }

        /// <summary>
        /// Scanning goes on after a freeze, during which time stood still (Advance was not called): the boxes shown get
        /// ResultDisappearanceDelayMs again to be seen before they fade, and their appearance goes on from where it was.
        /// </summary>
        public void ResumeAfterFreeze()
        {
            lock (_lock)
            {
                var now = DateTime.UtcNow;
                foreach (var entry in _cache.Values)
                {
                    if (entry.IsVisible)
                        entry.LastDetectedTime = now;
                    entry.AppearTime = null;
                }
            }
        }

        private static bool WantsAutoSelect(BarkoderARConfig arConfig, BarcodeResult result)
            => arConfig.ARMode == BarkoderARMode.InteractiveEnabled ||
               arConfig.ARMode == BarkoderARMode.NonInteractive ||
               (arConfig.ARMode == BarkoderARMode.MatchFilter && result.IsMatched);

        private bool CanSelectMore(BarkoderARConfig arConfig)
            => arConfig.ResultLimit <= 0 || _cache.Values.Count(e => e.IsSelected) < arConfig.ResultLimit;

        private static void UpdateVisibility(ARCacheEntry entry, DateTime now, BarkoderARConfig arConfig)
        {
            var visible = (now - entry.LastDetectedTime).TotalMilliseconds <= arConfig.ResultDisappearanceDelayMs;
            entry.IsVisible = visible;
            entry.IsFadingOut = !visible;
        }

        /// <summary>
        /// A new place for a box: it glides there from where it is drawn now (LocationTransitionSpeed,
        /// LocationTransitionAcceleration, LocationTransitionDeceleration); a jump of more than GlideMaxJump barcode
        /// sizes, or a box already gone, appears again in place.
        /// </summary>
        private static void Retarget(ARCacheEntry entry, AROverlayRect target, double t, BarkoderARConfig arConfig)
        {
            var drawn = entry.CurrentLocation;
            entry.TargetLocation = target;

            if (entry.Appear <= HiddenAppear)
            {
                // Gone (or never shown): appears on its barcode, a code back after it was gone settling from larger
                entry.CurrentLocation = target;
                entry.GlideFrom = target;
                entry.GlideDuration = 0;
                entry.AppearPop = true;
                return;
            }

            var duration = TransitionDuration(arConfig.LocationTransitionSpeed);
            if (duration <= 0)
            {
                entry.CurrentLocation = target;
                entry.GlideDuration = 0;
                return;
            }

            if (arConfig.GlideMaxJump > 0 && JumpInCodeSizes(drawn, target) > arConfig.GlideMaxJump)
            {
                // Too far to glide: appears again in place (fades in, without settling from larger)
                entry.CurrentLocation = target;
                entry.GlideFrom = target;
                entry.GlideDuration = 0;
                entry.Appear = 0;
                entry.AppearPop = false;
                return;
            }

            entry.GlideFrom = drawn;
            entry.GlideStart = t;
            entry.GlideDuration = duration;
        }

        private static void AdvanceEntry(ARCacheEntry entry, double t, DateTime now, BarkoderARConfig arConfig)
        {
            // Glide
            if (entry.GlideDuration > 0)
            {
                var u = (t - entry.GlideStart) / entry.GlideDuration;
                if (u >= 1)
                {
                    entry.CurrentLocation = entry.TargetLocation;
                    entry.GlideDuration = 0;
                }
                else
                {
                    var e = TransitionEase(u, arConfig.LocationTransitionAcceleration, arConfig.LocationTransitionDeceleration);
                    entry.CurrentLocation = Lerp(entry.GlideFrom, entry.TargetLocation, (float)e);
                }
            }

            // Appearance and fade (Android: trackAppear)
            UpdateVisibility(entry, now, arConfig);
            double target = entry.IsVisible ? 1 : 0;
            var dt = entry.AppearTime is double last ? Math.Max(0, t - last) : 0;
            entry.AppearTime = t;
            entry.Appear = target > entry.Appear
                ? Math.Min(target, entry.Appear + dt / AppearDuration(arConfig))
                : Math.Max(target, entry.Appear - dt / FadeOutMin);

            var p = entry.Appear;
            var eased = p * p * (3 - 2 * p);
            // A new code's box fades in over the whole appearance, quickly at first and slowing down, while it settles
            // from larger onto the code
            entry.Alpha = (float)(target >= 1 && entry.AppearPop ? 1 - (1 - p) * (1 - p) : eased);
            entry.Zoom = eased < 1 && target >= 1 && entry.AppearPop
                ? (float)(1 + AppearScale(arConfig) * (1 - AppearSettled(p, arConfig.AppearCurve)))
                : 1f;
            if (p >= 1)
                entry.AppearPop = false;
        }

        /// <summary>
        /// Glide duration (s) from LocationTransitionSpeed (0.1 ... 1): 0.5 s at 0.1, 0.3 s at 0.3, 0.15 s at 0.5,
        /// 0.025 s at 0.8, none at 1.0 (as Android).
        /// </summary>
        internal static double TransitionDuration(float speed)
        {
            double x = (1 - (double)Math.Clamp(speed, 0.1f, 1f)) / 0.9;
            return x < 0.001 ? 0 : GlideMaxDuration * x * x;
        }

        /// <summary>
        /// Share of a glide done at the time share u (0...1): the CSS curve cubic-bezier(acceleration, 0,
        /// 1 - deceleration, 1). Acceleration 0 starts at full speed, deceleration 0 stops abruptly; 0 and 0 is linear.
        /// </summary>
        internal static double TransitionEase(double u, float acceleration, float deceleration)
        {
            if (u <= 0) return 0;
            if (u >= 1) return 1;
            double x1 = Math.Clamp(acceleration, 0f, 1f), x2 = 1 - (double)Math.Clamp(deceleration, 0f, 1f);
            // x(t) rises from 0 to 1: the t with x(t) = u by Newton, else bisection
            double s = u;
            for (int i = 0; i < 8; i++)
            {
                double e = BezierX(s, x1, x2) - u;
                if (Math.Abs(e) < 1e-7) break;
                double d = BezierDX(s, x1, x2);
                if (Math.Abs(d) < 1e-6) break;
                s = Math.Clamp(s - e / d, 0, 1);
            }
            if (Math.Abs(BezierX(s, x1, x2) - u) > 1e-5)
            {
                double lo = 0.0, hi = 1.0;
                for (int i = 0; i < 40; i++)
                {
                    s = (lo + hi) / 2;
                    if (BezierX(s, x1, x2) < u) lo = s;
                    else hi = s;
                }
            }
            double m = 1 - s;
            return 3 * m * s * s + s * s * s;
        }

        private static double BezierX(double s, double x1, double x2)
        {
            double m = 1 - s;
            return 3 * m * m * s * x1 + 3 * m * s * s * x2 + s * s * s;
        }

        private static double BezierDX(double s, double x1, double x2)
        {
            double m = 1 - s;
            return 3 * m * m * x1 + 6 * m * s * (x2 - x1) + 3 * s * s * (1 - x2);
        }

        private static double AppearDuration(BarkoderARConfig arConfig)
            => arConfig.AppearDurationMs > 0 ? arConfig.AppearDurationMs / 1000.0 : DefaultAppearDuration;

        private static double AppearScale(BarkoderARConfig arConfig)
            => arConfig.AppearStartPercent > 0 ? arConfig.AppearStartPercent / 100.0 - 1 : DefaultAppearScale;

        /// <summary>
        /// How far a new code's box has settled at p (0..1) of its appearance: 0 smoothstep, 1 linear,
        /// 2 ease-out quadratic, 3 ease-out cubic, 4 ease-out quintic.
        /// </summary>
        internal static double AppearSettled(double p, int curve)
        {
            p = Math.Clamp(p, 0, 1);
            double q = 1 - p;
            return curve switch
            {
                1 => p,
                2 => 1 - q * q,
                3 => 1 - q * q * q,
                4 => 1 - q * q * q * q * q,
                _ => p * p * (3 - 2 * p)
            };
        }

        /// <summary>
        /// How far the box's centre moves, in sizes of the barcode.
        /// </summary>
        private static double JumpInCodeSizes(AROverlayRect from, AROverlayRect to)
        {
            double dx = (to.Left + to.Right) / 2.0 - (from.Left + from.Right) / 2.0;
            double dy = (to.Top + to.Bottom) / 2.0 - (from.Top + from.Bottom) / 2.0;
            double size = Math.Max(1.0, Math.Max(to.Right - to.Left, to.Bottom - to.Top));
            return Math.Sqrt(dx * dx + dy * dy) / size;
        }

        /// <summary>
        /// Toggle selection state for a barcode by key.
        /// Returns: (found, nowSelected) — whether the entry was found and its new selection state.
        /// </summary>
        public (bool Found, bool NowSelected) ToggleSelection(string key, BarkoderARConfig arConfig)
        {
            lock (_lock)
            {
                if (!_cache.TryGetValue(key, out var entry))
                    return (false, false);

                if (entry.IsSelected)
                {
                    // Deselect
                    entry.IsSelected = false;
                    entry.SelectedAt = null;
                    entry.WasThumbnailSent = false;
                    return (true, false);
                }
                else
                {
                    // Check result limit before selecting
                    if (!CanSelectMore(arConfig))
                        return (true, false); // At cap, can't select

                    // Select
                    entry.IsSelected = true;
                    entry.SelectedAt = DateTime.UtcNow;
                    entry.AutoSelectDecided = true;
                    return (true, true);
                }
            }
        }

        /// <summary>
        /// Find which visible cached barcode (if any) contains the given point.
        /// Returns the cache key, or null.
        /// </summary>
        public string? HitTest(float x, float y)
        {
            lock (_lock)
            {
                foreach (var entry in _cache.Values)
                {
                    if (entry.Alpha <= 0.01f) continue;
                    var r = entry.CurrentLocation;
                    if (x >= r.Left && x <= r.Right && y >= r.Top && y <= r.Bottom)
                        return entry.Key;
                }
                return null;
            }
        }

        /// <summary>
        /// Get a snapshot of all present cache entries (shown, or found and about to appear).
        /// </summary>
        public ARCacheEntry[] GetSnapshot()
        {
            lock (_lock)
            {
                return _cache.Values.Where(IsPresent).ToArray();
            }
        }

        /// <summary>
        /// Get a snapshot of present entries, optionally limited to matched results.
        /// </summary>
        public ARCacheEntry[] GetSnapshot(bool displayOnlyMatchedResults)
        {
            if (!displayOnlyMatchedResults)
                return GetSnapshot();

            lock (_lock)
            {
                return _cache.Values
                    .Where(e => IsPresent(e) && e.Result?.IsMatched == true)
                    .ToArray();
            }
        }

        private static bool IsPresent(ARCacheEntry e) => e.Alpha > 0 || e.IsVisible;
        /// <summary>
        /// Get all selected results, sorted by selection time.
        /// </summary>
        public BarcodeResult[] GetSelectedResults()
        {
            lock (_lock)
            {
                return _cache.Values
                    .Where(e => e.IsSelected && e.Result != null)
                    .OrderBy(e => e.SelectedAt)
                    .Select(e => e.Result!)
                    .ToArray();
            }
        }

        /// <summary>
        /// Number of currently selected entries.
        /// </summary>
        public int SelectedCount
        {
            get { lock (_lock) return _cache.Values.Count(e => e.IsSelected); }
        }

        /// <summary>
        /// Clear the entire cache (session reset).
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _cache.Clear();
            }
        }

        /// <summary>
        /// Number of cached entries.
        /// </summary>
        public int Count
        {
            get { lock (_lock) return _cache.Count; }
        }

        private static AROverlayRect ComputeOverlayRect(BarcodeLocation loc, BarkoderARLocationType type)
        {
            // Always compute proper bounding box from all 4 corners
            float minX = Math.Min(Math.Min(loc.TopLeft.X, loc.TopRight.X), Math.Min(loc.BottomLeft.X, loc.BottomRight.X));
            float maxX = Math.Max(Math.Max(loc.TopLeft.X, loc.TopRight.X), Math.Max(loc.BottomLeft.X, loc.BottomRight.X));
            float minY = Math.Min(Math.Min(loc.TopLeft.Y, loc.TopRight.Y), Math.Min(loc.BottomLeft.Y, loc.BottomRight.Y));
            float maxY = Math.Max(Math.Max(loc.TopLeft.Y, loc.TopRight.Y), Math.Max(loc.BottomLeft.Y, loc.BottomRight.Y));

            // Always store the polygon points so header can follow the top edge
            return new AROverlayRect(minX, minY, maxX, maxY,
                loc.TopLeft, loc.TopRight, loc.BottomRight, loc.BottomLeft);
        }

        private static AROverlayRect Lerp(AROverlayRect current, AROverlayRect target, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            float left = current.Left + (target.Left - current.Left) * t;
            float top = current.Top + (target.Top - current.Top) * t;
            float right = current.Right + (target.Right - current.Right) * t;
            float bottom = current.Bottom + (target.Bottom - current.Bottom) * t;

            if (target.HasPolygon && current.HasPolygon)
            {
                return new AROverlayRect(left, top, right, bottom,
                    LerpPoint(current.P0!, target.P0!, t),
                    LerpPoint(current.P1!, target.P1!, t),
                    LerpPoint(current.P2!, target.P2!, t),
                    LerpPoint(current.P3!, target.P3!, t));
            }

            return new AROverlayRect(left, top, right, bottom);
        }

        private static Models.PointF LerpPoint(Models.PointF a, Models.PointF b, float t)
        {
            return new Models.PointF(
                a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t);
        }
    }

    /// <summary>
    /// Overlay rectangle for an AR barcode entry.
    /// For BoundingBox mode, Left/Top/Right/Bottom define the rect.
    /// For Tight mode, P0-P3 contain the polygon points.
    /// </summary>
    internal class AROverlayRect
    {
        public float Left { get; set; }
        public float Top { get; set; }
        public float Right { get; set; }
        public float Bottom { get; set; }

        // Polygon points (for Tight mode)
        public Models.PointF? P0 { get; set; }
        public Models.PointF? P1 { get; set; }
        public Models.PointF? P2 { get; set; }
        public Models.PointF? P3 { get; set; }

        public bool HasPolygon => P0 != null;

        public AROverlayRect(float left, float top, float right, float bottom)
        {
            Left = left; Top = top; Right = right; Bottom = bottom;
        }

        public AROverlayRect(float left, float top, float right, float bottom,
            Models.PointF p0, Models.PointF p1, Models.PointF p2, Models.PointF p3)
            : this(left, top, right, bottom)
        {
            P0 = p0; P1 = p1; P2 = p2; P3 = p3;
        }
    }

    /// <summary>
    /// A cached AR barcode entry with position, selection state, and fade animation.
    /// </summary>
    internal class ARCacheEntry
    {
        /// <summary>Where the current glide started (frame pixels).</summary>
        public AROverlayRect GlideFrom { get; set; } = new(0, 0, 0, 0);
        /// <summary>When the current glide started (s, monotonic).</summary>
        public double GlideStart { get; set; }
        /// <summary>The current glide's duration (s); 0: not gliding.</summary>
        public double GlideDuration { get; set; }
        /// <summary>The box's appearance, 0 hidden ... 1 fully shown.</summary>
        public double Appear { get; set; }
        /// <summary>When the appearance was last advanced (s, monotonic).</summary>
        public double? AppearTime { get; set; }
        /// <summary>Whether the box settles from larger onto its barcode while it appears.</summary>
        public bool AppearPop { get; set; }
        /// <summary>The box's scale about its centre while it settles (1: its size).</summary>
        public float Zoom { get; set; } = 1f;
        /// <summary>Whether the mode's auto-selection has been applied (done once the barcode is confirmed).</summary>
        public bool AutoSelectDecided { get; set; }
        public string Key { get; set; } = "";
        public BarcodeResult? Result { get; set; }
        public string TextualData { get; set; } = "";
        public string BarcodeTypeName { get; set; } = "";
        public AROverlayRect CurrentLocation { get; set; } = new(0, 0, 0, 0);
        public AROverlayRect TargetLocation { get; set; } = new(0, 0, 0, 0);
        public DateTime LastDetectedTime { get; set; }
        public DateTime? SelectedAt { get; set; }
        public bool IsSelected { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool WasThumbnailSent { get; set; }
        public float Alpha { get; set; } = 1.0f;
        public bool IsFadingOut { get; set; }
    }
}
