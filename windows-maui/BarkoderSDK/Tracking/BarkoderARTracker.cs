using Barkoder.Windows.Config;
using Barkoder.Windows.Models;
using System.Diagnostics;
using System.Text;

namespace Barkoder.Windows.Tracking
{
    /// <summary>
    /// The AR instance tracker (bktrack) for the Windows SDK, as Android's BarkoderARTracker: camera frames in, decoder
    /// detections in, tracked instances out.
    /// <para>
    /// Windows draws the AR boxes into the preview frame on the camera thread, so each frame is pushed and stepped
    /// there, right before it is drawn (PushAndStep): the snapshot the overlay reads is the frame on the screen, no
    /// prediction needed. Decodes run on other threads and give their detections for the frame they decoded
    /// (bkt_add_detections places them with the camera motion since). bktrack is thread safe; frames, flush,
    /// discontinuity and reset are serialized here (Android: its tracking thread), and Dispose waits for every call.
    /// </para>
    /// </summary>
    internal sealed unsafe class BarkoderARTracker : IDisposable
    {
        /// <summary>One live instance of a snapshot (corners and correction: frame pixels, x0 y0 ... x3 y3).</summary>
        internal sealed class Instance
        {
            public uint Id;
            public int State;           // 0 tracked, 1 lost, 2 out of view
            public int MsInState;
            public bool Confirmed;
            public double[] Corners = Array.Empty<double>();
            /// <summary>
            /// Running sum of how far the box was placed again (decodes, merged duplicates), per corner: its change
            /// between two snapshots is the part of the move that corrected the box rather than followed the scene.
            /// </summary>
            public double[] Correction = Array.Empty<double>();
        }

        internal readonly struct Assignment
        {
            /// <summary>0 when the detection was not tracked (stale or no capacity).</summary>
            public readonly uint Id;
            public readonly bool IsNew;
            public readonly bool ConfirmedNow;

            public Assignment(uint id, bool isNew, bool confirmedNow)
            {
                Id = id;
                IsNew = isNew;
                ConfirmedNow = confirmedNow;
            }
        }

        internal sealed class Snapshot
        {
            public List<Instance> Instances = new();
            public long TimestampNs;
        }

        internal sealed class SceneMotion
        {
            public int Source;          // BkTrackNative.SCENE_*
            public int Inliers;
            public double[] FrameH = new double[9];   // previous frame to the newest, row major
            public double[] TotalH = new double[9];   // summed since the last reset
            public double[] Grid = new double[18];    // 3 x 3 grid points carried by it
        }

        public const int STATE_TRACKED = BkTrackNative.STATE_TRACKED;
        public const int STATE_LOST = BkTrackNative.STATE_LOST;
        public const int STATE_OUT_OF_VIEW = BkTrackNative.STATE_OUT_OF_VIEW;

        /// <summary>Whether bktrack.dll loaded and matches this binding.</summary>
        public static bool IsAvailable => BkTrackNative.IsAvailable;

        /// <summary>The tracker's version (BKT_VERSION), 0 without the library.</summary>
        public static int Version => BkTrackNative.Version;

        private IntPtr _tracker;
        private readonly ReaderWriterLockSlim _lifecycle = new(LockRecursionPolicy.SupportsRecursion);
        private readonly object _stepLock = new();
        private BktInstance[] _snap;
        private int[] _appliedSettings;
        private long _lastPushedTs;

        // Push + step time of each frame (ms) and when (s): FrameTiming reads the last second
        private readonly object _timingLock = new();
        private readonly Queue<(double At, double Ms)> _frameTimes = new();
        private static readonly double TicksToSeconds = 1.0 / Stopwatch.Frequency;

        /// <summary>LOST boxes fade out over this long once held (ms).</summary>
        public int LostFadeMs { get; }

        /// <summary>The newest frame pushed (its timestamp, ns), 0 before the first.</summary>
        public long LastPushedTimestampNs => Interlocked.Read(ref _lastPushedTs);

        private BarkoderARTracker(IntPtr tracker, BktParams p)
        {
            _tracker = tracker;
            LostFadeMs = p.LostFadeMs;
            _appliedSettings = Settings(p);
            _snap = new BktInstance[Math.Max(1, p.MaxInstances)];
        }

