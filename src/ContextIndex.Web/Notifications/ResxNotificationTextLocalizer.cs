using System.Globalization;
using ContextIndex.Core.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Web.Localization;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Notifications;

/// <summary>
/// Notification texts from the UI resources (<c>SharedResource.&lt;code&gt;.resx</c>) in the recipient's language: the event type
/// templates <c>NtfTitle_&lt;type&gt;</c> / <c>NtfBody_&lt;type&gt;</c> formatted with the event's arguments. A missing template, or a
/// template whose placeholders the event's arguments do not fill, falls back to the event's English text.
/// </summary>
public sealed class ResxNotificationTextLocalizer(IStringLocalizerFactory factory) : INotificationTextLocalizer
{
    private readonly IStringLocalizer localizer = factory.Create(typeof(SharedResource));

    public (string Title, string Body) Render(string culture, NotificationEvent notification)
    {
        var args = notification.Arguments.Cast<object>().ToArray();
        return InCulture(culture, () => (
            Format(NotificationTextKeys.Title(notification.Type), args) ?? notification.Title,
            Format(NotificationTextKeys.Body(notification.Type), args) ?? notification.Body));
    }

    public string Text(string culture, string key, string fallback, params object[] arguments) =>
        InCulture(culture, () => Format(key, arguments) ?? (arguments.Length == 0 ? fallback : string.Format(CultureInfo.InvariantCulture, fallback, arguments)));

    private string? Format(string key, object[] arguments)
    {
        var text = localizer[key];
        if (text.ResourceNotFound) return null;
        try
        {
            // The arguments are preformatted strings (numbers in invariant form), so the format culture does not matter; plural forms
            // follow the recipient's language.
            return PluralFormat.Format(CultureInfo.InvariantCulture, CultureInfo.CurrentUICulture.Name, text.Value, arguments);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static T InCulture<T>(string culture, Func<T> render)
    {
        var language = UiLanguages.Find(culture) ?? UiLanguages.All[0];
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language.Code);
            return render();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
