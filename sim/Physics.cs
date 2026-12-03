namespace SpiderCore;

public struct Contacts
{
    public bool Floor, Ceiling, Left, Right;
    public readonly bool Any => Floor || Ceiling || Left || Right;
}

// Axis-separated box-vs-tilemap movement. Bodies are boxes centered on Pos with half
// extents (hw, hh). Movement is split into <= 4 px substeps so nothing tunnels through a
// 16 px tile, X resolved before Y each substep.
public static class Physics
{
    private static readonly Fx MaxSubstep = Fx.FromInt(4);
    private static readonly Fx Epsilon = new(1);

    public static Contacts Move(Level lvl, ref V2 pos, ref V2 vel, Fx hw, Fx hh, bool platforms = true)
    {
        var c = new Contacts();
        Fx biggest = Fx.Max(Fx.Abs(vel.X), Fx.Abs(vel.Y));
        int n = System.Math.Max(1, (biggest / MaxSubstep).ToInt() + 1);
        V2 step = vel / n;

        for (int i = 0; i < n; i++)
        {
            if (step.X.Raw != 0)
            {
                pos.X += step.X;
                if (step.X.Raw > 0)
                {
                    int col = Level.CellOf(pos.X + hw - Epsilon);
                    if (ColumnSolid(lvl, col, pos.Y - hh, pos.Y + hh))
                    {
                        pos.X = Fx.FromInt(col * Level.TileSize) - hw;
                        vel.X = Fx.Zero; step.X = Fx.Zero; c.Right = true;
                    }
                }
                else
                {
                    int col = Level.CellOf(pos.X - hw);
                    if (ColumnSolid(lvl, col, pos.Y - hh, pos.Y + hh))
                    {
                        pos.X = Fx.FromInt((col + 1) * Level.TileSize) + hw;
                        vel.X = Fx.Zero; step.X = Fx.Zero; c.Left = true;
                    }
                }
            }

            if (step.Y.Raw != 0)
            {
                Fx prevBottom = pos.Y + hh;
                pos.Y += step.Y;
                if (step.Y.Raw > 0)
                {
                    int row = Level.CellOf(pos.Y + hh - Epsilon);
                    Fx rowTop = Fx.FromInt(row * Level.TileSize);
                    bool land = RowSolid(lvl, row, pos.X - hw, pos.X + hw)
                        || (platforms && prevBottom <= rowTop && RowHas(lvl, row, pos.X - hw, pos.X + hw, Tile.Platform));
                    if (land)
                    {
                        pos.Y = rowTop - hh;
                        vel.Y = Fx.Zero; step.Y = Fx.Zero; c.Floor = true;
                    }
                }
                else
                {
                    int row = Level.CellOf(pos.Y - hh);
                    if (RowSolid(lvl, row, pos.X - hw, pos.X + hw))
                    {
                        pos.Y = Fx.FromInt((row + 1) * Level.TileSize) + hh;
                        vel.Y = Fx.Zero; step.Y = Fx.Zero; c.Ceiling = true;
                    }
                }
            }
        }

        Contacts p = Probe(lvl, pos, hw, hh, platforms);
        c.Floor |= p.Floor; c.Ceiling |= p.Ceiling; c.Left |= p.Left; c.Right |= p.Right;
        return c;
    }

    // What the box is flush against right now (touching, not overlapping).
    public static Contacts Probe(Level lvl, V2 pos, Fx hw, Fx hh, bool platforms = true)
    {
        Fx l = pos.X - hw, r = pos.X + hw, t = pos.Y - hh, b = pos.Y + hh;
        int floorRow = Level.CellOf(b);
        return new Contacts
        {
            Floor = RowSolid(lvl, floorRow, l, r)
                || (platforms && b == Fx.FromInt(floorRow * Level.TileSize) && RowHas(lvl, floorRow, l, r, Tile.Platform)),
            Ceiling = RowSolid(lvl, Level.CellOf(t - Epsilon), l, r),
            Left = ColumnSolid(lvl, Level.CellOf(l - Epsilon), t, b),
            Right = ColumnSolid(lvl, Level.CellOf(r), t, b),
        };
    }

    public static bool OnPlatform(Level lvl, V2 pos, Fx hw, Fx hh)
    {
        Fx b = pos.Y + hh;
        int row = Level.CellOf(b);
        return b == Fx.FromInt(row * Level.TileSize) && RowHas(lvl, row, pos.X - hw, pos.X + hw, Tile.Platform)
            && !RowSolid(lvl, row, pos.X - hw, pos.X + hw);
    }

    private static bool ColumnSolid(Level lvl, int col, Fx top, Fx bottom)
    {
        int r0 = Level.CellOf(top), r1 = Level.CellOf(bottom - Epsilon);
        for (int r = r0; r <= r1; r++) if (lvl.IsSolid(col, r)) return true;
        return false;
    }

    private static bool RowSolid(Level lvl, int row, Fx left, Fx right) => RowHas(lvl, row, left, right, Tile.Solid);

    private static bool RowHas(Level lvl, int row, Fx left, Fx right, Tile kind)
    {
        int c0 = Level.CellOf(left), c1 = Level.CellOf(right - Epsilon);
        for (int c = c0; c <= c1; c++) if (lvl.At(c, row) == kind) return true;
        return false;
    }

    public static bool BoxesOverlap(V2 a, Fx ahw, Fx ahh, V2 b, Fx bhw, Fx bhh) =>
        Fx.Abs(a.X - b.X) < ahw + bhw && Fx.Abs(a.Y - b.Y) < ahh + bhh;

    public static bool PointInBox(V2 p, V2 c, Fx hw, Fx hh) =>
        Fx.Abs(p.X - c.X) < hw && Fx.Abs(p.Y - c.Y) < hh;
}
