#if ANDROID

using Plugin.Maui.Barkoder.Enums;

namespace Plugin.Maui.Barkoder.Common
{
    static partial class BarkoderGlobal
    {
        static partial void SetCustomOptionGlobalPlatform(string option, int value)
        {
            Com.Barkoder.Barkoder.SetCustomOptionGlobal(option, value);
        }

        static partial void SetAutoBoostEnabledPlatform(bool enabled)
        {
            Com.Barkoder.BarkoderConfig.AutoBoostEnabled = enabled;
        }

        static partial void IsAutoBoostEnabledPlatform(ref bool enabled)
        {
            enabled = Com.Barkoder.BarkoderConfig.AutoBoostEnabled;
        }

        static partial void GetAvailableTextLanguagesPlatform(ref string[] languages)
        {
            languages = Com.Barkoder.Barkoder.GetAvailableTextLanguages() ?? Array.Empty<string>();
        }

        static partial void CheckScanLayoutPlatform(string scanLayout, ref string result)
        {
            result = Com.Barkoder.Barkoder.CheckScanLayout(scanLayout ?? string.Empty) ?? string.Empty;
        }

        static partial void AddMLModelFilePlatform(MLModelType type, string path, string name, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.AddMLModelFile(ToAndroidModelType(type), path, name, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void AddMLModelDataPlatform(MLModelType type, byte[] data, string name, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.AddMLModelData(ToAndroidModelType(type), data, name, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void AddMLModelAssetPlatform(MLModelType type, string assetPath, string name, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.AddMLModelAsset(Android.App.Application.Context, ToAndroidModelType(type), assetPath, name, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void AddMLModelFolderPlatform(MLModelType type, string path, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.AddMLModelFolder(ToAndroidModelType(type), path, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void AddMLModelAssetsPlatform(MLModelType type, string assetFolder, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.AddMLModelAssets(Android.App.Application.Context, ToAndroidModelType(type), assetFolder, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void GetMLModelCountPlatform(MLModelType type, ref int count)
        {
            count = Com.Barkoder.Barkoder.GetMLModelCount(ToAndroidModelType(type));
        }

        static partial void GetMLModelInfoPlatform(MLModelType type, int index, ref string info)
        {
            info = Com.Barkoder.Barkoder.GetMLModelInfo(ToAndroidModelType(type), index) ?? string.Empty;
        }

        static partial void SetMLModelPlatform(MLModelType type, int index, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.SetMLModel(ToAndroidModelType(type), index, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void SetMLModelByNamePlatform(MLModelType type, string name, ref int result, ref string error)
        {
            var errorText = new Java.Lang.StringBuilder();
            result = Com.Barkoder.Barkoder.SetMLModelByName(ToAndroidModelType(type), name, errorText);
            error = errorText.ToString() ?? string.Empty;
        }

        static partial void GetMLModelPlatform(MLModelType type, ref int index)
        {
            index = Com.Barkoder.Barkoder.GetMLModel(ToAndroidModelType(type));
        }

        static partial void SetGlobalOptionPlatform(GlobalOption option, int value, ref int result)
        {
            result = Com.Barkoder.Barkoder.SetGlobalOption(ToAndroidGlobalOption(option), value);
        }

        static partial void GetGlobalOptionPlatform(GlobalOption option, ref int value)
        {
            value = Com.Barkoder.Barkoder.GetGlobalOption(ToAndroidGlobalOption(option));
        }

        private static int ToAndroidGlobalOption(GlobalOption option) => option switch
        {
            GlobalOption.SetMaximumThreads => Com.Barkoder.Barkoder.Config.GlobalOptionSetMaximumThreads,
            GlobalOption.UseGPU => Com.Barkoder.Barkoder.Config.GlobalOptionUseGPU,
            GlobalOption.MulticodeCachingEnabled => Com.Barkoder.Barkoder.Config.GlobalOptionMulticodeCachingEnabled,
            GlobalOption.MulticodeCachingDuration => Com.Barkoder.Barkoder.Config.GlobalOptionMulticodeCachingDuration,
            GlobalOption.LazyInitEnable => Com.Barkoder.Barkoder.Config.GlobalOptionLazyInitEnable,
            GlobalOption.ResultLocationPreview => Com.Barkoder.Barkoder.Config.GlobalOptionRestultLocationPreview,
            GlobalOption.DisableGPUCompletely => Com.Barkoder.Barkoder.Config.GlobalOptionDisableGPUCompletely,
            GlobalOption.MLInputSizeFast => Com.Barkoder.Barkoder.Config.GlobalOptionMLInputSizeFast,
            GlobalOption.MLInputSizeNormal => Com.Barkoder.Barkoder.Config.GlobalOptionMLInputSizeNormal,
            GlobalOption.MLInputSizeSlow => Com.Barkoder.Barkoder.Config.GlobalOptionMLInputSizeSlow,
            GlobalOption.MLInputSizeRigorous => Com.Barkoder.Barkoder.Config.GlobalOptionMLInputSizeRigorous,
            GlobalOption.SetMaximumTotalThreads => Com.Barkoder.Barkoder.Config.GlobalOptionSetMaximumTotalThreads,
            _ => (int)option,
        };

        private static Com.Barkoder.Barkoder.BKModelType ToAndroidModelType(MLModelType type) => type switch
        {
            MLModelType.MrzOcr => Com.Barkoder.Barkoder.BKModelType.MrzOcr,
            _ => Com.Barkoder.Barkoder.BKModelType.Locator,
        };
    }
}
#endif
