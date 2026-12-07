using System.Text.Json;
using Jega.Core;

namespace Jega.Core.Tests;

public class CadastreSearchTests
{
    private static readonly CadastreSearch.Ejerlav[] All =
    [
        new(2004851, "Skagen Bygrunde"), new(2004852, "Skagen Markjorder"), new(21453, "Taastrup-Valby By, Taastrup Nykirke"),
        new(22252, "Taastrup-Valby By, Rønnevang"), new(100, "Nørre Vium By, Nørre Vium"), new(200, "Nørre Vium By, Nørre Vium"),
    ];

    [Theory]
    [InlineData("225 Skagen Bygrunde", "225", "Skagen Bygrunde")]
    [InlineData("matr. 12a, Taastrup-Valby By", "12a", "Taastrup-Valby By")]
    [InlineData("Matr.nr. 5AØ Skagen Bygrunde.", "5aø", "Skagen Bygrunde")]
    [InlineData("matrikel 7000b skagen", "7000b", "skagen")]
    [InlineData("  225,   Skagen Bygrunde  ", "225", "Skagen Bygrunde")]
    [InlineData("matr. nr. 225 Skagen Bygrunde", "225", "Skagen Bygrunde")]
    [InlineData("matrikel nr. 12a Taastrup", "12a", "Taastrup")]
    [InlineData("matrikelnummer 225 Skagen", "225", "Skagen")]
    [InlineData("12 a Taastrup By", "12a", "Taastrup By")]   // the letter after a space is the number's
    [InlineData("matr. 12 A, Taastrup By", "12a", "Taastrup By")]
    [InlineData("1a Gl. Skagen By", "1a", "Gl. Skagen By")]
    // A street that starts with a number reads as a lot too: SearchAddress asks for the addresses as well.
    [InlineData("6. Eksempelvej 3, 1234 Testby", "6", "Eksempelvej 3, 1234 Testby")]
    public void A_number_and_an_ejerlav_are_read(string text, string number, string ejerlav) =>
        Assert.Equal(new CadastreSearch.Query(number, ejerlav), CadastreSearch.Parse(text));

    [Theory]
    [InlineData("matr. 225, Skagen Bygrunde", true)]
    [InlineData("matr. 3, Nørre Vium By, Nørre Vium (100)", true)]
    [InlineData("Skolegade 1, 7100 Vejle", false)]
    [InlineData("Matr. Allé 2, 8000 Aarhus C", false)]
    public void A_lot_s_text_is_told_from_an_address_s(string text, bool lot) =>
        Assert.Equal(lot, CadastreSearch.IsLot(text));

    [Theory]
    [InlineData("Skolegade 1, 7100 Vejle")]  // an address starts with its street
    [InlineData("225")]                       // no ejerlav
    [InlineData("225 7100")]                  // no letter in the ejerlav
    [InlineData("225abcd Skagen")]            // more than three letters: not a matrikelnummer
    [InlineData("")]
    public void An_address_or_half_a_lot_is_not_one(string text) =>
        Assert.Null(CadastreSearch.Parse(text));

    [Fact]
    public void The_ejerlav_as_typed_first_then_starting_with_it_then_with_every_word()
    {
        Assert.Equal(["Skagen Bygrunde"], CadastreSearch.Match(All, "skagen bygrunde").Select(e => e.Name));
        Assert.Equal(["Skagen Bygrunde", "Skagen Markjorder"], CadastreSearch.Match(All, "Skagen").Select(e => e.Name));
        // Hyphens, commas and case aside; every word, in any order.
        Assert.Equal(["Taastrup-Valby By, Rønnevang"], CadastreSearch.Match(All, "rønnevang taastrup valby").Select(e => e.Name));
        Assert.Empty(CadastreSearch.Match(All, "Esbjerg"));
        Assert.Empty(CadastreSearch.Match(All, " , "));
    }

    private static readonly CadastreSearch.Ejerlav[] Spelled =
    [
        new(1, "Århus Bygrunde"), new(2, "Gl. Skagen By"), new(3, "Sønder Omme By"), new(4, "Vestre Skerninge By"),
        new(5, "Nr. Vium By"), new(6, "Østre Hornum By"), new(7, "Ll. Skensved By"),
    ];

