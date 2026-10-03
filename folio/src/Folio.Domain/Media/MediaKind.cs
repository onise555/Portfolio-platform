
namespace Folio.Domain.Media;

/// <summary>
/// What an asset is. <c>Model</c> is a glTF binary for the 3D turntable (UI-PLAN §6.10): no alt
/// text is demanded of it, no variants are rendered for it, and the file is handed over as
/// <c>model/gltf-binary</c> for a viewer to load rather than for a browser to draw.
/// </summary>
public enum MediaKind { Image, Video, Model }
