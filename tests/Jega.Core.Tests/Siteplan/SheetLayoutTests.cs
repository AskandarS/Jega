using System.Globalization;
using Jega.Core.Resources;

namespace Jega.Core.Tests;

// The site plan's sheet is cut into boxes before anything is drawn, so no note runs under the scale bar or the
// miniature again (T1-7): every variant a plan can give, and nothing overlaps.
public class SheetLayoutTests
{
    private static readonly string[] NoteKeys =
    [
        "Drawing_Title", "Drawing_OriginProject", "Drawing_Credit", "Drawing_Turned", "Drawing_TerrainLot",
        "Drawing_TerrainAddressInBuilding", "Drawing_NoteRoof", "Drawing_Buildings", "Drawing_NoteBuildingNumbers",
        "Drawing_NoteManholes", "Drawing_NoteAddresses", "Drawing_NoteVegetation", "Drawing_LotAreaInnerMany",
    ];

    // The notes as SiteplanDxf words them, in $language; the title 4 mm, the rest 2 mm, as drawn.
    private static List<SheetNote> Notes(string language, int count, string address)
    {
        var c = CultureInfo.GetCultureInfo(language);
        object[] values = [address, "595.128,914", "6.399.156,176", "12,34", "2,07", "+1,4", "7b, 7c og 7d", "1.234"];
        return [.. NoteKeys.Take(count).Select((key, i) =>
            new SheetNote(string.Format(c, Strings.ResourceManager.GetString(key, c)!, values), i == 0 ? 4.0 : 2.0))];
    }

    private const string Short = "Prøvevej 1, 9999 Prøveby";
    private const string Long = "Ved Den Gamle Skibsbro og Fiskerihavnens Nordre Kaj 117B, st. tv., Fiskerihavnen, 9990 Skagen";

    public static TheoryData<string, double, double, double, double?, string, int, string> Variants()
    {
        var data = new TheoryData<string, double, double, double, double?, string, int, string>();
        // Paper, the frame (mm: wide and narrow lots, a low frame under a long legend), legend and miniature heights.
        var frames = new (string Paper, double W, double H)[]
        {
            ("A3", 380, 250), ("A3", 120, 250), ("A3", 380, 90), ("A3", 200, 140),
            ("A4", 267, 170), ("A4", 90, 170), ("A4", 267, 60),
        };
        foreach (var (paper, w, h) in frames)
        {
            foreach (var legend in new[] { 60.0, 160.0 })
            {
                foreach (var key in new double?[] { null, 50, 115 })
                {
                    foreach (var (language, count, address) in new[]
                    {
                        ("da-DK", 3, Short), ("en-GB", 3, Short), ("da-DK", 13, Short), ("en-GB", 13, Long), ("da-DK", 13, Long),
                    })
                    {
                        data.Add(paper, w, h, legend, key, language, count, address);
                    }
                }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void No_box_and_no_text_overlaps(string paper, double w, double h, double legend, double? key, string language, int count, string address)
    {
        var notes = Notes(language, count, address);
        var layout = SheetLayout.Of(w, h, legend, key, notes, paper == "A3" ? SheetPaper.A3 : SheetPaper.A4);

        var boxes = new List<(string Name, SheetBox Box)> { ("plan", layout.Plan), ("legend", layout.Legend), ("scale", layout.Scale) };
        if (layout.Key is { } k)
        {
            boxes.Add(("key", k));
        }
        Assert.Equal(key is not null, layout.Key is not null);
        boxes.AddRange(layout.NoteAreas.Select((a, i) => ($"notes {i}", a)));
        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                Assert.False(boxes[i].Box.Overlaps(boxes[j].Box), $"{boxes[i].Name} {boxes[i].Box} overlaps {boxes[j].Name} {boxes[j].Box}");
            }
        }

        var lines = layout.Lines;
        Assert.NotEmpty(lines);
        foreach (var line in lines)
        {
            Assert.True(layout.NoteAreas.Any(a => a.Holds(line.Box)), $"\"{line.Text}\" {line.Box} is in no notes box");
            Assert.DoesNotContain(boxes.Take(boxes.Count - layout.NoteAreas.Count), b => b.Box.Overlaps(line.Box));
        }
        for (var i = 0; i < lines.Count; i++)
        {
            for (var j = i + 1; j < lines.Count; j++)
            {
                Assert.False(lines[i].Box.Overlaps(lines[j].Box), $"\"{lines[i].Text}\" overlaps \"{lines[j].Text}\"");
            }
        }

        // Every word written, in order, and no text smaller than the rule's least.
        Assert.Equal(string.Concat(notes.Select(n => n.Text.Replace(" ", ""))), string.Concat(lines.Select(l => l.Text.Replace(" ", ""))));
        Assert.All(lines, l => Assert.True(l.HeightMm >= 2.0 * SheetLayout.MinFactor - 1e-9));
    }

    [Fact]
    public void The_miniature_goes_under_the_scale_bar_when_the_legend_leaves_no_room_above_it()
    {
        var roomy = SheetLayout.Of(300, 250, 80, 60, Notes("da-DK", 3, Short));
        Assert.True(roomy.Key!.Y1 >= roomy.Scale.Y2);
        Assert.Equal(0, roomy.Scale.Y1);

        var tight = SheetLayout.Of(300, 250, 200, 60, Notes("da-DK", 3, Short));
        Assert.True(tight.Key!.Y2 <= tight.Scale.Y1);
    }

    [Fact]
    public void Notes_beside_the_column_keep_to_the_plan_s_width_and_take_the_sheet_s_under_it()
    {
        // A low frame: the scale bar and the miniature hang under it, right of the notes' first lines.
        var layout = SheetLayout.Of(200, 60, 50, 30, Notes("en-GB", 13, Long));
        var columnBottom = layout.Key!.Y1;
        Assert.True(columnBottom < 0);
        Assert.Equal(1, layout.Columns);
        var beside = layout.Lines.Where(l => l.Box.Y2 > columnBottom - SheetLayout.GapMm).ToList();
        Assert.NotEmpty(beside);
        Assert.All(beside, l => Assert.True(l.Box.X2 <= 200 + 1e-9, $"\"{l.Text}\" reaches {l.Box.X2}"));
        Assert.Contains(layout.Lines, l => l.Box.X2 > 200);
    }

    [Fact]
    public void Many_notes_under_a_frame_that_fills_the_paper_go_in_two_columns_or_smaller()
    {
        var layout = SheetLayout.Of(380, 250, 120, null, Notes("da-DK", 13, Long));
        Assert.True(layout.Columns == 2 || layout.TextFactor < 1);
        Assert.True(layout.TextFactor >= SheetLayout.MinFactor);
    }

    [Fact]
    public void A_word_longer_than_the_line_is_cut_and_stays_in_its_box()
    {
        var layout = SheetLayout.Of(90, 170, 60, null, [new SheetNote(new string('x', 200), 2.0)], SheetPaper.A4);
        Assert.True(layout.Lines.Count > 1);
        Assert.All(layout.Lines, l => Assert.Contains(layout.NoteAreas, a => a.Holds(l.Box)));
    }
}
