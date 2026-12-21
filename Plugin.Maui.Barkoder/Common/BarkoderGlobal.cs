using System;
using Plugin.Maui.Barkoder.Enums;

namespace Plugin.Maui.Barkoder.Common
{
    public static partial class BarkoderGlobal
    {
        // What the methods below give back on a platform that does not have them yet.
        private const int NotSupportedResult = -1;
        private const string NotSupportedError = "Not supported on this platform yet";

        public static void SetCustomOptionGlobal(string option, int value)
        {
            SetCustomOptionGlobalPlatform(option, value);
        }

        // Partial method; implemented per platform
        static partial void SetCustomOptionGlobalPlatform(string option, int value);

        // SDK 1.7.3. Android, iOS and Windows: elsewhere the getters give back their default and the ML model methods
        // give back -1 with an error.

        /// <summary>
        /// Turns the SDK's auto boost on or off for every scanner in the app (off by default). Android, iOS and
        /// Windows (the iOS SDK has a setter only: IsAutoBoostEnabled gives back the value last set).
        /// </summary>
        public static void SetAutoBoostEnabled(bool enabled)
        {
            SetAutoBoostEnabledPlatform(enabled);
        }

        public static bool IsAutoBoostEnabled()
        {
            bool enabled = false;
            IsAutoBoostEnabledPlatform(ref enabled);
            return enabled;
        }

        /// <summary>
        /// The languages OCR Text can read (for BarkoderView.OCRTextLanguages). Android, iOS and Windows.
        /// </summary>
        public static string[] GetAvailableTextLanguages()
        {
            string[] languages = Array.Empty<string>();
            GetAvailableTextLanguagesPlatform(ref languages);
            return languages;
        }

        /// <summary>
        /// Checks a scan layout before it is given to BarkoderView.ScanLayout and gives back the SDK's answer: an
        /// empty string when the SDK can use it, else what is wrong with it. Android, iOS and Windows (an empty string
        /// elsewhere).
        /// </summary>
        public static string CheckScanLayout(string scanLayout)
        {
            string result = string.Empty;
            CheckScanLayoutPlatform(scanLayout, ref result);
            return result;
        }

