using Avalonia.Metadata;

namespace Avalonia.Media;

/// <summary>
/// Represents an immutable geometry which can be safely used with various threading contexts.
/// </summary>
[NotClientImplementable]
public interface IImmutableGeometry : IGeometry
{
}
