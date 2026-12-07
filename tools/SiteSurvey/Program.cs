using Jega.SiteSurvey;

// One run per call, named by the first argument; each needs its variables (README.md).
var runs = new Dictionary<string, (string[] Variables, Func<Task> Run)>
{
    ["sheets"] = (["JEGA_DATAFORDELER_KEY", "JEGA_SURVEY_ADDRESSES"], Survey.Addresses_to_sheets),
    ["load"] = (["JEGA_DATAFORDELER_KEY", "JEGA_SURVEY_ADDRESSES"], Survey.Load_from_address),
    ["cadastre"] = (["JEGA_DATAFORDELER_KEY", "JEGA_SURVEY_CADASTRE"], Survey.Cadastre_search),
    ["pick"] = (["JEGA_DATAFORDELER_KEY", "JEGA_SURVEY_PICK"], Survey.Pick_addresses),
};
if (args.Length != 1 || !runs.TryGetValue(args[0], out var chosen))
{
    Console.Error.WriteLine($"Usage: SiteSurvey <{string.Join("|", runs.Keys)}>");
    return 2;
}
var missing = chosen.Variables.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToList();
if (missing.Count > 0)
{
    Console.Error.WriteLine($"Needs {string.Join(" and ", missing)}.");
    return 2;
}
await chosen.Run();
return 0;
