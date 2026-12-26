namespace Mvlc.Models;

public static class LayoutPresets
{
    public static readonly IReadOnlyList<LayoutDefinition> All = Build();

    public static LayoutDefinition Get(string? id)
    {
        if (!string.IsNullOrEmpty(id))
        {
            foreach (var l in All)
                if (string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase))
                    return l;
        }
        return All.First(l => l.Id == "4h");
    }

    private static LayoutCell P(int r, int c, int rs = 1, int cs = 1) =>
        new() { Row = r, Col = c, RowSpan = rs, ColSpan = cs, Kind = CellKind.Portrait };

    private static LayoutCell L(int r, int c, int rs = 1, int cs = 1) =>
        new() { Row = r, Col = c, RowSpan = rs, ColSpan = cs, Kind = CellKind.Landscape };

    private static LayoutCell[] Grid(int rows, int cols, bool landscape)
    {
        var cells = new List<LayoutCell>();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                cells.Add(landscape ? L(r, c) : P(r, c));
        return cells.ToArray();
    }

    private static double[] Ones(int n) => Enumerable.Repeat(1.0, n).ToArray();

    private static List<LayoutDefinition> Build()
    {
        var list = new List<LayoutDefinition>();

        list.Add(new LayoutDefinition
        {
            Id = "1",
            Name = "单屏",
            Description = "1 屏 · 不分屏",
            ColWeights = Ones(1),
            RowWeights = Ones(1),
            Cells = new[] { L(0, 0) }
        });

        // ===== 竖屏优先 =====
        list.Add(new LayoutDefinition
        {
            Id = "3v",
            Name = "3 竖屏",
            Description = "1 行 × 3 列 · 每格约 9:16",
            ColWeights = Ones(3),
            RowWeights = Ones(1),
            Cells = Grid(1, 3, false)
        });

        list.Add(new LayoutDefinition
        {
            Id = "4v",
            Name = "4 竖屏",
            Description = "1 行 × 4 列 · 每格约 4:9",
            ColWeights = Ones(4),
            RowWeights = Ones(1),
            Cells = Grid(1, 4, false)
        });

        list.Add(new LayoutDefinition
        {
            Id = "5v",
            Name = "5 竖屏",
            Description = "1 行 × 5 列 · 每格约 3.2:9",
            ColWeights = Ones(5),
            RowWeights = Ones(1),
            Cells = Grid(1, 5, false)
        });

        list.Add(new LayoutDefinition
        {
            Id = "8v",
            Name = "8 竖屏",
            Description = "2 行 × 4 列 · 上下各 4 屏",
            ColWeights = Ones(4),
            RowWeights = Ones(2),
            Cells = Grid(2, 4, false)
        });

        // ===== 横屏 =====
        list.Add(new LayoutDefinition
        {
            Id = "4h",
            Name = "4 横屏",
            Description = "2 行 × 2 列 · 每格 16:9",
            ColWeights = Ones(2),
            RowWeights = Ones(2),
            Cells = Grid(2, 2, true)
        });

        list.Add(new LayoutDefinition
        {
            Id = "6h",
            Name = "6 横屏",
            Description = "3 行 × 2 列 · 左 3 个 右 3 个",
            ColWeights = Ones(2),
            RowWeights = Ones(3),
            Cells = Grid(3, 2, true)
        });

        list.Add(new LayoutDefinition
        {
            Id = "9h",
            Name = "9 横屏",
            Description = "3 行 × 3 列 · 左中右各 3 层",
            ColWeights = Ones(3),
            RowWeights = Ones(3),
            Cells = Grid(3, 3, true)
        });

        list.Add(new LayoutDefinition
        {
            Id = "12h",
            Name = "12 横屏",
            Description = "3 行 × 4 列 · 3 层每层 4 屏",
            ColWeights = Ones(4),
            RowWeights = Ones(3),
            Cells = Grid(3, 4, true)
        });

        // ===== 混合 =====
        list.Add(new LayoutDefinition
        {
            Id = "4v2h",
            Name = "4 竖屏双层 + 2 横屏",
            Description = "左半 2×2 竖屏 + 右半上下 2 横屏 · 共 6 格",
            ColWeights = new double[] { 1, 1, 2 },
            RowWeights = new double[] { 1, 1 },
            Cells = new[]
            {
                P(0, 0), P(0, 1), P(1, 0), P(1, 1),
                L(0, 2), L(1, 2)
            }
        });

        list.Add(new LayoutDefinition
        {
            Id = "2v2h",
            Name = "2 竖屏 + 2 横屏",
            Description = "左半 2 竖屏并排 + 右半上下 2 横屏 · 共 4 格",
            ColWeights = new double[] { 1, 1, 2 },
            RowWeights = new double[] { 1, 1 },
            Cells = new[]
            {
                P(0, 0, 2, 1), P(0, 1, 2, 1),
                L(0, 2), L(1, 2)
            }
        });

        return list;
    }
}
