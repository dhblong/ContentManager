using System.Windows;
using System.Windows.Media;
using ContentManager.Application.Settings;

namespace ContentManager.Presentation.Services;

public sealed class ThemeService
{
    public void Apply(AppearanceSettings settings)
    {
        var isDark = settings.Theme switch
        {
            "Dark" => true,
            "System" => IsSystemPaletteDark(),
            _ => false
        };
        var resources = System.Windows.Application.Current.Resources;

        resources["AppBackgroundBrush"] = CreateBrush(isDark ? "#1E1E1E" : "#F4F6F9");
        resources["AppSurfaceBrush"] = CreateBrush(isDark ? "#252526" : "#FFFFFF");
        resources["AppTextBrush"] = CreateBrush(isDark ? "#F1F1F1" : "#212529");
        resources["AppMutedTextBrush"] = CreateBrush(isDark ? "#A0A0A0" : "#6C757D");
        resources["AppBorderBrush"] = CreateBrush(isDark ? "#3E3E42" : "#DEE2E6");
        resources["AppSidebarBrush"] = CreateBrush(isDark ? "#181818" : "#343A40");
        resources["AppSidebarForegroundBrush"] = CreateBrush(isDark ? "#D4D4D4" : "#C2C7D0");
        resources["AppAccentBrush"] = CreateBrush(isDark ? "#4DA3FF" : "#007BFF");
        resources["AppFontSize"] = settings.FontSize;
    }

    private static bool IsSystemPaletteDark()
    {
        var color = SystemColors.WindowColor;
        var luminance = (0.2126 * color.R) + (0.7152 * color.G) + (0.0722 * color.B);
        return luminance < 128;
    }

    private static SolidColorBrush CreateBrush(string color)
    {
        if (ColorConverter.ConvertFromString(color) is not Color parsedColor)
        {
            throw new InvalidOperationException($"'{color}' is not a valid color.");
        }

        var brush = new SolidColorBrush(parsedColor);
        brush.Freeze();
        return brush;
    }
}
