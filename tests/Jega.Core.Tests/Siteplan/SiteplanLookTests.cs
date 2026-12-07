using System.Globalization;
using System.Reflection;

namespace Jega.Core.Tests;

// Every setting SiteplanDxf.Look.Of reads must be one an OK in Settings redraws for (SettingsChange.Layers). The
// settings are found by changing each one, not from a list.
public class SiteplanLookTests
{
    private static readonly CultureInfo Da = CultureInfo.GetCultureInfo("da-DK");

    // Every setting the user can set, each away from its default on its own.
    public static TheoryData<string> Settings => [.. Settable().Select(p => p.Name)];

    private static IEnumerable<PropertyInfo> Settable() =>
        typeof(ProjectOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanWrite);

    private static ProjectOptions Changed(string setting)
    {
        var d = new ProjectOptions();
        var p = typeof(ProjectOptions).GetProperty(setting)!;
        object? value = p.GetValue(d) switch
        {
            // A layer's name, so HiddenLayers hides one.
            string => "KOTER",
            bool b => !b,
            int i => i + 1,
            double x => x + 1,
            null when p.PropertyType == typeof(double?) => 1234.0,
            var other => throw new NotSupportedException($"{setting}: {other?.GetType()}"),
        };
        var changed = d with { };
        p.SetValue(changed, value);
        return changed;
    }

    private static SiteplanDxf.Look LookOf(ProjectOptions o) => SiteplanDxf.Look.Of(o, "Testvej 1", Da, null);

    // HiddenLayers by its names: a list compares by reference.
    private static bool Same(SiteplanDxf.Look a, SiteplanDxf.Look b) =>
        a with { HiddenLayers = null } == b with { HiddenLayers = null }
        && (a.HiddenLayers ?? []).SequenceEqual(b.HiddenLayers ?? []);

    [Fact]
    public void The_look_carries_the_settings_and_the_call_s_own()
    {
        var o = new ProjectOptions { SetbackM = 4, HiddenLayers = "KOTER, STI", RoofMinAreaM2 = 25, RoofRidgeOnly = false, RoofSkipCrowded = false };
        var look = SiteplanDxf.Look.Of(o, "Testvej 1", Da, new PointM(1000, 2000), 12, 30);
        Assert.Equal(("Testvej 1", Da, (double?)4, new PointM(1000.0, 2000.0), 12.0, 30.0),
            (look.Address, look.Language, look.SetbackM, look.Origin!.Value, look.TurnDeg, look.FitTurnDeg));
        Assert.Equal(["KOTER", "STI"], look.HiddenLayers!);
        Assert.Equal(new SiteplanDxf.RoofLabels(25, false, false), look.RoofLabels);
    }

    [Fact]
    public void Changing_a_setting_changes_the_setting_alone()
    {
        foreach (var p in Settable())
        {
            var changed = Changed(p.Name);
            Assert.NotEqual(new ProjectOptions(), changed);
            Assert.All(Settable().Where(q => q != p), q => Assert.Equal(q.GetValue(new ProjectOptions()), q.GetValue(changed)));
        }
    }

    [Fact]
    public void The_plan_s_known_settings_change_the_look()
    {
        var start = LookOf(new ProjectOptions());
        var changing = Settable().Select(p => p.Name).Where(n => !Same(start, LookOf(Changed(n)))).ToHashSet();
        Assert.Superset(new HashSet<string> { "SetbackM", "HiddenLayers", "RoofMinAreaM2", "RoofRidgeOnly", "RoofSkipCrowded" }, changing);
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public void A_setting_the_look_reads_is_one_ok_redraws_for(string setting)
    {
        var start = new ProjectOptions();
        var chosen = Changed(setting);
        if (Same(LookOf(start), LookOf(chosen)))
        {
            return;
        }
        Assert.True(SettingsChange.Of(start, chosen, 0, 0, null, null).Layers);
    }
}
