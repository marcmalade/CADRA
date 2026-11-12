namespace Cadra.Core;

/// <summary>CADRA extension API v1. Four finite float channels per pixel, row-major, unassociated alpha, linear sRGB.</summary>
public interface ICadraFilterV1
{
    void Apply(Span<float> rgba, int width, int height, IReadOnlyDictionary<string, double> parameters);
}
