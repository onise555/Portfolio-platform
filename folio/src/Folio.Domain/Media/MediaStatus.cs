namespace Folio.Domain.Media;

/// <summary>
/// Where an asset is in the pipeline that makes it servable.
///
/// <para>SPEC 9's media row: when the pipeline is down, an upload stays queued and the asset says
/// <see cref="Processing"/>. Without this the admin saw an image with no variants and could not
/// tell "not yet" from "never" - and the worker, which logs a failure and moves on, left the
/// second case indistinguishable from the first for ever.</para>
/// </summary>
public enum MediaStatus
{
    /// <summary>Stored, and waiting for the worker. The original serves meanwhile.</summary>
    Processing,

    /// <summary>The pipeline has finished with it: variants exist, or there was nothing to resize.</summary>
    Ready,

    /// <summary>The pipeline gave up, and <see cref="MediaAsset.StatusReason"/> says why.</summary>
    Failed,
}