        /// <returns>A tracker with the AR settings of config applied, or null (no library, bkt_create failed).</returns>
        public static BarkoderARTracker? Create(BarkoderConfig config)
        {
            if (!IsAvailable) return null;
            try
            {
                BkTrackNative.bkt_default_params(out var p);
                Apply(config, ref p);
                var t = BkTrackNative.bkt_create(ref p);
                if (t == IntPtr.Zero)
                {
                    Debug.WriteLine("[Barkoder] bkt_create failed");
                    return null;
                }
                return new BarkoderARTracker(t, p);
            }
            catch (Exception e)
            {
                Debug.WriteLine($"[Barkoder] AR tracker not created: {e.Message}");
                return null;
            }
        }

        /// <summary>A monotonic frame timestamp (ns) for a frame arriving now.</summary>
        public static long NowNs()
        {
            long ticks = Stopwatch.GetTimestamp();
            return (long)(ticks * (1e9 / Stopwatch.Frequency));
        }

        // ------------------------------------------------------------------------------------------------------
        // Settings
        // ------------------------------------------------------------------------------------------------------

        /// <summary>AR settings that map onto tracker parameters: expiry, result confirmation, reveal speed.</summary>
        public void Update(BarkoderConfig config)
        {
            BkTrackNative.bkt_default_params(out var p);
            Apply(config, ref p);
            var settings = Settings(p);
            if (settings.AsSpan().SequenceEqual(_appliedSettings)) return;
            int status = WithTracker(t => BkTrackNative.bkt_set_params(t, ref p), BkTrackNative.ERR_ARG);
            if (status == BkTrackNative.OK) _appliedSettings = settings;
        }

        private static int[] Settings(BktParams p) => new[]
        {
            p.ExpiryMs, p.ConfirmCount, p.ConfirmMinDurationMs, p.ConfirmTimeoutMs, p.ConfirmResetOnNewMs,
            BitConverter.SingleToInt32Bits(p.RevealMaxSpeedRatio)
        };

        private static void Apply(BarkoderConfig config, ref BktParams p)
        {
            p.ExpiryMs = Math.Max(0, config.ARConfig.ResultDisappearanceDelayMs);
            p.ConfirmCount = Math.Max(1, config.ResultConfirmationCount);
            p.ConfirmMinDurationMs = Math.Max(0, config.ResultConfirmationMinDurationMs);
            p.ConfirmTimeoutMs = Math.Max(0, config.ResultConfirmationTimeoutMs);
            p.ConfirmResetOnNewMs = Math.Max(0, config.ResultConfirmationResetOnNewBarcodeMs);
            p.RevealMaxSpeedRatio = Math.Max(0f, config.ARConfig.RevealMaxSpeedPercent / 100f);
        }

        // ------------------------------------------------------------------------------------------------------
        // Frames (camera thread)
        // ------------------------------------------------------------------------------------------------------

        /// <summary>
        /// Tracks a BGRA camera frame now (its green byte, as iOS): pushed and stepped, so the next snapshot is this
        /// frame. A frame not newer than the last one is ignored.
        /// </summary>
        public bool PushAndStep(byte[] bgra, int width, int height, long timestampNs)
        {
            if (bgra == null || width <= 0 || height <= 0 || bgra.Length < width * height * 4) return false;
            long t0 = Stopwatch.GetTimestamp();
            int status;
            lock (_stepLock)
            {
                status = WithTracker(t =>
                {
                    int st;
                    fixed (byte* p = bgra)
                    {
                        var frame = new BktFrame
                        {
                            Luma = (IntPtr)(p + 1),
                            Width = width,
                            Height = height,
                            RowStride = width * 4,
                            PixelStride = 4,
                            ImageWidth = width,
                            ImageHeight = height,
                            TimestampNs = timestampNs,
                            MotionPrior = IntPtr.Zero,
                            Rotation = 0
                        };
                        st = BkTrackNative.bkt_push_frame(t, ref frame);
                    }
                    if (st != BkTrackNative.OK) return st;
                    return BkTrackNative.bkt_step(t);
                }, BkTrackNative.ERR_ARG);
                if (status == BkTrackNative.OK) Interlocked.Exchange(ref _lastPushedTs, timestampNs);
            }
            if (status != BkTrackNative.OK) return false;
            long t1 = Stopwatch.GetTimestamp();
            lock (_timingLock)
            {
                _frameTimes.Enqueue((t1 * TicksToSeconds, (t1 - t0) * TicksToSeconds * 1000));
                while (_frameTimes.Count > 120) _frameTimes.Dequeue();
            }
            return true;
        }

