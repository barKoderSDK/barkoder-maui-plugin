using System.Runtime.InteropServices;

namespace Barkoder.Windows.Tracking
{
    // P/Invoke over bktrack.dll (windows-maui/bktrack, include/bktrack.h; built by windows-maui/bktrack-windows): the AR
    // instance tracker iOS and Android use. Every struct here has the layout of its C struct (x64 and arm64: natural
    // alignment, 8-byte pointers).

    [StructLayout(LayoutKind.Sequential)]
    internal struct BktPoint
    {
        public float X, Y;
    }

    /// <summary>bkt_params: every tunable, defaults from bkt_default_params.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BktParams
    {
        public int StructSize;
        public int MaxInstances;
        public int TrackLongSide, PyramidLevels, PyramidRing;
        public int FeaturesPerInstance, GlobalFeatures, ReseedBelow, MinLocalInliers;
        public float FeatureMarginRatio, MinFeatureDistPx, FbMaxErrorPx, MaxResidual, RansacThresholdPx;
        public float GateRatio, OutOfViewMarginPx;
        public int ExpiryMs, LostFadeMs, MaxFlowOnlyMs, HistoryMs;
        public int ConfirmCount, ConfirmMinDurationMs, ConfirmTimeoutMs;
        public float MaxSpeedRatio;
        public float SceneChangeRatio;
        public int CarryModel;
        public float FocalRatio;
        public float RevealMaxSpeedRatio;
        public int ConfirmResetOnNewMs;
    }

    /// <summary>bkt_frame: one camera frame, only its luma plane is read (here: the green byte of BGRA, as on iOS).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BktFrame
    {
        public IntPtr Luma;
        public int Width, Height, RowStride, PixelStride;
        public int ImageWidth, ImageHeight;
        public long TimestampNs;
        public IntPtr MotionPrior;
        public int Rotation;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct BktDetection
    {
        public IntPtr Text;
        public int TextLen;
        public int Type;
        public int Flags;
        public fixed float Corners[8];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BktAssignment
    {
        public uint InstanceId;
        public int Events;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct BktInstance
    {
        public uint Id;
        public int Type;
        public int State;
        public int MsInState;
        public int Confirmed;
        public fixed float Corners[8];
        public fixed float Correction[8];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct BktSceneMotion
    {
        public int Source;
        public int Inliers;
        public fixed float FrameH[9];
        public fixed float TotalH[9];
        public fixed float Grid[18];
        public fixed int GridRestarts[9];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct BktStats
    {
        public float StepMs, PushMs;
        public int FramesDropped, GlobalInliers, InstancesTracked, InstancesLost;
        public fixed int ModelCounts[4];
    }

    internal static unsafe class BkTrackNative
    {
        private const string Lib = "bktrack";

        static BkTrackNative()
        {
            // bktrack.dll is next to the app (a package's native asset, flattened), else in runtimes\win-<arch>\native
            // (the SDK's own builds copy it there, as the decoder's package lays out its DLLs)
            try
            {
                NativeLibrary.SetDllImportResolver(typeof(BkTrackNative).Assembly, (name, assembly, path) =>
                {
                    if (name != Lib) return IntPtr.Zero;
                    if (NativeLibrary.TryLoad(name, assembly, path, out var handle)) return handle;
                    string arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
                    foreach (var dir in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(assembly.Location) ?? "" })
                    {
                        if (string.IsNullOrEmpty(dir)) continue;
                        var candidate = Path.Combine(dir, "runtimes", "win-" + arch, "native", Lib + ".dll");
                        if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out handle)) return handle;
                    }
                    return IntPtr.Zero;
                });
            }
            catch (InvalidOperationException)
            {
                // A resolver for this assembly is set already
            }
        }

        public const int OK = 0, ERR_ARG = 1, ERR_ORDER = 2, ERR_CAPACITY = 3;
        public const int STATE_TRACKED = 0, STATE_LOST = 1, STATE_OUT_OF_VIEW = 2;
        public const int SOURCE_DECODER = 0;
        public const int DET_IS_1D = 1, DET_VOLATILE_TEXT = 2;
        public const int EV_NEW = 1, EV_MATCHED = 2, EV_CONFIRMED = 4, EV_STALE = 8;
        public const int SCENE_IMAGE = 0, SCENE_GYRO = 1, SCENE_NONE = 2, SCENE_TOO_FAST = 3;

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_version();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bkt_default_params(out BktParams p);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr bkt_create(ref BktParams p);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bkt_destroy(IntPtr t);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_set_params(IntPtr t, ref BktParams p);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bkt_reset(IntPtr t);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bkt_mark_discontinuity(IntPtr t);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_push_frame(IntPtr t, ref BktFrame frame);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_step(IntPtr t);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_add_detections(IntPtr t, long frameTimestampNs, int source,
            BktDetection* detections, int count, BktAssignment* output);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_copy_snapshot(IntPtr t, BktInstance* output, int capacity, out long snapshotTsNs);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_corners_at(IntPtr t, uint id, long timestampNs, BktPoint* out4);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_skip_regions(IntPtr t, long frameTimestampNs, int refreshMs, int grown,
            float maxSpeed, int lookMoving, BktPoint* outCorners, int maxRegions);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bkt_set_decode_region(IntPtr t, float x0, float y0, float x1, float y1);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_take_expired(IntPtr t, uint* outIds, int capacity);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int bkt_get_scene_motion(IntPtr t, out BktSceneMotion output, out long snapshotTsNs);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void bkt_get_stats(IntPtr t, out BktStats output);

        private static readonly Lazy<int> LoadedVersion = new(() =>
        {
            try
            {
                int v = bkt_version();
                // The C structs must be the size this binding expects (a newer bktrack can grow bkt_params)
                bkt_default_params(out var p);
                if (p.StructSize != Marshal.SizeOf<BktParams>())
                {
                    System.Diagnostics.Debug.WriteLine(
                        $"[Barkoder] bktrack bkt_params is {p.StructSize} bytes, binding has {Marshal.SizeOf<BktParams>()}: AR tracking off");
                    return 0;
                }
                return v;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] bktrack not available, AR without tracking: {e.Message}");
                return 0;
            }
        });

        /// <summary>The tracker's version (BKT_VERSION); 0 when bktrack.dll is missing or doesn't match.</summary>
        public static int Version => LoadedVersion.Value;

        /// <summary>Whether bktrack.dll loaded (it ships with the SDK; false only on a broken install).</summary>
        public static bool IsAvailable => Version > 0;
    }
}
