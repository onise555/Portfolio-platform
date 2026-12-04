namespace Folio.Domain.Presentation;

/// <summary>
/// The palette a reader sees before choosing one: the day, the night, or whichever the reader's
/// device asks for. A reader's own choice in the header always wins over it.
/// </summary>
public enum ColorScheme { Light, Dark, System }