        /// <summary>Tracking time per frame (push + step) over the last second: average and maximum ms, frames.</summary>
        public (double AverageMs, double MaxMs, int Frames) FrameTiming()
        {
            double now = Stopwatch.GetTimestamp() * TicksToSeconds, sum = 0, max = 0;
            int n = 0;
            lock (_timingLock)
            {
                foreach (var (at, ms) in _frameTimes)
                {
                    if (now - at > 1.0) continue;
                    sum += ms;
                    max = Math.Max(max, ms);
                    n++;
                }
            }
            return n == 0 ? (0, 0, 0) : (sum / n, max, n);
        }

        /// <summary>Tracks every pushed frame now (freeze: the frozen frame must be processed before Corners).</summary>
        public void Flush()
        {
            lock (_stepLock)
                WithTracker(t => BkTrackNative.bkt_step(t), BkTrackNative.ERR_ARG);
        }

        // ------------------------------------------------------------------------------------------------------
        // Detections, snapshot, expiry
        // ------------------------------------------------------------------------------------------------------

        /// <summary>Detections of one decoded frame; the answer is per result, in order.</summary>
        public Assignment[] AddDetections(IReadOnlyList<BarcodeResult> results, long frameTimestampNs)
        {
            int n = results.Count;
            if (n == 0) return Array.Empty<Assignment>();
            // The texts, UTF-8, one after the other (the tracker copies them)
            var texts = new byte[n][];
            int total = 0;
            for (int i = 0; i < n; i++)
            {
                texts[i] = Encoding.UTF8.GetBytes(results[i].TextualData ?? "");
                total += texts[i].Length;
            }
            var all = new byte[Math.Max(1, total)];
            var dets = new BktDetection[n];
            var outs = new BktAssignment[n];
            int offset = 0;
            var offsets = new int[n];
            for (int i = 0; i < n; i++)
            {
                Buffer.BlockCopy(texts[i], 0, all, offset, texts[i].Length);
                offsets[i] = offset;
                offset += texts[i].Length;
            }
            fixed (byte* textBase = all)
            fixed (BktDetection* d = dets)
            fixed (BktAssignment* o = outs)
            {
                for (int i = 0; i < n; i++)
                {
                    var r = results[i];
                    d[i].Text = (IntPtr)(textBase + offsets[i]);
                    d[i].TextLen = texts[i].Length;
                    d[i].Type = TypeId(r);
                    d[i].Flags = !Is2D(r.BarcodeTypeName) ? BkTrackNative.DET_IS_1D : 0;
                    var loc = r.Location;
                    if (loc != null)
                    {
                        // The decoder's corner order: top left, top right, bottom right, bottom left
                        d[i].Corners[0] = loc.TopLeft.X;
                        d[i].Corners[1] = loc.TopLeft.Y;
                        d[i].Corners[2] = loc.TopRight.X;
                        d[i].Corners[3] = loc.TopRight.Y;
                        d[i].Corners[4] = loc.BottomRight.X;
                        d[i].Corners[5] = loc.BottomRight.Y;
                        d[i].Corners[6] = loc.BottomLeft.X;
                        d[i].Corners[7] = loc.BottomLeft.Y;
                    }
                }
                var dp = d;
                var op = o;
                WithTracker(t => BkTrackNative.bkt_add_detections(t, frameTimestampNs, BkTrackNative.SOURCE_DECODER,
                    dp, n, op), BkTrackNative.ERR_ARG);
            }
            var answer = new Assignment[n];
            for (int i = 0; i < n; i++)
            {
                int ev = outs[i].Events;
                answer[i] = new Assignment(outs[i].InstanceId, (ev & BkTrackNative.EV_NEW) != 0,
                    (ev & BkTrackNative.EV_CONFIRMED) != 0);
            }
            return answer;
        }

