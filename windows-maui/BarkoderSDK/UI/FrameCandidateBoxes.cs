using Barkoder.Windows.Models;
using PointF = Barkoder.Windows.Models.PointF;

namespace Barkoder.Windows.UI
{
    /// <summary>
    /// The gray boxes of the frame candidates (BarkoderConfig.FrameCandidatesEnabled): the codes the decoder's locator
    /// sees but nothing read, "the SDK sees a code here and keeps trying". A box is drawn once its candidate is stable
    /// (state 1) or boosted (state 2), nothing while it is only seen (state 0). A candidate no frame lists any more fades
    /// out over FadeMs, so a missed frame does not blink; where a frame read a code its box goes at once (the read's
    /// location is drawn instead). Corners in frame pixels, as a result's location. A port of Android's CandidateOverlay.
    /// </summary>
    internal sealed class FrameCandidateBoxes
    {
        /// <summary>A candidate no frame lists any more fades out over this long (ms).</summary>
        internal const long FadeMs = 500;
        internal const int StateStable = 1;
        internal const int StateBoosted = 2;

        private sealed class Box
        {
            public PointF[] Points = Array.Empty<PointF>();
            public long LastSeenMs;
        }

        // By candidate id: the id stays while the decoder sees the code, a new one after it was lost
        private readonly Dictionary<int, Box> _boxes = new();
        private readonly object _lock = new();

        /// <summary>Whether boxes are drawn (an update can change something).</summary>
        public bool HasBoxes
        {
            get { lock (_lock) return _boxes.Count > 0; }
        }

        /// <summary>
        /// One decoded frame: its candidates and the locations of the codes it read. Candidates in a drawn state take
        /// their place, a box where a code was read goes at once, the others fade.
        /// </summary>
        public void Update(FrameCandidate[] candidates, IEnumerable<BarcodeLocation?>? reads, long nowMs)
        {
            lock (_lock)
            {
                if (reads != null && _boxes.Count > 0)
                {
                    foreach (var read in reads)
                    {
                        if (read?.TopLeft == null || read.TopRight == null || read.BottomRight == null || read.BottomLeft == null)
                            continue;
                        var quad = new[] { read.TopLeft, read.TopRight, read.BottomRight, read.BottomLeft };
                        foreach (var id in _boxes.Where(b => Contains(quad, Centre(b.Value.Points))).Select(b => b.Key).ToList())
                            _boxes.Remove(id);
                    }
                }

                foreach (var c in candidates)
                {
                    if (c == null || !IsDrawn(c.State) || c.Points == null || c.Points.Length < 4 || c.Points.Take(4).Any(p => p == null))
                        continue;
                    if (!_boxes.TryGetValue(c.Id, out var box))
                    {
                        box = new Box();
                        _boxes[c.Id] = box;
                    }
                    box.Points = c.Points.Take(4).ToArray();
                    box.LastSeenMs = nowMs;
                }
            }
        }

        /// <summary>
        /// The boxes to draw now, with their opacity; the ones faded out are dropped.
        /// </summary>
        public (PointF[] Points, float Alpha)[] Snapshot(long nowMs)
        {
            lock (_lock)
            {
                if (_boxes.Count == 0)
                    return Array.Empty<(PointF[], float)>();

                var drawn = new List<(PointF[], float)>(_boxes.Count);
                foreach (var id in _boxes.Keys.ToList())
                {
                    var box = _boxes[id];
                    var alpha = AlphaAt(nowMs - box.LastSeenMs);
                    if (alpha <= 0f)
                    {
                        _boxes.Remove(id);
                        continue;
                    }
                    drawn.Add((box.Points, alpha));
                }
                return drawn.ToArray();
            }
        }

        /// <summary>Everything goes at once (scanning paused or stopped, a frozen image).</summary>
        public void Clear()
        {
            lock (_lock)
                _boxes.Clear();
        }

        /// <summary>States drawn: stable and boosted (state 0, "seen", stays hidden).</summary>
        internal static bool IsDrawn(int state) => state == StateStable || state == StateBoosted;

        /// <summary>A box's opacity, this long after the last frame that listed it: an ease-in, so a missed frame does not show.</summary>
        internal static float AlphaAt(long sinceLastSeenMs)
        {
            if (sinceLastSeenMs <= 0) return 1f;
            if (sinceLastSeenMs >= FadeMs) return 0f;
            float t = (float)sinceLastSeenMs / FadeMs;
            return 1f - t * t;
        }

        private static PointF Centre(PointF[] q)
            => new((q[0].X + q[1].X + q[2].X + q[3].X) / 4f, (q[0].Y + q[1].Y + q[2].Y + q[3].Y) / 4f);

        /// <summary>Whether p lies inside the quadrilateral q (4 corners in order, either winding).</summary>
        internal static bool Contains(PointF[] q, PointF p)
        {
            bool inside = false;
            for (int i = 0, j = 3; i < 4; j = i++)
            {
                float xi = q[i].X, yi = q[i].Y, xj = q[j].X, yj = q[j].Y;
                if ((yi > p.Y) != (yj > p.Y) && p.X < (xj - xi) * (p.Y - yi) / (yj - yi) + xi)
                    inside = !inside;
            }
            return inside;
        }
    }
}
