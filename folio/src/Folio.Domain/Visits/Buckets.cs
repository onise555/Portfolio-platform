namespace Folio.Domain.Visits;

/// <summary>
/// What kind of thing the page was read on. Three values, and deliberately no more: SPEC 4.1 says
/// no fingerprint, and a device class fine enough to tell one phone from another is a fingerprint
/// wearing a different name.
/// </summary>
public enum DeviceClass { Phone, Tablet, Desktop }

/// <summary>
/// The viewport, as a bucket rather than a width. A width in pixels is one of the dozen numbers a
/// tracker combines into an identity; four buckets say how the layout was experienced and
/// nothing about who experienced it.
/// </summary>
public enum ViewportBucket
{
    /// <summary>Under 640px: one column, the island navigation.</summary>
    Compact,

    /// <summary>640 to 1023px.</summary>
    Medium,

    /// <summary>1024 to 1439px.</summary>
    Wide,

    /// <summary>1440px and up.</summary>
    Ultrawide,
}

/// <summary>
/// The Network Information API's <c>effectiveType</c>, reduced to three steps. Optional, because
/// Safari does not report it and a missing value must not read as a slow one.
/// </summary>
public enum ConnectionType
{
    /// <summary>slow-2g or 2g.</summary>
    Slow,

    /// <summary>3g.</summary>
    Moderate,

    /// <summary>4g and better.</summary>
    Fast,
}

/// <summary>
/// The things a visitor can do that SPEC 4.1 lists as worth counting: open a piece, read a block,
/// watch part of a video, take the CV, follow a link out, start or abandon a form, start a chat,
/// arrive through a targeted link.
/// </summary>
public enum InteractionKind
{
    WorkOpened,
    BlockRead,
    VideoProgress,
    CvDownloaded,
    ExternalClick,
    FormStarted,
    FormAbandoned,
    ChatStarted,
    ShareLinkOpened,
}

/// <summary>The width-to-bucket rule, in one place so the client and the server cannot disagree about it.</summary>
public static class Viewport
{
    public static ViewportBucket Bucket(int width) => width switch
    {
        < 640 => ViewportBucket.Compact,
        < 1024 => ViewportBucket.Medium,
        < 1440 => ViewportBucket.Wide,
        _ => ViewportBucket.Ultrawide,
    };
}
