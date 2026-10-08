namespace Folio.Application.Contracts;

/// <summary>
/// The questions offered under the assistant's launcher before anything is typed. Derived from
/// what the portfolio holds - a role, a piece, the availability, a second face - so every one of
/// them has an answer; never written by a model and never stored.
/// </summary>
public sealed record AssistantSuggestionsDto(IReadOnlyList<string> Questions);
