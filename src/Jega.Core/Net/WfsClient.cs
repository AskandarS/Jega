using System.Globalization;
using System.Xml.Linq;
using Jega.Core.Resources;
using static Jega.Core.FetchException;
using static Jega.Core.Texts;

namespace Jega.Core;

// Datafordeleren's WFS (Matriklen, GeoDanmark): the layers Jega draws (Sources), over a box (UTM32, m), with the user's key.
internal sealed class WfsClient(string key, ServiceHttp http)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // The lot (cadastral parcel) the point lies on, its outline.
    public async Task<List<PointM>> Lot(double x, double y, CancellationToken ct = default) =>
        (await LotAt(x, y, ct))?.Rings[0] ?? throw new FetchException(Strings.Fetch_NoLot);

    // The id (id.lokalId) of the Jordstykke the point lies on; null when none.
    public async Task<string?> ParcelAt(double x, double y, CancellationToken ct = default) =>
        (await LotAt(x, y, ct))?.LokalId;

    // The Jordstykke the point lies on; null when none. A small box round the point is asked for, as the service
    // gives every parcel that touches it.
    public async Task<Feature?> LotAt(double x, double y, CancellationToken ct = default)
    {
        if (key.Length == 0)
        {
            throw new FetchException(Strings.Fetch_NoKey);
        }
        return At(await Get(Sources.Lots, (x - 2, y - 2, x + 2, y + 2), ct), x, y);
    }

    // The first of $features the point lies in (its rings: the outline and the holes).
    public static Feature? At(IEnumerable<Feature> features, double x, double y) =>
        features.FirstOrDefault(f => Geometry.Inside(f.Rings, x, y));

    // The layer's features touching the box.
    public Task<List<Feature>> Get(WfsLayer layer, (double X1, double Y1, double X2, double Y2) box, CancellationToken ct = default)
    {
        var bbox = string.Create(Inv, $"{box.X1:F2},{box.Y1:F2},{box.X2:F2},{box.Y2:F2},urn:ogc:def:crs:EPSG::25832");
        return Query(layer, $"bbox={Esc(bbox)}", Fill(Strings.Fetch_MapData, layer.Name), ct);
    }

    // The tests ask by the layer's name.
    public Task<List<Feature>> Get(string layer, (double X1, double Y1, double X2, double Y2) box, CancellationToken ct = default) =>
        Get(Sources.WfsLayers.Single(l => l.Name == layer), box, ct);

    // The layer's features that $filter (FES 2.0 XML) picks; $what names the call in messages.
    public Task<List<Feature>> ByFilter(WfsLayer layer, string filter, string what, CancellationToken ct = default) =>
        Query(layer, $"FILTER={Esc(filter)}", what, ct);

    private async Task<List<Feature>> Query(WfsLayer layer, string query, string what, CancellationToken ct)
    {
        var body = await http.Get($"{Sources.WfsUrl}{layer.Service}/1.0.0/WFS?service=WFS&version=2.0.0&request=GetFeature&typeNames={Esc(layer.Types)}" +
                                  $"&{query}&apiKey={Esc(key)}", what, ct);
        var gml = System.Text.Encoding.UTF8.GetString(body);
        if (!gml.Contains("FeatureCollection"))
        {
            throw FetchException.Advised(Fill(Strings.Fetch_NotMapData, what), what: what);
        }
        var doc = Guard(what, () => XDocument.Parse(gml));
        // The service answers at most 30,000 features a call (far more than a lot's surroundings): should it ever cut
        // the answer short, say so rather than draw a plan with buildings missing.
        if (Gml.Collections(doc).FirstOrDefault(c => c.Returned < c.Matched) is { Matched: { } matched, Returned: { } returned })
        {
            throw FetchException.Advised(Fill(Strings.Fetch_FeaturesCut, what, returned, matched), what: what);
        }
        return Guard(what, () => Gml.Read(doc));
    }

    private static string Esc(string s) => Uri.EscapeDataString(s);
}
