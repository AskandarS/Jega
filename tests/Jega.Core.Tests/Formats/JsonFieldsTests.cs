using System.Globalization;
using System.Text.Json;

namespace Jega.Core.Tests;

// The JSON field readers side by side on the same values: where two give the same, and exactly where they don't.
public class JsonFieldsTests
{
    private const string Nbsp = "\"\u00a012\u00a0\"";

    // One field's value as JSON; null: the field is missing.
    private static readonly string?[] Values =
    [
        "\"12\"", "\" 12 \"", Nbsp, "\"12.5\"", "\"1e400\"", "\"abc\"", "\"\"", "\"  \"", "\"0\"", "\"true\"", "\"True\"",
        "12", "12.5", "-0", "1E2", "1e400", "1", "0", "true", "false", "null", "[]", "[1]", "{}", "{\"a\":1}", null,
    ];

    // Nodes that aren't objects, as an answer can have them in a list.
    private static readonly string[] NotObjects = ["[]", "12", "\"f\"", "null"];

    private static JsonElement Node(string? value) =>
        JsonDocument.Parse(value is null ? "{}" : "{\"f\":" + value + "}").RootElement.Clone();

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Outcome(Func<object?> read)
    {
        try
        {
            return read() switch
            {
                null => "null",
                double d => d.ToString("R", CultureInfo.InvariantCulture),
                IEnumerable<string> list => "[" + string.Join("|", list) + "]",
                var v => v.ToString()!,
            };
        }
        catch (Exception e)
        {
            return "throws " + e.GetType().Name;
        }
    }

    private static List<string> Differences(Func<JsonElement, object?> a, Func<JsonElement, object?> b) =>
        [.. Values.Select(v => (v, A: Outcome(() => a(Node(v))), B: Outcome(() => b(Node(v)))))
            .Where(r => r.A != r.B).Select(r => $"{r.v ?? "missing"}: {r.A} / {r.B}")];

    private static List<string> OnNotObjects(Func<JsonElement, object?> read) => [.. NotObjects.Select(n => $"{n}: {Outcome(() => read(Json(n)))}")];

    [Fact]
    public void Plandata_s_number_is_PropertyRows_number_but_for_NBSP()
    {
        Assert.Equal([$"{Nbsp}: 12 / null"],
            Differences(n => Plandata.Number(n, "f"), n => PropertyRows.Num(n, "f")));
        Assert.Equal(["[]: null", "12: null", "\"f\": null", "null: null"], OnNotObjects(n => Plandata.Number(n, "f")));
        Assert.Equal(["[]: null", "12: null", "\"f\": null", "null: null"], OnNotObjects(n => PropertyRows.Num(n, "f")));
    }

    [Fact]
    public void Plandata_s_code_is_PropertyRows_int_but_for_a_fraction()
    {
        Assert.Equal([$"{Nbsp}: 12 / null", "\"12.5\": null / 12", "12.5: null / 12"],
            Differences(n => Plandata.Code(n, "f"), n => PropertyRows.Int(n, "f")));
    }

    [Fact]
    public void Plandata_s_text_is_only_a_string_trimmed_PropertyRows_str_as_written()
    {
        Assert.Equal(["\" 12 \": 12 /  12 ", $"{Nbsp}: 12 / \u00a012\u00a0", "\"\": null / ", "\"  \": null /   ", "12: null / 12",
                "12.5: null / 12.5", "-0: null / -0", "1E2: null / 1E2", "1e400: null / 1e400", "1: null / 1", "0: null / 0"],
            Differences(n => Plandata.Text(n, "f"), n => PropertyRows.Str(n, "f")));
    }

    [Fact]
    public void Plandata_s_truthy_is_only_true_PropertyRows_set_is_anything_filled_in()
    {
        Assert.Equal(["\"12\": False / True", "\" 12 \": False / True", $"{Nbsp}: False / True", "\"12.5\": False / True",
                "\"1e400\": False / True", "\"abc\": False / True", "\"  \": False / True", "12: False / True", "12.5: False / True",
                "1E2: False / True", "1e400: False / True", "1: False / True", "[1]: False / True", "{\"a\":1}: False / True"],
            Differences(n => Plandata.Truthy(n, "f"), n => PropertyRows.AnyTrue([n], "f")));
    }

    [Fact]
    public void The_address_search_s_str_is_PropertyRows_str_but_throws_on_a_node_that_is_no_object()
    {
        Assert.Empty(Differences(n => AddressSearch.Str(n, "f"), n => PropertyRows.Str(n, "f") ?? ""));
        Assert.Equal(["[]: throws InvalidOperationException", "12: throws InvalidOperationException", "\"f\": throws InvalidOperationException",
            "null: throws InvalidOperationException"], OnNotObjects(n => AddressSearch.Str(n, "f")));
        Assert.Equal(["[]: null", "12: null", "\"f\": null", "null: null"], OnNotObjects(n => PropertyRows.Str(n, "f")));
    }

    [Fact]
    public void DAR_s_ids_are_only_text_and_a_node_that_is_no_object_is_unreadable()
    {
        Assert.Equal(["12: [] / [12]", "12.5: [] / [12.5]", "-0: [] / [-0]", "1E2: [] / [1E2]", "1e400: [] / [1e400]", "1: [] / [1]", "0: [] / [0]"],
            Differences(n => DarAddresses.Ids([n], "f", "DAR"), n => PropertyRows.Distinct([n], "f")));
        Assert.Equal(["[]: throws FetchException", "12: throws FetchException", "\"f\": throws FetchException", "null: throws FetchException"],
            OnNotObjects(n => DarAddresses.Ids([n], "f", "DAR")));
        Assert.Equal(["[]: []", "12: []", "\"f\": []", "null: []"], OnNotObjects(n => PropertyRows.Distinct([n], "f")));
    }

    [Fact]
    public void An_ejerlavskode_as_a_number_or_text()
    {
        string Code(string? value) => $"{value ?? "missing"}: " + Outcome(() => CadastreSearch.FromNodes([Json(value is null
            ? "{\"ejerlavsnavn\":\"E\"}" : "{\"ejerlavsnavn\":\"E\",\"ejerlavskode\":" + value + "}")]).Select(e => e.Code.ToString(CultureInfo.InvariantCulture)));
        Assert.Equal(["\"12\": [12]", "\" 12 \": [12]", $"{Nbsp}: []", "\"12.5\": []", "\"1e400\": []", "\"abc\": []", "\"\": []", "\"  \": []",
                "\"0\": [0]", "\"true\": []", "\"True\": []", "12: [12]", "12.5: []", "-0: [0]", "1E2: []", "1e400: []", "1: [1]", "0: [0]", "true: []", "false: []", "null: []", "[]: []", "[1]: []", "{}: []",
                "{\"a\":1}: []", "missing: []"],
            Values.Select(Code));
    }
}
