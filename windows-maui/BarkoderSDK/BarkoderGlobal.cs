using Barkoder.Windows.Models;

namespace Barkoder.Windows
{
    /// <summary>
    /// Settings and ML models shared by every scanner in the app (the native library's global state).
    /// Mirrors the static methods of Barkoder / BarkoderConfig on Android.
    /// </summary>
    public static class BarkoderGlobal
    {
        private const string AutoBoostOption = "auto_boost";

        // The native library has no getter for auto boost: the value last set, as on Android
        private static volatile bool _autoBoostEnabled;

        /// <summary>
        /// Set a custom option of the native library for every scanner. Returns the native result (0: success).
        /// </summary>
        public static int SetCustomOptionGlobal(string option, int value)
            => BarkoderNET.Config.SetCustomOptionGlobal(option, value);

        /// <summary>
        /// Turn the native library's auto boost on or off for every scanner (off by default).
        /// </summary>
        public static void SetAutoBoostEnabled(bool enabled)
        {
            SetCustomOptionGlobal(AutoBoostOption, enabled ? 1 : 0);
            _autoBoostEnabled = enabled;
        }

        /// <summary>
        /// Whether auto boost is on (as last set with SetAutoBoostEnabled).
        /// </summary>
        public static bool IsAutoBoostEnabled() => _autoBoostEnabled;

        /// <summary>
        /// The languages OCR Text can read (for DecoderConfig.OcrTextLanguages).
        /// </summary>
        public static string[] GetAvailableTextLanguages()
            => BarkoderNET.Config.GetAvailableTextLanguages()?.ToArray() ?? Array.Empty<string>();

        /// <summary>
        /// Checks a scan layout (DecoderConfig.ScanLayout) without setting it: empty when this SDK can use it (an empty
        /// layout is valid: none), else what is wrong with it. As Android's Barkoder.CheckScanLayout.
        /// </summary>
        public static string CheckScanLayout(string? scanLayout) => Decoder.BarcodeDecoder.CheckScanLayout(scanLayout);

        /// <summary>
        /// Add an ML model from a file. Returns the native result; <paramref name="error"/> holds its error text.
        /// </summary>
        public static int AddMLModelFile(MLModelType type, string path, string name, out string error)
        {
            var result = BarkoderNET.Config.AddMLModelFile(ToNative(type), path, name, out var nativeError);
            error = nativeError ?? string.Empty;
            return result;
        }

        /// <summary>
        /// Add an ML model from memory. Returns the native result; <paramref name="error"/> holds its error text.
        /// </summary>
        public static int AddMLModelData(MLModelType type, byte[] data, string name, out string error)
        {
            var result = BarkoderNET.Config.AddMLModelData(ToNative(type), data, name, out var nativeError);
            error = nativeError ?? string.Empty;
            return result;
        }

        /// <summary>
        /// Add every ML model in a folder. Returns the native result; <paramref name="error"/> holds its error text.
        /// </summary>
        public static int AddMLModelFolder(MLModelType type, string path, out string error)
        {
            var result = BarkoderNET.Config.AddMLModelFolder(ToNative(type), path, out var nativeError);
            error = nativeError ?? string.Empty;
            return result;
        }

        /// <summary>
        /// How many ML models of this type the native library has.
        /// </summary>
        public static int GetMLModelCount(MLModelType type) => BarkoderNET.Config.GetMLModelCount(ToNative(type));

        /// <summary>
        /// The native library's description of the ML model at this index.
        /// </summary>
        public static string GetMLModelInfo(MLModelType type, int index)
            => BarkoderNET.Config.GetMLModelInfo(ToNative(type), index) ?? string.Empty;

        /// <summary>
        /// Use the ML model at this index. Returns the native result; <paramref name="error"/> holds its error text.
        /// </summary>
        public static int SetMLModel(MLModelType type, int index, out string error)
        {
            var result = BarkoderNET.Config.SetMLModel(ToNative(type), index, out var nativeError);
            error = nativeError ?? string.Empty;
            return result;
        }

