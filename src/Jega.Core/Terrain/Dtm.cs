using Jega.Core.Resources;

namespace Jega.Core;

/// <summary>The height model's grid: top left corner, cell size, size, elevations row by row from the top.</summary>
public sealed record Dtm(double X0, double Y0, double Dx, double Dy, int W, int H, float[] Z)
{
    /// <summary>The part of the grid inside $box (on its cells, as HeightCells.Snap gives them at the same spacing).</summary>
    public Dtm Crop((double X1, double Y1, double X2, double Y2) box)
    {
        var (i0, j0) = ((int)Math.Round((box.X1 - X0) / Dx), (int)Math.Round((Y0 - box.Y2) / Dy));
        var (w, h) = (HeightCells.Count(box.X2 - box.X1, Dx), HeightCells.Count(box.Y2 - box.Y1, Dy));
        if (i0 < 0 || j0 < 0 || i0 + w > W || j0 + h > H)
        {
            throw new ArgumentOutOfRangeException(nameof(box), $"The box ({w} × {h} cells at {i0}, {j0}) isn't inside the grid ({W} × {H}).");
        }
        var z = new float[(long)w * h];
        for (var r = 0; r < h; r++)
        {
            Array.Copy(Z, (long)(j0 + r) * W + i0, z, (long)r * w, w);
        }
        return new Dtm(X0 + i0 * Dx, Y0 - j0 * Dy, Dx, Dy, w, h, z);
    }

    /// <summary>Copies a part's cells into the whole grid $z ($w wide, rows from the top), its top left cell at (pi, pj).</summary>
    public static void Place(float[] z, int w, Dtm part, int pi, int pj)
    {
        for (var r = 0; r < part.H; r++)
        {
            Array.Copy(part.Z, (long)r * part.W, z, (long)(pj + r) * w + pi, part.W);
        }
    }

    /// <summary>
    /// The height model's grid back from a stored terrain, whose 0,0 is ($x, $y; UTM32, m), for the site plan's spot
    /// elevations when it is drawn from the model.
    /// </summary>
    public static Dtm FromGrid(TerrainGrid grid, double x, double y)
    {
        var cell = grid.Step / 1000;
        var z = new float[grid.Nx * grid.Ny];
        for (var row = 0; row < grid.Ny; row++)
        {
            for (var i = 0; i < grid.Nx; i++)
            {
                z[row * grid.Nx + i] = (float)(grid[i, grid.Ny - 1 - row] / 1000);  // Dtm's rows run from the north
            }
        }
        return new Dtm(x + grid.X0 / 1000 - cell / 2, y + grid.MaxY / 1000 + cell / 2, cell, cell, grid.Nx, grid.Ny, z);
    }

    /// <summary>The terrain elevation (m DVR90) at a point, between the four nearest cells; null outside or on no-data.</summary>
    public double? Elevation(double x, double y)
    {
        // Cell centres sit half a cell in from the top left corner.
        var fx = (x - X0) / Dx - 0.5;
        var fy = (Y0 - y) / Dy - 0.5;
        var (i, j) = ((int)Math.Floor(fx), (int)Math.Floor(fy));
        if (i < 0 || j < 0 || i + 1 >= W || j + 1 >= H)
        {
            return null;
        }
        var (tx, ty) = (fx - i, fy - j);
        double At(int a, int b) => Z[b * W + a];
        double[] v = [At(i, j), At(i + 1, j), At(i, j + 1), At(i + 1, j + 1)];
        if (!v.All(HeightCells.Valid))
        {
            return null;
        }
        return (v[0] * (1 - tx) + v[1] * tx) * (1 - ty) + (v[2] * (1 - tx) + v[3] * tx) * ty;
    }

    /// <summary>
    /// The terrain as Jega's CSV: one line per cell centre, "X,Y,Z" in mm, X/Y from ($ox, $oy), the project's origin
    /// or the address point, Z DVR90, rows from the south, each from the west. A hole in the data fails: Core needs a whole grid.
    /// </summary>
    public string TerrainCsv(double ox, double oy)
    {
        var sb = new System.Text.StringBuilder();
        for (var j = H - 1; j >= 0; j--)  // the rows run from the top, so the last one is the southernmost
        {
            for (var i = 0; i < W; i++)
            {
                double z = Z[j * W + i];
                if (!HeightCells.Valid(z))
                {
                    throw new FetchException(Strings.Fetch_Hole);
                }
                var (x, y) = HeightCells.Centre(this, i, j);
                TerrainGrid.Line(sb, (x - ox) * 1000, (y - oy) * 1000, z * 1000);
            }
        }
        return sb.ToString();
    }
}
