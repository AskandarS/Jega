using System.Globalization;
using System.Runtime.CompilerServices;
using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

// A lot without an address (CadastreSearch): Matriklen's ejerlav, and a lot by its number in one.
internal sealed class CadastreLookup(Datafordeler registers, WfsClient wfs, ServiceHttp network)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Matriklen's ejerlav (thousands, several pages), fetched once a session per network, as the name can only be
    // matched among them all: every fetcher in Revit shares one, a test's made-up network keeps its own. A fetch that
    // failed or was cancelled is tried again the next time.
    private static readonly ConditionalWeakTable<ServiceHttp, Task<List<CadastreSearch.Ejerlav>>> Ejerlav = new();

    private Task<List<CadastreSearch.Ejerlav>> AllEjerlav()
    {
        lock (Ejerlav)
        {
            if (!Ejerlav.TryGetValue(network, out var kept) || kept.IsFaulted || kept.IsCanceled)
            {
                // Not the caller's token: the list is the session's, a search given up shouldn't throw it away.
                kept = LoadEjerlav();
                Ejerlav.AddOrUpdate(network, kept);
            }
            return kept;
        }
    }

    public async Task<List<CadastreSearch.Ejerlav>> LoadEjerlav()
    {
        var at = Datafordeler.Now();
        var nodes = await Datafordeler.Pages(registers.Query, Sources.Mat, "MAT_Ejerlav", paging => $"{paging}, {at}",
            Sources.MatEjerlavFields, Strings.Fetch_Ejerlav, Sources.PageSize, CancellationToken.None);
        return CadastreSearch.FromNodes(nodes);
    }

    // The address field's suggestions for a matrikelnummer and an ejerlav (CadastreSearch.Suggestions).
    public async Task<List<AddressSearch.Suggestion>> Search(CadastreSearch.Query query, CancellationToken ct) =>
        CadastreSearch.Suggestions(await AllEjerlav().WaitAsync(ct), query);

    // A lot by its number in an ejerlav: its text and a point inside it (SiteFetcher.CadastrePoint).
    public async Task<(string Text, double X, double Y)> Point(long code, string number, CancellationToken ct)
    {
        var ejerlav = (await AllEjerlav().WaitAsync(ct)).FirstOrDefault(e => e.Code == code) ?? new CadastreSearch.Ejerlav(code, code.ToString(Inv));
        var filter = "<fes:Filter xmlns:fes=\"http://www.opengis.net/fes/2.0\"><fes:And>"
            + $"<fes:PropertyIsEqualTo><fes:ValueReference>matrikelnummer</fes:ValueReference><fes:Literal>{System.Security.SecurityElement.Escape(number)}</fes:Literal></fes:PropertyIsEqualTo>"
            + string.Create(Inv, $"<fes:PropertyIsEqualTo><fes:ValueReference>ejerlavskode</fes:ValueReference><fes:Literal>{code}</fes:Literal></fes:PropertyIsEqualTo>")
            + "</fes:And></fes:Filter>";
        var lots = (await wfs.ByFilter(Sources.Lots, filter, Strings.Fetch_CadastreLookup, ct))
            .Where(f => f.Rings.Count > 0 && f.Rings[0].Count > 2).ToList();
        if (lots.Count == 0)
        {
            throw new FetchException(Fill(Strings.Fetch_NoParcel, number, ejerlav.Name));
        }
        var (x, y) = Geometry.LotCentre(lots[0].Rings[0]);
        return (CadastreSearch.Text(number, ejerlav), x, y);
    }
}