        /// <summary>
        /// Use the ML model of this name. Returns the native result; <paramref name="error"/> holds its error text.
        /// </summary>
        public static int SetMLModelByName(MLModelType type, string name, out string error)
        {
            var result = BarkoderNET.Config.SetMLModelByName(ToNative(type), name, out var nativeError);
            error = nativeError ?? string.Empty;
            return result;
        }

        /// <summary>
        /// The index of the ML model in use.
        /// </summary>
        public static int GetMLModel(MLModelType type) => BarkoderNET.Config.GetMLModel(ToNative(type));

        /// <summary>
        /// Set one of the native library's app-wide options, for every scanner (Android Config.SetGlobalOption). Some,
        /// such as the ML input sizes, apply only when set before the scanner starts. Returns the native result; -1
        /// when the native library can't be reached. A BarkoderConfig sets SetMaximumThreads (ThreadsLimit) and the
        /// multicode caching options itself only when its own value changes, so a value set here stays until then.
        /// </summary>
        public static int SetGlobalOption(GlobalOption option, int value)
        {
            var natives = GlobalOptionNatives.Load();
            if (natives == null) return -1;
            unsafe { return natives.Set(IntPtr.Zero, (int)option, value); }
        }

        /// <summary>
        /// The value of one of the native library's app-wide options (Android Config.GetGlobalOption); -1 when the
        /// native library can't be reached.
        /// </summary>
        public static int GetGlobalOption(GlobalOption option)
        {
            var natives = GlobalOptionNatives.Load();
            if (natives == null) return -1;
            unsafe { return natives.Get(IntPtr.Zero, (int)option); }
        }

        /// <summary>
        /// The native wrapper's Config_SetGlobalOption / Config_GetGlobalOption. BarkoderNET has them on a Config
        /// instance only, but they are process-wide and take no config (NULL), so they also work before the first
        /// scanner. The wrapper DLL is loaded as BarkoderNET loads it (its assembly's probing): the same module.
        /// A class: a struct with a static field of its own Nullable type fails to load on .NET 8 (TypeLoadException).
        /// </summary>
        private sealed unsafe class GlobalOptionNatives
        {
            public readonly delegate* unmanaged[Cdecl]<IntPtr, int, int, int> Set;
            public readonly delegate* unmanaged[Cdecl]<IntPtr, int, int> Get;

            private GlobalOptionNatives(IntPtr set, IntPtr get)
            {
                Set = (delegate* unmanaged[Cdecl]<IntPtr, int, int, int>)set;
                Get = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)get;
            }

            private static readonly object Lock = new();
            private static GlobalOptionNatives? _natives;
            private static bool _loadFailed;

            public static GlobalOptionNatives? Load()
            {
                lock (Lock)
                {
                    if (_natives != null || _loadFailed) return _natives;
                    try
                    {
                        var assembly = typeof(BarkoderNET.Config).Assembly;
                        if (System.Runtime.InteropServices.NativeLibrary.TryLoad("BarkoderWrapper.dll", assembly, null, out var handle) &&
                            System.Runtime.InteropServices.NativeLibrary.TryGetExport(handle, "Config_SetGlobalOption", out var set) &&
                            System.Runtime.InteropServices.NativeLibrary.TryGetExport(handle, "Config_GetGlobalOption", out var get))
                            _natives = new GlobalOptionNatives(set, get);
                        else
                            _loadFailed = true;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[Barkoder] Global options unavailable: {ex.Message}");
                        _loadFailed = true;
                    }
                    if (_loadFailed)
                        System.Diagnostics.Debug.WriteLine("[Barkoder] BarkoderWrapper.dll global options not found");
                    return _natives;
                }
            }
        }

        private static BarkoderNET.BKModelType ToNative(MLModelType type) => type switch
        {
            MLModelType.MrzOcr => BarkoderNET.BKModelType.MrzOcr,
            _ => BarkoderNET.BKModelType.Locator
        };
    }
}