    [Theory]
    [InlineData("Aarhus Bygrunde", "Århus Bygrunde")]
    [InlineData("aarhus", "Århus Bygrunde")]
    [InlineData("Gammel Skagen", "Gl. Skagen By")]
    [InlineData("gl skagen by", "Gl. Skagen By")]
    [InlineData("Sdr. Omme", "Sønder Omme By")]
    [InlineData("Søndre Omme", "Sønder Omme By")]
    [InlineData("S. Omme", "Sønder Omme By")]
    [InlineData("Vr. Skerninge", "Vestre Skerninge By")]
    [InlineData("Vester Skerninge", "Vestre Skerninge By")]
    [InlineData("Nørre Vium", "Nr. Vium By")]
    [InlineData("N. Vium", "Nr. Vium By")]
    [InlineData("Ø. Hornum", "Østre Hornum By")]
    [InlineData("Lille Skensved", "Ll. Skensved By")]
    public void Aa_and_the_short_forms_find_the_ejerlav_either_way(string typed, string ejerlav) =>
        Assert.Equal([ejerlav], CadastreSearch.Match(Spelled, typed).Select(e => e.Name));

    [Theory]
    [InlineData("S", "s")]          // still typing "Skagen"
    [InlineData("S.", "sønder")]
    [InlineData("Ø. Hornum", "øster hornum")]
    [InlineData("Taastrup-Valby By", "taastrup valby by")]
    [InlineData("Århus", "aarhus")]
    public void A_lone_letter_is_a_short_form_only_with_its_period(string name, string key) =>
        Assert.Equal(key, CadastreSearch.Key(name));

    [Fact]
    public void Suggestions_with_the_code_only_when_two_ejerlav_share_the_name_and_ids_that_say_both()
    {
        var s = CadastreSearch.Suggestions(All, new CadastreSearch.Query("225", "Skagen"));
        Assert.Equal(["matr. 225, Skagen Bygrunde", "matr. 225, Skagen Markjorder"], s.Select(x => x.Text));
        Assert.Equal("matr:2004851:225", s[0].Id);
        Assert.Equal(["matr. 3, Nørre Vium By, Nørre Vium (100)", "matr. 3, Nørre Vium By, Nørre Vium (200)"],
            CadastreSearch.Suggestions(All, new CadastreSearch.Query("3", "Nørre Vium")).Select(x => x.Text));
    }

    [Theory]
    [InlineData("matr:2004851:225", 2004851L, "225")]
    [InlineData("matr:21453:12a", 21453L, "12a")]
    public void A_lot_s_id_read_back(string id, long code, string number) =>
        Assert.Equal((code, number), CadastreSearch.FromId(id));

    [Theory]
    [InlineData("0a3f509b-83b4-32b8-e044-0003ba298018")]  // an address's id
    [InlineData("matr:abc:225")]
    [InlineData("matr:2004851:")]
    public void An_address_s_id_is_not_a_lot_s(string id) =>
        Assert.Null(CadastreSearch.FromId(id));

    [Fact]
    public void Matriklen_s_nodes_each_code_once_as_number_or_text()
    {
        using var doc = JsonDocument.Parse("""
            [ { "ejerlavskode": 2004851, "ejerlavsnavn": "Skagen Bygrunde " }, { "ejerlavskode": "2004852", "ejerlavsnavn": "Skagen Markjorder" },
              { "ejerlavskode": 2004851, "ejerlavsnavn": "Skagen Bygrunde" }, { "ejerlavskode": null, "ejerlavsnavn": "Uden kode" },
              { "ejerlavskode": 5, "ejerlavsnavn": "" } ]
            """);
        Assert.Equal([new CadastreSearch.Ejerlav(2004851, "Skagen Bygrunde"), new CadastreSearch.Ejerlav(2004852, "Skagen Markjorder")],
            CadastreSearch.FromNodes(doc.RootElement.EnumerateArray()));
    }

    // One node with a code that is no whole number is left out, as one written so as text is: the list stands.
    [Fact]
    public void A_code_that_is_no_whole_number_is_left_out_not_the_list()
    {
        using var doc = JsonDocument.Parse("""
            [ { "ejerlavskode": 12.5, "ejerlavsnavn": "Halv" }, { "ejerlavskode": 1E2, "ejerlavsnavn": "Hundrede" },
              { "ejerlavskode": 1e400, "ejerlavsnavn": "Stor" }, { "ejerlavskode": 2004851, "ejerlavsnavn": "Skagen Bygrunde" } ]
            """);
        Assert.Equal([new CadastreSearch.Ejerlav(2004851, "Skagen Bygrunde")], CadastreSearch.FromNodes(doc.RootElement.EnumerateArray()));
    }
}
