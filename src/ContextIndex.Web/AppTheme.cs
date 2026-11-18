using MudBlazor;

namespace ContextIndex.Web;

/// <summary>Marker type for the shared UI string resources (Resources/SharedResource.*.resx).</summary>
public sealed class SharedResource;

public static class AppTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1f6feb",
            Secondary = "#6e40c9",
            AppbarBackground = "#0f1b2d",
            AppbarText = "#e6edf3",
            Background = "#f6f8fb",
            Surface = "#ffffff",
            DrawerBackground = "#ffffff",
            TextPrimary = "#1d2433",
            TextSecondary = "#5b6475",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#58a6ff",
            Secondary = "#a371f7",
            AppbarBackground = "#0b1220",
            Background = "#0d1117",
            Surface = "#161b22",
            DrawerBackground = "#11161d",
            TextPrimary = "#e6edf3",
            TextSecondary = "#9aa3b2",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = ["Inter", "Segoe UI", "system-ui", "-apple-system", "sans-serif"] },
        },
        LayoutProperties = new LayoutProperties { DefaultBorderRadius = "8px" },
    };
}
