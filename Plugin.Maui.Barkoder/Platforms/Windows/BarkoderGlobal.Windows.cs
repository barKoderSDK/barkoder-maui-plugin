#if WINDOWS

using Plugin.Maui.Barkoder.Enums;
using WinBarkoderGlobal = global::Barkoder.Windows.BarkoderGlobal;
using WinMLModelType = global::Barkoder.Windows.Models.MLModelType;
using WinGlobalOption = global::Barkoder.Windows.Models.GlobalOption;

namespace Plugin.Maui.Barkoder.Common
{
    static partial class BarkoderGlobal
    {
        static partial void SetCustomOptionGlobalPlatform(string option, int value)
        {
            Run(() => WinBarkoderGlobal.SetCustomOptionGlobal(option, value));
        }

        static partial void SetAutoBoostEnabledPlatform(bool enabled)
        {
            Run(() => WinBarkoderGlobal.SetAutoBoostEnabled(enabled));
        }

        static partial void IsAutoBoostEnabledPlatform(ref bool enabled)
        {
            enabled = WinBarkoderGlobal.IsAutoBoostEnabled();
        }

        static partial void GetAvailableTextLanguagesPlatform(ref string[] languages)
        {
            try
            {
                languages = WinBarkoderGlobal.GetAvailableTextLanguages();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] GetAvailableTextLanguages: {ex.Message}");
            }
        }

        // The native library's check (Barkoder Config.CheckScanLayout): empty when the layout can be used
        static partial void CheckScanLayoutPlatform(string scanLayout, ref string result)
        {
            try
            {
                result = WinBarkoderGlobal.CheckScanLayout(scanLayout ?? string.Empty) ?? string.Empty;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] CheckScanLayout: {ex.Message}");
                result = ex.Message;
            }
        }

        // The plugin's GlobalOption values are the native ones, as the Windows SDK's
        static partial void SetGlobalOptionPlatform(GlobalOption option, int value, ref int result)
        {
            try
            {
                result = WinBarkoderGlobal.SetGlobalOption((WinGlobalOption)(int)option, value);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] SetGlobalOption: {ex.Message}");
            }
        }

        static partial void GetGlobalOptionPlatform(GlobalOption option, ref int value)
        {
            try
            {
                value = WinBarkoderGlobal.GetGlobalOption((WinGlobalOption)(int)option);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] GetGlobalOption: {ex.Message}");
            }
        }

        static partial void AddMLModelFilePlatform(MLModelType type, string path, string name, ref int result, ref string error)
        {
            try
            {
                result = WinBarkoderGlobal.AddMLModelFile(ToWindowsModelType(type), path, name, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        static partial void AddMLModelDataPlatform(MLModelType type, byte[] data, string name, ref int result, ref string error)
        {
            try
            {
                result = WinBarkoderGlobal.AddMLModelData(ToWindowsModelType(type), data, name, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        // An app asset (a MauiAsset, such as a file in Resources/Raw) is deployed with the app: read from the app's
        // folder, else through the app package
        static partial void AddMLModelAssetPlatform(MLModelType type, string assetPath, string name, ref int result, ref string error)
        {
            try
            {
                byte[] data;
                var filePath = Path.Combine(AppContext.BaseDirectory, assetPath);
                if (File.Exists(filePath))
                {
                    data = File.ReadAllBytes(filePath);
                }
                else
                {
                    // Off the calling thread, so a call from the UI thread can wait for it
                    data = Task.Run(async () =>
                    {
                        using var stream = await Microsoft.Maui.Storage.FileSystem.OpenAppPackageFileAsync(assetPath);
                        using var memory = new MemoryStream();
                        await stream.CopyToAsync(memory);
                        return memory.ToArray();
                    }).GetAwaiter().GetResult();
                }

                result = WinBarkoderGlobal.AddMLModelData(ToWindowsModelType(type), data, name, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        static partial void AddMLModelFolderPlatform(MLModelType type, string path, ref int result, ref string error)
        {
            try
            {
                result = WinBarkoderGlobal.AddMLModelFolder(ToWindowsModelType(type), path, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        static partial void AddMLModelAssetsPlatform(MLModelType type, string assetFolder, ref int result, ref string error)
        {
            try
            {
                var folderPath = Path.Combine(AppContext.BaseDirectory, assetFolder);
                if (!Directory.Exists(folderPath))
                {
                    error = $"Asset folder not found: {assetFolder}";
                    return;
                }

                result = WinBarkoderGlobal.AddMLModelFolder(ToWindowsModelType(type), folderPath, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        static partial void GetMLModelCountPlatform(MLModelType type, ref int count)
        {
            try
            {
                count = WinBarkoderGlobal.GetMLModelCount(ToWindowsModelType(type));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] GetMLModelCount: {ex.Message}");
            }
        }

        static partial void GetMLModelInfoPlatform(MLModelType type, int index, ref string info)
        {
            try
            {
                info = WinBarkoderGlobal.GetMLModelInfo(ToWindowsModelType(type), index);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] GetMLModelInfo: {ex.Message}");
            }
        }

        static partial void SetMLModelPlatform(MLModelType type, int index, ref int result, ref string error)
        {
            try
            {
                result = WinBarkoderGlobal.SetMLModel(ToWindowsModelType(type), index, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        static partial void SetMLModelByNamePlatform(MLModelType type, string name, ref int result, ref string error)
        {
            try
            {
                result = WinBarkoderGlobal.SetMLModelByName(ToWindowsModelType(type), name, out var errorText);
                error = errorText;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        static partial void GetMLModelPlatform(MLModelType type, ref int index)
        {
            try
            {
                index = WinBarkoderGlobal.GetMLModel(ToWindowsModelType(type));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] GetMLModel: {ex.Message}");
            }
        }

        private static WinMLModelType ToWindowsModelType(MLModelType type) => type switch
        {
            MLModelType.MrzOcr => WinMLModelType.MrzOcr,
            _ => WinMLModelType.Locator,
        };

        private static void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Barkoder] {ex.Message}");
            }
        }
    }
}
#endif
