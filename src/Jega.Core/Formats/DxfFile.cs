using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Layer = Jega.Core.SiteplanLayers;

namespace Jega.Core;

internal static class DxfFile
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // The drawing's metres as the file's mm from its 0,0 ($origin; 0 for a length).
    public static double Mm(double v, double origin) => (v - origin) * 1000;

    // Every table AutoCAD writes in R12: Revit's import fails on one with only LTYPE and LAYER ("An internal error has
    // occurred"). $dash: the setback line's dash and gap (m). $hidden: not in the layer table either, so Revit lists no
    // empty layer of them in Visibility/Graphics.
    public static string Write(List<(List<PointM> Pts, string Layer, bool Closed)> lines, List<(double X, double Y, double H, string S, string Layer, double Rot, bool Left)> texts,
        double ox, double oy, (double Dash, double Gap) dash, IReadOnlySet<string> hidden)
    {
        static string F(double v) => v.ToString("0.000", Inv);
        string X(double v) => F(Mm(v, ox));
        string Y(double v) => F(Mm(v, oy));

        var e = new List<string>();
        foreach (var (pts, layer, closed) in lines)
        {
            e.Add($"0\nPOLYLINE\n8\n{layer}\n66\n1\n70\n{(closed ? 1 : 0)}\n10\n0.0\n20\n0.0\n30\n0.0");
            e.AddRange(pts.Select(p => $"0\nVERTEX\n8\n{layer}\n10\n{X(p.X)}\n20\n{Y(p.Y)}\n30\n0.0"));
            e.Add($"0\nSEQEND\n8\n{layer}");
        }
        foreach (var (tx, ty, h, s, layer, rot, left) in texts)
        {
            // R12 is not UTF-8: æøå as \U+ escapes, which AutoCAD and most readers understand. Aligned on the point
            // (11/21): centred (72 = 1) or from the left (72 = 0), vertically in the middle (73 = 2).
            var text = Regex.Replace(s, @"[^\x20-\x7E]", m => $"\\U+{(int)m.Value[0]:X4}");
            e.Add($"0\nTEXT\n8\n{layer}\n10\n{X(tx)}\n20\n{Y(ty)}\n30\n0.0\n40\n{F(Mm(h, 0))}\n1\n{text}\n50\n{rot.ToString("0.00", Inv)}\n72\n{(left ? 0 : 1)}\n73\n2\n11\n{X(tx)}\n21\n{Y(ty)}\n31\n0.0");
        }

        var all = lines.SelectMany(l => l.Pts).Concat(texts.Select(t => new PointM(t.X, t.Y))).ToList();
        var (minX, minY) = (Mm(all.Min(p => p.X), ox), Mm(all.Min(p => p.Y), oy));
        var (maxX, maxY) = (Mm(all.Max(p => p.X), ox), Mm(all.Max(p => p.Y), oy));
        string Xy(int c, double x, double y) => $"1{c}\n{F(x)}\n2{c}\n{F(y)}";
        string Var(string name, string value) => $"9\n${name}\n{value}\n";
        var header = Var("ACADVER", "1\nAC1009") + Var("DWGCODEPAGE", "3\nANSI_1252")
            + Var("INSBASE", Xy(0, 0, 0) + "\n30\n0.000") + Var("EXTMIN", Xy(0, minX, minY) + "\n30\n0.000") + Var("EXTMAX", Xy(0, maxX, maxY) + "\n30\n0.000")
            + Var("LIMMIN", Xy(0, minX, minY)) + Var("LIMMAX", Xy(0, maxX, maxY))
            + Var("CLAYER", "8\n0") + Var("TEXTSTYLE", "7\nSTANDARD") + Var("CELTYPE", "6\nBYLAYER");

        static string Table(string name, IReadOnlyCollection<string> entries) =>
            $"0\nTABLE\n2\n{name}\n70\n{entries.Count}\n" + string.Concat(entries.Select(x => $"0\n{name}\n{x}\n")) + "0\nENDTAB\n";
        // Opens zoomed to the drawing: the active viewport centred on it, a little taller than it.
        var (width, height) = (Math.Max(maxX - minX, 1), Math.Max(maxY - minY, 1));
        var vport = $"2\n*ACTIVE\n70\n0\n{Xy(0, 0, 0)}\n{Xy(1, 1, 1)}\n{Xy(2, (minX + maxX) / 2, (minY + maxY) / 2)}\n{Xy(3, 0, 0)}\n{Xy(4, 1, 1)}\n"
            + $"{Xy(5, 0, 0)}\n16\n0.0\n26\n0.0\n36\n1.0\n17\n0.0\n27\n0.0\n37\n0.0\n"
            + $"40\n{F(Math.Max(height, width / 1.5) * 1.1)}\n41\n1.5\n42\n50.0\n43\n0.0\n44\n0.0\n50\n0.0\n51\n0.0\n"
            + "71\n0\n72\n100\n73\n1\n74\n3\n75\n0\n76\n0\n77\n0\n78\n0";
        var (dashMm, gapMm) = (dash.Dash * 1000, dash.Gap * 1000);
        string[] ltypes =
        [
            "2\nCONTINUOUS\n70\n0\n3\nSolid line\n72\n65\n73\n0\n40\n0.0",
            $"2\nDASHED\n70\n0\n3\n__ __ __\n72\n65\n73\n2\n40\n{F(dashMm + gapMm)}\n49\n{F(dashMm)}\n49\n{F(-gapMm)}",
        ];
        var layers = Config.Current.Siteplan.Layers.Where(l => !hidden.Contains(l.Name)).Prepend(new DxfLayer("0", 7))
            .Select(l => $"2\n{l.Name}\n70\n0\n62\n{l.Colour}\n6\n{(l.Name == Layer.Setback ? "DASHED" : "CONTINUOUS")}").ToList();
        var style = "2\nSTANDARD\n70\n0\n40\n0.0\n41\n1.0\n50\n0.0\n71\n0\n42\n2.5\n3\ntxt\n4\n";

        return new StringBuilder()
            .Append($"0\nSECTION\n2\nHEADER\n{header}0\nENDSEC\n")
            .Append("0\nSECTION\n2\nTABLES\n").Append(Table("VPORT", [vport])).Append(Table("LTYPE", ltypes)).Append(Table("LAYER", layers))
            .Append(Table("STYLE", [style])).Append(Table("VIEW", [])).Append(Table("UCS", [])).Append(Table("APPID", ["2\nACAD\n70\n0"])).Append("0\nENDSEC\n")
            .Append("0\nSECTION\n2\nBLOCKS\n0\nENDSEC\n")
            .Append("0\nSECTION\n2\nENTITIES\n").Append(string.Join("\n", e)).Append("\n0\nENDSEC\n0\nEOF\n")
            .ToString();
    }
}
