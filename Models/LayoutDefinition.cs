namespace Mvlc.Models;

public enum CellKind
{
    Any,
    Portrait,
    Landscape
}

public sealed class LayoutCell
{
    public int Row { get; init; }
    public int Col { get; init; }
    public int RowSpan { get; init; } = 1;
    public int ColSpan { get; init; } = 1;
    public CellKind Kind { get; init; } = CellKind.Any;
}

public sealed class LayoutDefinition
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public double[] ColWeights { get; init; } = Array.Empty<double>();
    public double[] RowWeights { get; init; } = Array.Empty<double>();
    public LayoutCell[] Cells { get; init; } = Array.Empty<LayoutCell>();

    public int CellCount => Cells.Length;
    public int RowCount => RowWeights.Length;
    public int ColCount => ColWeights.Length;
}
