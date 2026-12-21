namespace Barkoder.Windows.Tracking
{
    /// <summary>
    /// One-Euro filter (Casiez et al., 2012) for one drawn coordinate: removes sub-pixel jitter from the tracked corners
    /// without visible lag at hand speed. Time comes from frame timestamps. (Android OneEuroFilter.)
    /// </summary>
    internal sealed class OneEuroFilter
    {
        private bool _hasX;
        private double _x;
        private double _dx;
        private double _t;

        /// <summary>Measured on device sessions: 3x less trailing in motion than 0.02, same jitter at rest.</summary>
        internal const double Beta = 0.1;
        internal const double DCutoff = 1.0;

        /// <summary>minCutoff in Hz from AR LocationTransitionSpeed: higher speed, less smoothing (0.3 -> 1 Hz).</summary>
        internal static double MinCutoff(float speed)
        {
            double s = Math.Max(0, Math.Min(1, speed));
            return Math.Max(0.3, Math.Min(30, Math.Pow(2, (s - 0.3) * 6)));
        }

        private static double Alpha(double cutoff, double dt)
        {
            double tau = 1.0 / (2 * Math.PI * cutoff);
            return 1.0 / (1.0 + tau / dt);
        }

        /// <summary>Moves what it holds by d: a correction the box is placed again by is not motion.</summary>
        internal void Shift(double d)
        {
            if (_hasX) _x += d;
        }

        internal double Filter(double value, double time, double minCutoff)
        {
            if (!_hasX)
            {
                _hasX = true;
                _x = value;
                _t = time;
                return value;
            }
            double prev = _x;
            double dt = time - _t;
            if (!(dt > 0)) return prev;
            double rawDx = (value - prev) / dt;
            _dx += Alpha(DCutoff, dt) * (rawDx - _dx);
            double cutoff = minCutoff + Beta * Math.Abs(_dx);
            double filtered = prev + Alpha(cutoff, dt) * (value - prev);
            _x = filtered;
            _t = time;
            return filtered;
        }
    }
}
