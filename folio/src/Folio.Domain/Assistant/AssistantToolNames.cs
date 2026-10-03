namespace Folio.Domain.Assistant;

/// <summary>
/// The tools the assistant may propose (SPEC §3.3, §16.3), by name, and which of them a
/// visitor may ask for. The aggregate owns the second list because it is the privacy and
/// safety rule: a visitor can ask for a CV to be sent to their own address, leave a message,
/// book a call or be given a tailored link - things done for them, that touch nothing of the
/// owner's that was not already public. Everything else is the owner's, behind the owner's
/// confirm step. The catalogue with descriptions and parameters lives with the executor.
/// </summary>
public static class AssistantToolNames
{
    public const string SendCv = "send_cv";
    public const string GetShareLink = "get_share_link";
    public const string ShowProject = "show_project";
    public const string LeaveMessage = "leave_message";
    public const string BookCall = "book_call";
    public const string DownloadCv = "download_cv";

    public const string CreateShareLink = "create_share_link";
    public const string PublishWork = "publish_work";
    public const string UnpublishWork = "unpublish_work";

    public static readonly IReadOnlyList<string> Visitor =
        [SendCv, GetShareLink, ShowProject, LeaveMessage, BookCall, DownloadCv];

    public static readonly IReadOnlyList<string> Owner =
        [CreateShareLink, PublishWork, UnpublishWork];

    public static string Normalise(string? tool) => (tool ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsVisitorTool(string? tool) =>
        Visitor.Contains(Normalise(tool), StringComparer.Ordinal);
}
