using Microsoft.Maui.Hosting;
using Plugin.Maui.Barkoder.Controls;

namespace Plugin.Maui.Barkoder;

/// <summary>
/// The app's barKoder license key, given once at startup with <see cref="BarkoderMauiAppBuilderExtensions.UseBarkoder"/>.
/// Every <see cref="BarkoderView"/> uses it unless the view sets its own <see cref="BarkoderView.LicenseKey"/>.
/// </summary>
public static class BarkoderLicense
{
    public static string? Key { get; internal set; }
}

public static class BarkoderMauiAppBuilderExtensions
{
    /// <summary>
    /// Registers the BarkoderView handler and the app's license key, once, in MauiProgram:
    /// <code>builder.UseMauiApp&lt;App&gt;().UseBarkoder("YOUR-LICENSE-KEY");</code>
    /// The key belongs to the app, not to a scanner screen: given here, every BarkoderView starts with it, so the SDK is
    /// never first set up with a missing or placeholder key (which made the SDK call home on every scanner screen when
    /// the key reached the view later, from a binding or a view model).
    /// </summary>
    public static MauiAppBuilder UseBarkoder(this MauiAppBuilder builder, string? licenseKey = null)
    {
        if (!string.IsNullOrWhiteSpace(licenseKey))
            BarkoderLicense.Key = licenseKey.Trim();

        builder.ConfigureMauiHandlers(handlers =>
        {
            handlers.AddHandler(typeof(BarkoderView), typeof(BarkoderViewHandler));
        });

        return builder;
    }
}
