#if IOS || MACCATALYST
using Foundation;
using Plugin.Maui.Barkoder.Enums;
using NativeBarkoder = Barkoder.Xamarin.BarkoderView;

namespace Plugin.Maui.Barkoder.Common
{
    static partial class BarkoderGlobal
    {
        static partial void SetCustomOptionGlobalPlatform(string option, int value)
        {
            // Call directly on the class, not an instance
            NativeBarkoder.SetCustomOptionGlobal(option, value);
        }

        static partial void SetAutoBoostEnabledPlatform(bool enabled)
        {
            NativeBarkoder.SetAutoBoostEnabled(enabled);
        }

        static partial void IsAutoBoostEnabledPlatform(ref bool enabled)
        {
            enabled = NativeBarkoder.IsAutoBoostEnabled();
        }

        static partial void GetAvailableTextLanguagesPlatform(ref string[] languages)
        {
            languages = NativeBarkoder.GetAvailableTextLanguages() ?? Array.Empty<string>();
        }

        static partial void CheckScanLayoutPlatform(string scanLayout, ref string result)
        {
            result = NativeBarkoder.CheckScanLayout(scanLayout ?? string.Empty) ?? string.Empty;
        }

        static partial void AddMLModelFilePlatform(MLModelType type, string path, string name, ref int result, ref string error)
        {
            Take(NativeBarkoder.AddMLModelFile((nint)(int)type, path, name), ref result, ref error);
        }

        static partial void AddMLModelDataPlatform(MLModelType type, byte[] data, string name, ref int result, ref string error)
        {
            using var nsData = NSData.FromArray(data ?? Array.Empty<byte>());
            Take(NativeBarkoder.AddMLModelData((nint)(int)type, nsData, name), ref result, ref error);
        }

        // iOS has no asset calls: an app asset (a MauiAsset, such as a file in Resources/Raw) is a file in the app
        // bundle at its asset path, so it is added as a file.
        static partial void AddMLModelAssetPlatform(MLModelType type, string assetPath, string name, ref int result, ref string error)
        {
            Take(NativeBarkoder.AddMLModelFile((nint)(int)type, BundlePath(assetPath), name), ref result, ref error);
        }

        static partial void AddMLModelFolderPlatform(MLModelType type, string path, ref int result, ref string error)
        {
            Take(NativeBarkoder.AddMLModelFolder((nint)(int)type, path), ref result, ref error);
        }

        static partial void AddMLModelAssetsPlatform(MLModelType type, string assetFolder, ref int result, ref string error)
        {
            Take(NativeBarkoder.AddMLModelFolder((nint)(int)type, BundlePath(assetFolder)), ref result, ref error);
        }

        static partial void GetMLModelCountPlatform(MLModelType type, ref int count)
        {
            count = (int)NativeBarkoder.GetMLModelCount((nint)(int)type);
        }

        static partial void GetMLModelInfoPlatform(MLModelType type, int index, ref string info)
        {
            info = NativeBarkoder.GetMLModelInfo((nint)(int)type, index) ?? string.Empty;
        }

        static partial void SetMLModelPlatform(MLModelType type, int index, ref int result, ref string error)
        {
            Take(NativeBarkoder.SetMLModel((nint)(int)type, index), ref result, ref error);
        }

        static partial void SetMLModelByNamePlatform(MLModelType type, string name, ref int result, ref string error)
        {
            Take(NativeBarkoder.SetMLModelByName((nint)(int)type, name ?? string.Empty), ref result, ref error);
        }

        static partial void GetMLModelPlatform(MLModelType type, ref int index)
        {
            index = (int)NativeBarkoder.GetMLModel((nint)(int)type);
        }

        // GlobalOption has the iOS SDK's values (GlobalOption_SetMaximumThreads = 0 ... GlobalOption_SetMaximumTotalThreads = 11).
        static partial void SetGlobalOptionPlatform(GlobalOption option, int value, ref int result)
        {
            result = (int)NativeBarkoder.SetGlobalOption((nint)(int)option, value);
        }

        static partial void GetGlobalOptionPlatform(GlobalOption option, ref int value)
        {
            value = (int)NativeBarkoder.GetGlobalOption((nint)(int)option);
        }

        // MLModelType has the iOS SDK's BKModelType values (Locator = 0, MrzOcr = 1).
        private static void Take(global::Barkoder.Xamarin.BKDCallResult? call, ref int result, ref string error)
        {
            result = call is null ? NotSupportedResult : (int)call.Result;
            error = call?.Error ?? string.Empty;
        }

        private static string BundlePath(string assetPath)
        {
            var relative = (assetPath ?? string.Empty).Replace('\\', '/').TrimStart('/');
            return Path.Combine(NSBundle.MainBundle.ResourcePath ?? NSBundle.MainBundle.BundlePath, relative);
        }
    }
}
#endif
