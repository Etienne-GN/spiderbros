namespace SpiderCore;

public enum Tile : byte { Empty, Solid, Spikes, Platform }

public enum SpawnKind : byte { Ant, Wasp, Turret, Blaster, Saber, Shotgun, Checkpoint, Goal, Portal }

public readonly record struct Spawn(SpawnKind Kind, int Col, int Row);

// A level is a plain-text grid (one char per 16 px tile) -- easy to author by hand and
// identical on every peer. Legend:
//   #  solid ground        ^  spikes            -  one-way platform (jump up through)
//   1-4  player starts (versus uses all four; story/parkour use 1 and 2)
//   E  wave-mode enemy portal
//   a  ant (walker)        w  wasp (flyer)      t  turret
//   B  blaster crate       S  laser-saber crate H  shotgun crate
//   C  checkpoint          G  goal web
public sealed class Level
{
    public const int TileSize = 16;
    public static readonly Fx TileFx = Fx.FromInt(TileSize);

    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    private readonly V2[] _starts = new V2[4];
    public V2 Start(int i) => _starts[i & 3];
    public IReadOnlyList<Spawn> Spawns { get; }

    private readonly Tile[] _tiles;

    public Level(string name, string[] rows)
    {
        Name = name;
        Height = rows.Length;
        Width = rows.Max(r => r.Length);
        _tiles = new Tile[Width * Height];
        var spawns = new List<Spawn>();
        var starts = new V2?[4];

        for (int r = 0; r < Height; r++)
        {
            string row = rows[r];
            for (int c = 0; c < Width; c++)
            {
                char ch = c < row.Length ? row[c] : ' ';
                Tile t = Tile.Empty;
                switch (ch)
                {
                    case '#': t = Tile.Solid; break;
                    case '^': t = Tile.Spikes; break;
                    case '-': t = Tile.Platform; break;
                    case >= '1' and <= '4': starts[ch - '1'] = CellCenter(c, r); break;
                    case 'E': spawns.Add(new(SpawnKind.Portal, c, r)); break;
                    case 'a': spawns.Add(new(SpawnKind.Ant, c, r)); break;
                    case 'w': spawns.Add(new(SpawnKind.Wasp, c, r)); break;
                    case 't': spawns.Add(new(SpawnKind.Turret, c, r)); break;
                    case 'B': spawns.Add(new(SpawnKind.Blaster, c, r)); break;
                    case 'S': spawns.Add(new(SpawnKind.Saber, c, r)); break;
                    case 'H': spawns.Add(new(SpawnKind.Shotgun, c, r)); break;
                    case 'C': spawns.Add(new(SpawnKind.Checkpoint, c, r)); break;
                    case 'G': spawns.Add(new(SpawnKind.Goal, c, r)); break;
                }
                _tiles[r * Width + c] = t;
            }
        }

        _starts[0] = starts[0] ?? CellCenter(2, Height - 3);
        for (int i = 1; i < 4; i++)
            _starts[i] = starts[i] ?? _starts[0] + V2.Of(TileSize * i, 0);
        Spawns = spawns;
    }

    public static V2 CellCenter(int c, int r) => V2.Of(c * TileSize + TileSize / 2, r * TileSize + TileSize / 2);

    public Fx PixelWidth => Fx.FromInt(Width * TileSize);
    public Fx PixelHeight => Fx.FromInt(Height * TileSize);

    // Outside the map: the left/right/top edges are walls, the bottom is a bottomless pit.
    public Tile At(int c, int r)
    {
        if (r >= Height) return Tile.Empty;
        if (c < 0 || c >= Width || r < 0) return Tile.Solid;
        return _tiles[r * Width + c];
    }

    public bool IsSolid(int c, int r) => At(c, r) == Tile.Solid;

    public static int CellOf(Fx px) => px.Raw >> (Fx.FractionBits + 4); // floor(px / 16)

    public bool PointSolid(V2 p) => IsSolid(CellOf(p.X), CellOf(p.Y));

    // Box given by min corner (inclusive) and max corner (exclusive).
    public bool BoxHits(Fx minX, Fx minY, Fx maxX, Fx maxY, Tile kind)
    {
        int c0 = CellOf(minX), c1 = CellOf(maxX - new Fx(1));
        int r0 = CellOf(minY), r1 = CellOf(maxY - new Fx(1));
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
                if (At(c, r) == kind) return true;
        return false;
    }

    // Line-of-sight by marching in 4 px steps (turrets, wasps).
    public bool LineClear(V2 a, V2 b)
    {
        V2 d = b - a;
        int steps = System.Math.Max(1, d.Length.ToInt() / 4);
        V2 step = d / steps;
        for (int i = 1; i < steps; i++)
        {
            V2 p = a + new V2(step.X * i, step.Y * i);
            if (PointSolid(p)) return false;
        }
        return true;
    }
}
