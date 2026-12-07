using System.Globalization;
using System.Xml.Linq;

namespace Jega.Core;

/// <summary>A feature from the WFS: its rings or lines (2D, m) and its simple properties. A point feature (a manhole
/// cover) is a ring of one point, its level (3D) as the property "z" (m DVR90, invariant).</summary>
public sealed record Feature(List<List<PointM>> Rings, Dictionary<string, string> Props)
{
    /// <summary>A Jordstykke's matrikelnummer ("12a"); "" without one.</summary>
    public string LotNumber => Props.GetValueOrDefault("matrikelnummer", "");

    /// <summary>A Jordstykke's registreretAreal (m², Matriklen's legal figure); null when it isn't a finite number.</summary>
    public double? RegisteredAreaM2 =>
        double.TryParse(Props.GetValueOrDefault("registreretAreal"), NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
            && double.IsFinite(a) ? a : null;

    /// <summary>A GeoDanmark building's BBRUUID; null without one.</summary>
    public string? BbrUuid => Props.GetValueOrDefault("BBRUUID") is { Length: > 0 } u ? u : null;

    /// <summary>id.lokalId; null without one.</summary>
    public string? LokalId => Props.GetValueOrDefault("id.lokalId") is { Length: > 0 } id ? id : null;
}

/// <summary>The WFS's answer, GML 3.2, read into features.</summary>
public static class Gml
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>GML 3.2 members → features.</summary>
    public static List<Feature> Read(string gml) => Read(XDocument.Parse(gml));

    /// <inheritdoc cref="Read(string)"/>
    public static List<Feature> Read(XDocument gml)
    {
        var features = new List<Feature>();
        static bool IsPos(XElement e) => e.Name.LocalName is "posList" or "pos";
        // Several queries in one call answer with a collection per query inside the outer one: only their features count.
        foreach (var f in gml.Descendants().Where(e => e.Name.LocalName == "member").SelectMany(e => e.Elements())
                     .Where(e => !IsCollection(e)))
        {
            var props = f.Elements().Where(c => !c.Descendants().Any(IsPos))
                .GroupBy(c => c.Name.LocalName).ToDictionary(g => g.Key, g => g.First().Value.Trim());
            var rings = new List<List<PointM>>();
            foreach (var pl in f.Descendants().Where(IsPos))
            {
                var dim = pl.AncestorsAndSelf().Select(a => (string?)a.Attribute("srsDimension")).FirstOrDefault(a => a is not null) is { } d ? int.Parse(d, Inv) : 2;
                var v = pl.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(s => double.Parse(s, Inv)).ToArray();
                var pts = new List<PointM>();
                for (var i = 0; i + 1 < v.Length; i += dim)
                {
                    pts.Add(new PointM(v[i], v[i + 1]));
                }
                rings.Add(pts);
                // A point's level (a cover's, a grate's), kept as a property: Rings stay 2D.
                if (pl.Name.LocalName == "pos" && dim >= 3 && v.Length >= 3)
                {
                    props["z"] = v[2].ToString("0.###", Inv);
                }
            }
            if (rings.Count > 0)
            {
                features.Add(new Feature(rings, props));
            }
        }
        return features;
    }

    /// <summary>What the WFS says it found and gave, per query (null: absent or "unknown"); a cut answer gives fewer than
    /// it found.</summary>
    public static List<(long? Matched, long? Returned)> Collections(XDocument gml)
    {
        // Several queries in one call: the outer collection's numbers count the empty inner ones too, so only the
        // inner ones tell whether a query was cut short.
        var all = gml.Descendants().Where(IsCollection).ToList();
        var inner = all.Where(c => c.Ancestors().Any(IsCollection)).ToList();
        return [.. (inner.Count > 0 ? inner : all).Select(c => (Count(c, "numberMatched"), Count(c, "numberReturned")))];
    }

    private static bool IsCollection(XElement e) => e.Name.LocalName == "FeatureCollection";

    private static long? Count(XElement collection, string attribute) =>
        long.TryParse((string?)collection.Attribute(attribute), NumberStyles.None, Inv, out var n) ? n : null;
}
