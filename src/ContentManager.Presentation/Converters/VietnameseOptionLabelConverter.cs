using System.Globalization;
using System.Windows.Data;

namespace ContentManager.Presentation.Converters;

public sealed class VietnameseOptionLabelConverter : IValueConverter
{
    private static readonly IReadOnlyDictionary<string, string> Labels =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Home"] = "Trang chủ",
            ["Content"] = "Nội dung",
            ["Websites"] = "Website",
            ["Light"] = "Sáng",
            ["Dark"] = "Tối",
            ["System"] = "Theo hệ thống",
            ["vi-VN"] = "Tiếng Việt",
            ["en-US"] = "Tiếng Anh",
            ["Static Website"] = "Website tĩnh",
            ["Custom API"] = "API tùy chỉnh",
            ["Local Storage"] = "Lưu trữ cục bộ",
            ["Verbose"] = "Chi tiết",
            ["Debug"] = "Gỡ lỗi",
            ["Information"] = "Thông tin",
            ["Warning"] = "Cảnh báo",
            ["Error"] = "Lỗi",
            ["Fatal"] = "Nghiêm trọng",
            ["LoginSucceededEvent"] = "Đăng nhập thành công",
            ["LoginFailedEvent"] = "Đăng nhập thất bại",
            ["PasswordChangedEvent"] = "Đổi mật khẩu chính",
            ["ApplicationLockedEvent"] = "Khóa ứng dụng",
            ["ApplicationUnlockedEvent"] = "Mở khóa ứng dụng",
            ["LogoutEvent"] = "Đăng xuất"
        };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string option)
        {
            return value?.ToString() ?? string.Empty;
        }

        if (Labels.TryGetValue(option, out var label))
        {
            return label;
        }

        const string credentialPrefix = "Credential updated for ";
        return option.StartsWith(credentialPrefix, StringComparison.Ordinal)
            ? $"Đã cập nhật thông tin xác thực cho {option[credentialPrefix.Length..]}"
            : option;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