        /// <summary>Newest snapshot of all live instances.</summary>
        public Snapshot GetSnapshot()
        {
            var snapshot = new Snapshot();
            lock (_snap)
            {
                long ts = 0;
                int count;
                fixed (BktInstance* s = _snap)
                {
                    var sp = s;
                    int cap = _snap.Length;
                    count = WithTracker(t => BkTrackNative.bkt_copy_snapshot(t, sp, cap, out ts), 0);
                }
                snapshot.TimestampNs = ts;
                for (int i = 0; i < count; i++)
                {
                    var inst = _snap[i];
                    var corners = new double[8];
                    var correction = new double[8];
                    for (int k = 0; k < 8; k++)
                    {
                        corners[k] = inst.Corners[k];
                        correction[k] = inst.Correction[k];
                    }
                    snapshot.Instances.Add(new Instance
                    {
                        Id = inst.Id,
                        State = inst.State,
                        MsInState = inst.MsInState,
                        Confirmed = inst.Confirmed != 0,
                        Corners = corners,
                        Correction = correction
                    });
                }
            }
            return snapshot;
        }

        /// <summary>Instance ids that expired since the last call.</summary>
        public uint[] TakeExpired()
        {
            var ids = new uint[64];
            var all = new List<uint>();
            while (true)
            {
                int n;
                fixed (uint* p = ids)
                {
                    var pp = p;
                    n = WithTracker(t => BkTrackNative.bkt_take_expired(t, pp, 64), 0);
                }
                if (n <= 0) break;
                for (int i = 0; i < n; i++) all.Add(ids[i]);
                if (n < 64) break;
            }
            return all.ToArray();
        }

        /// <summary>Corners of an instance at a past frame (freeze, image results); null when it was not in that frame.</summary>
        public double[]? Corners(uint id, long timestampNs)
        {
            var pts = stackalloc BktPoint[4];
            var pp = pts;
            int status = WithTracker(t => BkTrackNative.bkt_corners_at(t, id, timestampNs, pp), BkTrackNative.ERR_ARG);
            if (status != BkTrackNative.OK) return null;
            var output = new double[8];
            for (int k = 0; k < 4; k++)
            {
                output[2 * k] = pts[k].X;
                output[2 * k + 1] = pts[k].Y;
            }
            return output;
        }

        /// <summary>Drops every instance and frame (stop, mode change, session reset).</summary>
        public void Reset()
        {
            lock (_stepLock)
                WithTracker(t =>
                {
                    BkTrackNative.bkt_reset(t);
                    return 0;
                }, 0);
        }

        /// <summary>
        /// The camera stopped and starts again (unfreeze, resume after pause): instances stay with their position
        /// unknown until a decode places them again.
        /// </summary>
        public void MarkDiscontinuity()
        {
            lock (_stepLock)
                WithTracker(t =>
                {
                    BkTrackNative.bkt_mark_discontinuity(t);
                    return 0;
                }, 0);
        }

        /// <summary>step_ms, push_ms, frames_dropped.</summary>
        public float[] Stats()
        {
            BktStats st = default;
            WithTracker(t =>
            {
                BkTrackNative.bkt_get_stats(t, out st);
                return 0;
            }, 0);
            return new[] { st.StepMs, st.PushMs, st.FramesDropped };
        }

        /// <summary>Scene motion check: the camera motion measured on the newest frame, its sum and the grid it carries.</summary>
        public SceneMotion? GetSceneMotion()
        {
            BktSceneMotion sm;
            _lifecycle.EnterReadLock();
            try
            {
                if (_tracker == IntPtr.Zero ||
                    BkTrackNative.bkt_get_scene_motion(_tracker, out sm, out _) != BkTrackNative.OK) return null;
            }
            finally
            {
                _lifecycle.ExitReadLock();
            }
            var m = new SceneMotion { Source = sm.Source, Inliers = sm.Inliers };
            for (int i = 0; i < 9; i++)
            {
                m.FrameH[i] = sm.FrameH[i];
                m.TotalH[i] = sm.TotalH[i];
            }
            for (int i = 0; i < 18; i++) m.Grid[i] = sm.Grid[i];
            return m;
        }

