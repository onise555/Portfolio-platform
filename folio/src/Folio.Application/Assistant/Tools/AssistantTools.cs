using Folio.Domain.Assistant;

namespace Folio.Application.Assistant.Tools;

public sealed record ToolParameter(string Name, string Type, string Description, bool Required);

/// <summary>
/// One tool: who may ask for it, whether it waits for a confirmation, and what it takes. The
/// description and parameters are what a model is shown; the face and the confirmation are
/// the policy SPEC §15.7 states - the assistant proposes, a person confirms what reaches out.
/// </summary>
public sealed record ToolDefinition(
    string Name, ConversationFace Face, bool Confirm, string Description, IReadOnlyList<ToolParameter> Parameters);

public static class AssistantTools
{
    public static readonly IReadOnlyList<ToolDefinition> All =
    [
        new(AssistantToolNames.SendCv, ConversationFace.Visitor, Confirm: true,
            "Send the CV to the visitor's own email address as a tracked link. Ask for the address first.",
            [new("email", "string", "The visitor's email address.", true),
             new("name", "string", "The visitor's name, if given.", false),
             new("context", "string", "Why they want it - a role, a company.", false)]),
        new(AssistantToolNames.GetShareLink, ConversationFace.Visitor, Confirm: true,
            "Make a tailored link for this visitor: a lens and the pieces to show first.",
            [new("lens", "string", "Recruiter, Engineer or Client.", false),
             new("pieces", "string[]", "Slugs of the pieces to put first.", false),
             new("label", "string", "Who the link is for, in a few words.", false)]),
        new(AssistantToolNames.ShowProject, ConversationFace.Visitor, Confirm: false,
            "Open a piece of work on the page.",
            [new("slug", "string", "The piece's slug.", true)]),
        new(AssistantToolNames.LeaveMessage, ConversationFace.Visitor, Confirm: true,
            "Leave a message for the owner. Becomes a feedback entry the owner reads.",
            [new("name", "string", "The visitor's name.", false),
             new("email", "string", "Where to reply.", false),
             new("body", "string", "The message.", true)]),
        new(AssistantToolNames.BookCall, ConversationFace.Visitor, Confirm: true,
            "Book a call with the owner.",
            [new("slot", "string", "A preferred time, free text.", false),
             new("name", "string", "The visitor's name.", false),
             new("email", "string", "The visitor's email.", false)]),
        new(AssistantToolNames.DownloadCv, ConversationFace.Visitor, Confirm: false,
            "Hand over the CV as a file to download now.",
            [new("lens", "string", "Recruiter, Engineer or Client.", false)]),

        new(AssistantToolNames.CreateShareLink, ConversationFace.Owner, Confirm: true,
            "Create a share link for somebody: a label, a lens, the pieces first, an expiry.",
            [new("label", "string", "Who it is for.", true),
             new("lens", "string", "Recruiter, Engineer or Client.", false),
             new("pieces", "string[]", "Slugs of the pieces to highlight.", false),
             new("days", "integer", "How many days it stays open (default 30).", false),
             new("message", "string", "A short note the recipient reads first.", false)]),
        new(AssistantToolNames.PublishWork, ConversationFace.Owner, Confirm: true,
            "Publish a piece of work.", [new("slug", "string", "The piece's slug.", true)]),
        new(AssistantToolNames.UnpublishWork, ConversationFace.Owner, Confirm: true,
            "Take a piece of work down.", [new("slug", "string", "The piece's slug.", true)]),
    ];

    public static IReadOnlyList<ToolDefinition> For(ConversationFace face) =>
        All.Where(t => t.Face == face).ToList();

    public static ToolDefinition? Find(string? name)
    {
        var key = AssistantToolNames.Normalise(name);
        return All.FirstOrDefault(t => t.Name == key);
    }
}
