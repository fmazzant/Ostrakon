using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;

namespace Mafesoft.Logging.Ostrakon.Maui;

/// <summary>
/// Adds the properties of the device and of the app to every entry: <c>AppVersion</c>, <c>Platform</c>,
/// <c>OsVersion</c>, <c>DeviceModel</c> and <c>SessionId</c>. They are read once; <c>SessionId</c> is a new
/// random id at every launch, so the entries of one run of the app are found together without identifying anyone.
/// </summary>
internal sealed class DeviceEnricher(IReadOnlyList<KeyValuePair<string, object?>> properties) : IOstrakonEnricher
{
    public IReadOnlyList<KeyValuePair<string, object?>> Properties { get; } = properties;

    /// <summary>The properties of the device the app runs on; those that cannot be read are left out.</summary>
    public static DeviceEnricher FromDevice()
    {
        var properties = new List<KeyValuePair<string, object?>>(5);
        Add(properties, "AppVersion", static () => AppInfo.Current.VersionString);
        Add(properties, "Platform", static () => DeviceInfo.Current.Platform is var platform && platform != DevicePlatform.Unknown ? platform.ToString() : null);
        Add(properties, "OsVersion", static () => DeviceInfo.Current.VersionString);
        Add(properties, "DeviceModel", static () => DeviceInfo.Current.Model);
        properties.Add(new("SessionId", Guid.NewGuid().ToString("N")));
        return new DeviceEnricher(properties);
    }

    public void Enrich(LogEntryBuilder entry)
    {
        foreach (var (name, value) in Properties)
        {
            entry.Add(name, value);
        }
    }

    private static void Add(List<KeyValuePair<string, object?>> properties, string name, Func<string?> read)
    {
        try
        {
            if (read() is { Length: > 0 } value)
            {
                properties.Add(new(name, value));
            }
        }
        catch (Exception)
        {
            // Not on a device (a unit test, a desktop build without MAUI): the property is left out.
        }
    }
}
