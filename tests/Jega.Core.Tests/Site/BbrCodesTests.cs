using System.Globalization;
using Jega.Core;

namespace Jega.Core.Tests;

public class BbrCodesTests
{
    private static readonly CultureInfo Danish = CultureInfo.GetCultureInfo("da-DK");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void Use_code_from_the_full_list()
    {
        Assert.Equal("Bygning til detailhandel", BbrCodes.Text(BbrCodes.Use, 322, Danish));
        Assert.Equal("Museum", BbrCodes.Text(BbrCodes.Use, 412, Danish));
    }

    [Fact]
    public void Listing_code_7_written_out_not_som_6_men()
    {
        Assert.Equal("Bygningen og dens umiddelbare omgivelser fredet iht. bygningsfredningsloven, med tinglyst bevaringsdeklaration",
            BbrCodes.Text(BbrCodes.Listed, 7, Danish));
        Assert.Equal("Bygningen fredet iht. bygningsfredningsloven, med tinglyste bevaringsbestemmelser jf. lovens §15",
            BbrCodes.Text(BbrCodes.Listed, 2, Danish));
    }

    [Fact]
    public void The_fields_of_the_mails_details_line()
    {
        IEnumerable<string?> expected = ["Bindingsværk", "Tegl", "Fjernvarme/blokvarme", "Bygningen indeholder hems", "Asbestholdigt tagdækningsmateriale", "Bygningen bevaringsværdig"];
        IEnumerable<string?> actual = [BbrCodes.Text(BbrCodes.Wall, 4, Danish), BbrCodes.Text(BbrCodes.Roof, 5, Danish), BbrCodes.Text(BbrCodes.Heating, 1, Danish),
            BbrCodes.Text(BbrCodes.DeviatingFloors, 11, Danish), BbrCodes.Text(BbrCodes.Asbestos, 2, Danish), BbrCodes.Text(BbrCodes.Listed, 8, Danish)];
        Assert.Equal(expected, actual);
        Assert.Equal("Naturgas", BbrCodes.Text(BbrCodes.Fuel, 7, Danish));
    }

    [Fact]
    public void English_is_the_Danish_text_with_its_code_until_translated()
    {
        Assert.Equal("Museum (code 412)", BbrCodes.Text(BbrCodes.Use, 412, English));
        Assert.Equal("Tegl (code 5)", BbrCodes.Text(BbrCodes.Roof, 5, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_code_or_list_not_there_has_no_text()
    {
        Assert.Null(BbrCodes.Text(BbrCodes.Use, 998, Danish));
        Assert.Null(BbrCodes.Text(BbrCodes.Use, 998, English));
        Assert.Null(BbrCodes.Text("byg999", 1, Danish));
        Assert.Null(BbrCodes.Text(BbrCodes.Wall, 7, Danish));
        Assert.Equal("Træ", BbrCodes.Text(BbrCodes.Wall, 5, Danish));
    }

    [Fact]
    public void A_retired_use_code_older_buildings_still_have_has_its_text()
    {
        // Tivoli's restaurants and Københavns Hovedbanegård's offices have them in BBR.
        Assert.Equal("Bygning til hotel, restaurant, vaskeri, frisør og anden servicevirksomhed", BbrCodes.Text(BbrCodes.Use, 330, Danish));
        Assert.Equal("Bygning til kontor, handel, lager, herunder offentlig administration", BbrCodes.Text(BbrCodes.Use, 320, Danish));
    }

    [Fact]
    public void Every_list_as_long_as_BBR_s()
    {
        // The use codes: BBR's 89 in use and the 16 retired ones older buildings still have.
        Assert.Equal(new Dictionary<string, int>
        {
            [BbrCodes.Use] = 105, [BbrCodes.Wall] = 12, [BbrCodes.Roof] = 12, [BbrCodes.Asbestos] = 5,
            [BbrCodes.DeviatingFloors] = 5, [BbrCodes.Heating] = 9, [BbrCodes.Fuel] = 7, [BbrCodes.Listed] = 9,
            // As teknik.bbr.dk lists them.
            [BbrCodes.WaterSupply] = 7, [BbrCodes.Drainage] = 56, [BbrCodes.Owner] = 11,
        }, BbrCodes.Lists.ToDictionary(l => l.Key, l => l.Value.Count));
    }

    [Fact]
    public void Public_drainage_codes_are_all_in_the_list_and_nedsivning_is_not_one()
    {
        Assert.All(BbrCodes.PublicDrainage, d => Assert.True(BbrCodes.Lists[BbrCodes.Drainage].ContainsKey(d)));
        Assert.DoesNotContain(30, BbrCodes.PublicDrainage);
        Assert.DoesNotContain(20, BbrCodes.PublicDrainage);
        Assert.Contains(10, BbrCodes.PublicDrainage);
    }
}