        /// <summary>
        /// The part of the image the decode of a frame read (its region of interest, frame pixels; all 0: the whole
        /// image), right before its detections: the steady check counts a decode that did not read a box only against
        /// boxes inside it.
        /// </summary>
        public void SetDecodeRegion(float x0, float y0, float x1, float y1)
        {
            WithTracker(t =>
            {
                BkTrackNative.bkt_set_decode_region(t, x0, y0, x1, y1);
                return 0;
            }, 0);
        }

        /// <summary>
        /// The decoder's region of interest (percent of its frame: left, top, width, height) in pixels of a frame of
        /// that size: x0, y0, x1, y1; all 0 when the size is not known (the tracker takes the whole image).
        /// </summary>
        public static float[] DecodeRegion((float Left, float Top, float Width, float Height) roi, int imageWidth, int imageHeight)
        {
            if (imageWidth <= 0 || imageHeight <= 0) return new float[4];
            return new[]
            {
                roi.Left / 100f * imageWidth, roi.Top / 100f * imageHeight,
                (roi.Left + roi.Width) / 100f * imageWidth, (roi.Top + roi.Height) / 100f * imageHeight
            };
        }

        /// <summary>
        /// Regions the decoder may skip on the frame frameTimestampNs (about to be decoded): codes the tracker holds
        /// steadily, 8 floats each (frame pixels).
        /// </summary>
        public float[][] SkipRegions(long frameTimestampNs, int refreshMs, bool grown, float maxSpeed, bool lookMoving)
        {
            var buf = new BktPoint[64 * 4];
            int n;
            fixed (BktPoint* p = buf)
            {
                var pp = p;
                n = WithTracker(t => BkTrackNative.bkt_skip_regions(t, frameTimestampNs, refreshMs, grown ? 1 : 0,
                    maxSpeed, lookMoving ? 1 : 0, pp, 64), 0);
            }
            var output = new float[Math.Max(0, n)][];
            for (int i = 0; i < output.Length; i++)
            {
                var q = new float[8];
                for (int k = 0; k < 4; k++)
                {
                    q[2 * k] = buf[4 * i + k].X;
                    q[2 * k + 1] = buf[4 * i + k].Y;
                }
                output[i] = q;
            }
            return output;
        }

        // ------------------------------------------------------------------------------------------------------
        // Types
        // ------------------------------------------------------------------------------------------------------

        private static readonly string[] TwoDNames =
        {
            "Aztec", "Aztec Compact", "QR", "QR Micro", "PDF 417", "PDF 417 Micro", "Datamatrix", "Data Matrix",
            "Dotcode", "MaxiCode", "rMQR", "Han Xin"
        };

        /// <summary>2D types, as in the overlay's list for header placement (minus OCR text, never tracked).</summary>
        public static bool Is2D(string? typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            foreach (var t in TwoDNames)
                if (typeName.Contains(t, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Not AR-bound: OCR text has no barcode to follow and its text changes between frames.</summary>
        public static bool IsUntracked(string? typeName) => typeName == "OCR Text";

        /// <summary>The decoder's barcode type id (identity of an instance: its text and type).</summary>
        public static int TypeId(BarcodeResult r)
        {
            int v = (int)r.BarcodeType;
            if (v >= 0) return v;
            return string.IsNullOrEmpty(r.BarcodeTypeName) ? -1 : StringComparer.Ordinal.GetHashCode(r.BarcodeTypeName);
        }

        /// <summary>The result has a location with four corners.</summary>
        public static bool HasFourPoints(BarcodeResult r) => r.Location != null && r.Location.TopLeft != null &&
            r.Location.TopRight != null && r.Location.BottomRight != null && r.Location.BottomLeft != null;

        // ------------------------------------------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------------------------------------------

        private T WithTracker<T>(Func<IntPtr, T> body, T fallback)
        {
            _lifecycle.EnterReadLock();
            try
            {
                var t = _tracker;
                return t != IntPtr.Zero ? body(t) : fallback;
            }
            finally
            {
                _lifecycle.ExitReadLock();
            }
        }

        public bool IsReleased => _tracker == IntPtr.Zero;

        public void Dispose()
        {
            _lifecycle.EnterWriteLock();
            try
            {
                if (_tracker != IntPtr.Zero)
                {
                    BkTrackNative.bkt_destroy(_tracker);
                    _tracker = IntPtr.Zero;
                }
            }
            finally
            {
                _lifecycle.ExitWriteLock();
            }
        }
    }
}
