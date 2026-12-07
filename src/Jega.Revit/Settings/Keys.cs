using System.ComponentModel;
using System.Diagnostics;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

internal static class Keys
{
    // Where a Datafordeler key is made (free: Administration → your user → IT system → API key).
    public const string KeyUrl = "https://datafordeler.dk";

    public static void OpenKeyPage()
    {
        try
        {
            Process.Start(new ProcessStartInfo(KeyUrl) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // Not logged: no browser registered, the text beside the link says where to go.
        }
    }

    // Null with $problem saying what to do: no key, a key this Windows user can't read, or a file that can't be read.
    public static SiteFetcher? Fetcher(out string problem)
    {
        var machine = MachineOptions.Load(out var unreadable);
        problem = "";
        if (unreadable is not null)
        {
            problem = Fill(Strings.Keys_FileUnreadable, unreadable);
            return null;
        }
        if (!Secret.TryUnprotect(machine.DatafordelerKeyProtected, out var key))
        {
            problem = Strings.Keys_KeyUnreadable;
            return null;
        }
        if (key.Length == 0)
        {
            problem = Strings.Keys_NoKey;
            return null;
        }
        return new SiteFetcher(key, machine.AddressToken);
    }

    // Without a usable key, says what's wrong and offers Settings' Data access page, or that and datafordeler.dk too;
    // once a key is saved there the command carries on. Null when cancelled, or still no key (said once more). $State
    // is $state, or read again after Settings ran here: it may have saved the project's settings.
    public static (SiteFetcher Fetcher, ModelState State)? FetcherOrAsk(ExternalCommandData data, Document doc, ModelState state)
    {
        if (Fetcher(out var problem) is { } fetcher)
        {
            return (fetcher, state);
        }
        var answer = Ui.Ask(Strings.Keys_Needed, problem,
            [(Strings.Keys_OpenSettings, Strings.Keys_OpenSettingsNote), (Strings.Keys_GetKey, Strings.Keys_GetKeyNote)]);
        if (answer == 1)
        {
            OpenKeyPage();
        }
        else if (answer != 0)
        {
            return null;
        }
        var message = "";
        if (new SettingsCommand().Execute(data, ref message, new ElementSet()) != Result.Succeeded)
        {
            return null;
        }
        if (Fetcher(out problem) is { } saved)
        {
            return (saved, ProjectStore.ReadState(doc));
        }
        TaskDialog.Show(Ui.Title, problem);
        return null;
    }
}
