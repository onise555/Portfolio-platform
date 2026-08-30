namespace Folio.Domain.Work;

/// <summary>
/// Four roles became seven. The reason is practical: on work where you wrote the script, drew
/// the board and cut the edit, <c>FullProduction</c> hides all three, while naming them
/// separately shows where the strength actually is.
///
/// <para>Inserting values shifts the ordinals of everything after them, which would reinterpret
/// stored integers. That is safe here and only here: no migration exists yet, the schema is
/// still built by <c>EnsureCreated</c>, and the one integer column holding this value
/// (<c>MediaProduction.Role</c>) goes away with the TPH hierarchy. Inside a facet it is stored
/// by name, because <c>JsonStore</c> writes enums as strings for exactly this reason.</para>
/// </summary>
public enum ProductionRole { Director, Writer, Storyboard, Editor, Sound, Vfx, FullProduction }
