namespace AiMonitor.Models;

/// <summary>
/// Canonical status classes used everywhere in the app. The string values are
/// written verbatim to the HTTP API and persisted history file, so they must
/// not be renamed.
/// </summary>
public enum Status
{
    Operational,
    Degraded,
    PartialOutage,
    MajorOutage,
    Maintenance,
    Unknown,
}

public static class StatusExtensions
{
    /// <summary>
    /// Canonical English label. Used for the HTTP API response, the JSON
    /// history file and any other persistence — must NEVER change because
    /// it's also the serialised value.
    /// </summary>
    public static string Label(this Status s) => s switch
    {
        Status.Operational => "Operational",
        Status.Degraded => "Degraded",
        Status.PartialOutage => "Partial Outage",
        Status.MajorOutage => "Major Outage",
        Status.Maintenance => "Maintenance",
        _ => "Unknown",
    };

    /// <summary>
    /// Localisation key for the UI-facing label of a status. Resolves
    /// through <c>LocalizationManager</c> so the displayed text follows
    /// the user's language.
    /// </summary>
    public static string LocalizationKey(this Status s) => s switch
    {
        Status.Operational => "status.operational",
        Status.Degraded => "status.degraded",
        Status.PartialOutage => "status.partial_outage",
        Status.MajorOutage => "status.major_outage",
        Status.Maintenance => "status.maintenance",
        _ => "status.unknown",
    };

    /// <summary>
    /// True if the status represents a problem state worth alerting on
    /// (anything other than Operational and Unknown).
    /// </summary>
    public static bool IsNonOperational(this Status s) =>
        s is Status.Degraded or Status.PartialOutage or Status.MajorOutage or Status.Maintenance;
}