        /// <summary>
        /// Adds an ML model from a file. Gives back the SDK's result; <paramref name="error"/> holds its error text.
        /// Android, iOS and Windows.
        /// </summary>
        public static int AddMLModelFile(MLModelType type, string path, string name, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            AddMLModelFilePlatform(type, path, name, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// Adds an ML model from its bytes. Gives back the SDK's result; <paramref name="error"/> holds its error text.
        /// Android, iOS and Windows.
        /// </summary>
        public static int AddMLModelData(MLModelType type, byte[] data, string name, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            AddMLModelDataPlatform(type, data, name, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// Adds an ML model from an app asset, such as a file in the app's Resources/Raw folder (a MauiAsset).
        /// Gives back the SDK's result; <paramref name="error"/> holds its error text. Android, iOS and Windows (iOS:
        /// an app asset is a file in the app bundle at its asset path, added as a file).
        /// </summary>
        public static int AddMLModelAsset(MLModelType type, string assetPath, string name, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            AddMLModelAssetPlatform(type, assetPath, name, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// Adds every ML model in a folder. Gives back the SDK's result; <paramref name="error"/> holds its error text.
        /// Android, iOS and Windows.
        /// </summary>
        public static int AddMLModelFolder(MLModelType type, string path, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            AddMLModelFolderPlatform(type, path, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// Adds every ML model in an app asset folder. Gives back the SDK's result; <paramref name="error"/> holds its
        /// error text. Android, iOS and Windows (iOS: the folder in the app bundle at its asset path).
        /// </summary>
        public static int AddMLModelAssets(MLModelType type, string assetFolder, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            AddMLModelAssetsPlatform(type, assetFolder, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// How many ML models of this type the SDK has. Android, iOS and Windows (0 elsewhere).
        /// </summary>
        public static int GetMLModelCount(MLModelType type)
        {
            int count = 0;
            GetMLModelCountPlatform(type, ref count);
            return count;
        }

        /// <summary>
        /// The SDK's description of the ML model at this index. Android, iOS and Windows (an empty string
        /// elsewhere).
        /// </summary>
        public static string GetMLModelInfo(MLModelType type, int index)
        {
            string info = string.Empty;
            GetMLModelInfoPlatform(type, index, ref info);
            return info;
        }

        /// <summary>
        /// Makes the ML model at this index the one in use. Gives back the SDK's result; <paramref name="error"/>
        /// holds its error text. Android, iOS and Windows.
        /// </summary>
        public static int SetMLModel(MLModelType type, int index, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            SetMLModelPlatform(type, index, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// Makes the ML model with this name the one in use. Gives back the SDK's result; <paramref name="error"/>
        /// holds its error text. Android, iOS and Windows.
        /// </summary>
        public static int SetMLModelByName(MLModelType type, string name, out string error)
        {
            int result = NotSupportedResult;
            string errorText = NotSupportedError;
            SetMLModelByNamePlatform(type, name, ref result, ref errorText);
            error = errorText;
            return result;
        }

        /// <summary>
        /// The SDK's index of the ML model in use. Android, iOS and Windows (-1 elsewhere).
        /// </summary>
        public static int GetMLModel(MLModelType type)
        {
            int index = NotSupportedResult;
            GetMLModelPlatform(type, ref index);
            return index;
        }

        /// <summary>
        /// Sets one of the SDK's app-wide options (Barkoder.SetGlobalOption): for every scanner in the app. Some, such as
        /// the ML input sizes, apply only when set before the scanner starts. Gives back the SDK's result. Android, iOS
        /// and Windows (-1 elsewhere). Windows: the view's own ThreadsLimit and multicode caching settings set their
        /// options again only when they change.
        /// </summary>
        public static int SetGlobalOption(GlobalOption option, int value)
        {
            int result = NotSupportedResult;
            SetGlobalOptionPlatform(option, value, ref result);
            return result;
        }

        /// <summary>
        /// The value of one of the SDK's app-wide options (Barkoder.GetGlobalOption). Android, iOS and Windows (-1
        /// elsewhere).
        /// </summary>
        public static int GetGlobalOption(GlobalOption option)
        {
            int value = NotSupportedResult;
            GetGlobalOptionPlatform(option, ref value);
            return value;
        }

        static partial void SetGlobalOptionPlatform(GlobalOption option, int value, ref int result);
        static partial void GetGlobalOptionPlatform(GlobalOption option, ref int value);
        static partial void SetAutoBoostEnabledPlatform(bool enabled);
        static partial void IsAutoBoostEnabledPlatform(ref bool enabled);
        static partial void GetAvailableTextLanguagesPlatform(ref string[] languages);
        static partial void CheckScanLayoutPlatform(string scanLayout, ref string result);
        static partial void AddMLModelFilePlatform(MLModelType type, string path, string name, ref int result, ref string error);
        static partial void AddMLModelDataPlatform(MLModelType type, byte[] data, string name, ref int result, ref string error);
        static partial void AddMLModelAssetPlatform(MLModelType type, string assetPath, string name, ref int result, ref string error);
        static partial void AddMLModelFolderPlatform(MLModelType type, string path, ref int result, ref string error);
        static partial void AddMLModelAssetsPlatform(MLModelType type, string assetFolder, ref int result, ref string error);
        static partial void GetMLModelCountPlatform(MLModelType type, ref int count);
        static partial void GetMLModelInfoPlatform(MLModelType type, int index, ref string info);
        static partial void SetMLModelPlatform(MLModelType type, int index, ref int result, ref string error);
        static partial void SetMLModelByNamePlatform(MLModelType type, string name, ref int result, ref string error);
        static partial void GetMLModelPlatform(MLModelType type, ref int index);
    }
}
