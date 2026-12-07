using System.Globalization;

namespace Jega.Core;

/// <summary>
/// BBR's code lists as data (no resx). Retired use codes stay, without "(UDFASES)": older
/// buildings still have them. Danish only: other languages get "Museum (code 412)"; an unknown code null, never a guess.
/// </summary>
public static class BbrCodes
{
    /// <summary>byg021 Bygningens anvendelse.</summary>
    public const string Use = "byg021";

    /// <summary>byg032 Ydervæggens materiale.</summary>
    public const string Wall = "byg032";

    /// <summary>byg033 Tagdækningsmateriale.</summary>
    public const string Roof = "byg033";

    /// <summary>byg036 Asbestholdigt materiale.</summary>
    public const string Asbestos = "byg036";

    /// <summary>byg055 Afvigende etager.</summary>
    public const string DeviatingFloors = "byg055";

    /// <summary>byg056 Varmeinstallation.</summary>
    public const string Heating = "byg056";

    /// <summary>byg057 Opvarmningsmiddel.</summary>
    public const string Fuel = "byg057";

    /// <summary>byg070 Fredning.</summary>
    public const string Listed = "byg070";

    /// <summary>byg030 Vandforsyning.</summary>
    public const string WaterSupply = "byg030";

    /// <summary>byg031 Afløbsforhold.</summary>
    public const string Drainage = "byg031";

    /// <summary>BBR_Ejendomsrelation.ejendommensEjerforholdskode (Ejerforholdskode).</summary>
    public const string Owner = "ejerforhold";

    /// <summary>$language null is Language.Current. Null for a code or list not here.</summary>
    public static string? Text(string list, int code, CultureInfo? language = null)
    {
        if (!Lists.TryGetValue(list, out var texts) || !texts.TryGetValue(code, out var danish))
        {
            return null;
        }
        return (language ?? Language.Current).TwoLetterISOLanguageName == "da"
            ? danish
            : string.Create(CultureInfo.InvariantCulture, $"{danish} (code {code})");
    }

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<int, string>> Lists { get; } =
        new Dictionary<string, IReadOnlyDictionary<int, string>>
        {
            [Use] = new Dictionary<int, string>
            {
                [110] = "Stuehus til landbrugsejendom",
                [120] = "Fritliggende enfamiliehus",
                [121] = "Sammenbygget enfamiliehus",
                [122] = "Fritliggende enfamiliehus i tæt-lav bebyggelse",
                [131] = "Række-, kæde- og klyngehus",
                [130] = "Række-, kæde-, eller dobbelthus (lodret adskillelse mellem enhederne)",
                [132] = "Dobbelthus",
                [140] = "Etagebolig-bygning, flerfamiliehus eller to-familiehus",
                [150] = "Kollegium",
                [160] = "Boligbygning til døgninstitution",
                [185] = "Anneks i tilknytning til helårsbolig",
                [190] = "Anden bygning til helårsbeboelse",
                [210] = "Bygning til erhvervsmæssig produktion vedrørende landbrug, gartneri, råstofudvinding o. lign",
                [211] = "Stald til svin",
                [212] = "Stald til kvæg, får mv",
                [213] = "Stald til fjerkræ",
                [214] = "Minkhal",
                [215] = "Væksthus",
                [216] = "Lade til foder, afgrøder mv",
                [217] = "Maskinhus, garage mv",
                [218] = "Lade til halm, hø mv",
                [219] = "Anden bygning til landbrug mv",
                [220] = "Bygning til erhvervsmæssig produktion vedrørende industri, håndværk m.v. (fabrik, værksted o.lign.)",
                [221] = "Bygning til industri med integreret produktionsapparat",
                [222] = "Bygning til industri uden integreret produktionsapparat",
                [223] = "Værksted",
                [229] = "Anden bygning til produktion",
                [230] = "El-, gas-, vand- eller varmeværk, forbrændingsanstalt m.v.",
                [231] = "Bygning til energiproduktion",
                [232] = "Bygning til energidistribution",
                [233] = "Bygning til vandforsyning",
                [234] = "Bygning til håndtering af affald og spildevand",
                [239] = "Anden bygning til energiproduktion og forsyning",
                [290] = "Anden bygning til landbrug, industri etc.",
                [310] = "Transport- og garageanlæg (fragtmandshal, lufthavnsbygning, banegårdsbygning, parkeringshus). Garage med plads til et eller to køretøjer registreres med anvendelseskode 910",
                [311] = "Bygning til jernbane- og busdrift",
                [312] = "Bygning til luftfart",
                [313] = "Bygning til parkering- og transportanlæg",
                [314] = "Bygning til parkering af flere end to køretøjer i tilknytning til boliger",
                [315] = "Havneanlæg",
                [319] = "Andet transportanlæg",
                [320] = "Bygning til kontor, handel, lager, herunder offentlig administration",
                [321] = "Bygning til kontor",
                [322] = "Bygning til detailhandel",
                [323] = "Bygning til lager",
                [324] = "Butikscenter",
                [325] = "Tankstation",
                [329] = "Anden bygning til kontor, handel og lager",
                [330] = "Bygning til hotel, restaurant, vaskeri, frisør og anden servicevirksomhed",
                [331] = "Hotel, kro eller konferencecenter med overnatning",
                [332] = "Bed & breakfast mv",
                [333] = "Restaurant, café og konferencecenter uden overnatning",
                [334] = "Privat servicevirksomhed som frisør, vaskeri, netcafé mv",
                [339] = "Anden bygning til serviceerhverv",
                [390] = "Anden bygning til transport, handel etc",
                [410] = "Bygning til biograf, teater, erhvervsmæssig udstilling, bibliotek, museum, kirke o. lign.",
                [411] = "Biograf, teater, koncertsted mv",
                [412] = "Museum",
                [413] = "Bibliotek",
                [414] = "Kirke eller anden bygning til trosudøvelse for statsanerkendte trossamfund",
                [415] = "Forsamlingshus",
                [416] = "Forlystelsespark",
                [419] = "Anden bygning til kulturelle formål",
                // BBR spells it "labratorium".
                [420] = "Bygning til undervisning og forskning (skole, gymnasium, forskningslaboratorium o.lign.)",
                [421] = "Grundskole",
                [422] = "Universitet",
                [429] = "Anden bygning til undervisning og forskning",
                [430] = "Bygning til hospital, sygehjem, fødeklinik o. lign.",
                [431] = "Hospital og sygehus",
                [432] = "Hospice, behandlingshjem mv",
                [433] = "Sundhedscenter, lægehus, fødeklinik mv",
                [439] = "Anden bygning til sundhedsformål",
                [440] = "Bygning til daginstitution",
                [441] = "Daginstitution",
                [442] = "Servicefunktion på døgninstitution",
                [443] = "Kaserne",
                [444] = "Fængsel, arresthus mv",
                [449] = "Anden bygning til institutionsformål",
                [451] = "Beskyttelsesrum",
                [490] = "Bygning til anden institution, herunder kaserne, fængsel o. lign.",
                [510] = "Sommerhus",
                [520] = "Bygning til feriekoloni, vandrehjem o.lign. bortset fra sommerhus",
                [521] = "Feriecenter, center til campingplads mv",
                [522] = "Bygning med ferielejligheder til erhvervsmæssig udlejning",
                [523] = "Bygning med ferielejligheder til eget brug",
                [529] = "Anden bygning til ferieformål",
                [530] = "Bygning i forbindelse med idrætsudøvelse (klubhus, idrætshal, svømmehal o. lign.)",
                [531] = "Klubhus i forbindelse med fritid og idræt",
                [532] = "Svømmehal",
                [533] = "Idrætshal",
                [534] = "Tribune i forbindelse med stadion",
                [535] = "Bygning til træning og opstaldning af heste",
                [539] = "Anden bygning til idrætformål",
                [540] = "Kolonihavehus",
                [585] = "Anneks i tilknytning til fritids- og sommerhus",
                [590] = "Anden bygning til fritidsformål",
                [910] = "Garage",
                [920] = "Carport",
                [930] = "Udhus",
                [940] = "Drivhus",
                [950] = "Fritliggende overdækning",
                [960] = "Fritliggende udestue",
                [970] = "Tiloversbleven landbrugsbygning",
                [990] = "Faldefærdig bygning",
                [999] = "Ukendt bygning",
            },
            [Wall] = new Dictionary<int, string>
            {
                [1] = "Mursten",
                [2] = "Letbetonsten",
                [3] = "Fibercement herunder asbest",
                [4] = "Bindingsværk",
                [5] = "Træ",
                [6] = "Betonelementer",
                [8] = "Metal",
                [10] = "Fibercement uden asbest",
                [11] = "Plastmaterialer",
                [12] = "Glas",
                [80] = "Ingen",
                [90] = "Andet materiale",
            },
            [Roof] = new Dictionary<int, string>
            {
                [1] = "Tagpap med lille hældning",
                [2] = "Tagpap med stor hældning",
                [3] = "Fibercement herunder asbest",
                [4] = "Betontagsten",
                [5] = "Tegl",
                [6] = "Metal",
                [7] = "Stråtag",
                [10] = "Fibercement uden asbest",
                [11] = "Plastmaterialer",
                [12] = "Glas",
                [20] = "Levende tage",
                [90] = "Andet materiale",
            },
            [Asbestos] = new Dictionary<int, string>
            {
                [1] = "Asbestholdigt ydervægsmateriale",
                [2] = "Asbestholdigt tagdækningsmateriale",
                [3] = "Asbestholdigt ydervægs- og tagdækningsmateriale",
                [4] = "Øvrige asbestholdige materialer",
                [5] = "Ikke asbest i bygningen",
            },
            [DeviatingFloors] = new Dictionary<int, string>
            {
                [0] = "Bygningen har ikke afvigende etager",
                [10] = "Bygningen har afvigende etager",
                [11] = "Bygningen indeholder hems",
                [12] = "Bygningen indeholder etagegennembrydende rum",
                [13] = "Bygningen indeholder indskudt etage",
            },
            [Heating] = new Dictionary<int, string>
            {
                [1] = "Fjernvarme/blokvarme",
                [2] = "Centralvarme med én fyringsenhed",
                [3] = "Ovn til fast og flydende brændsel",
                [5] = "Varmepumpe",
                [6] = "Centralvarme med to fyringsenheder",
                [7] = "Elvarme",
                [8] = "Gasradiator",
                [9] = "Ingen varmeinstallation",
                [99] = "Varmeinstallation er registreret på enheder",
            },
            [Fuel] = new Dictionary<int, string>
            {
                [1] = "Elektricitet",
                [2] = "Gasværksgas",
                [3] = "Flydende brændsel",
                [4] = "Fast brændsel",
                [6] = "Halm",
                [7] = "Naturgas",
                [9] = "Andet",
            },
            [Listed] = new Dictionary<int, string>
            {
                [1] = "Bygningen fredet iht. bygningsfredningsloven",
                // BBR: "Som 1, men …"
                [2] = "Bygningen fredet iht. bygningsfredningsloven, med tinglyste bevaringsbestemmelser jf. lovens §15",
                [3] = "Tinglyst bevaringsdeklaration, men bygningen ikke fredet",
                [4] = "På bygningens middelalderlige bygningsdele er der tinglyst fredningsbestemmelser",
                [5] = "Bygningen indeholder middelalderlige bygningsdele",
                [6] = "Bygningen og dens umiddelbare omgivelser fredet iht. bygningsfredningsloven",
                // BBR: "Som 6, men …"
                [7] = "Bygningen og dens umiddelbare omgivelser fredet iht. bygningsfredningsloven, med tinglyst bevaringsdeklaration",
                [8] = "Bygningen bevaringsværdig",
                [9] = "Bygningen medtaget i registrant, bevaringsplan mm",
            },
            // teknik.bbr.dk/kodelister/0/1/0/BygVandforsyning.
            [WaterSupply] = new Dictionary<int, string>
            {
                [1] = "Alment vandforsyningsanlæg",
                [2] = "Privat vandforsyningsanlæg",
                [3] = "Enkeltindvindingsanlæg",
                [4] = "Brønd",
                [6] = "Ikke alment vandforsyningsanlæg",
                [7] = "Vandforsyning er registreret på bygninger",
                [9] = "Ingen vandforsyning",
            },
            // teknik.bbr.dk/kodelister/0/1/0/BygAfloebsforhold (203 "Minirensanlæg" as BBR spells it).
            [Drainage] = new Dictionary<int, string>
            {
                [1] = "Fælleskloakeret: spildevand + tag- og overfladevand",
                [2] = "Fælleskloakeret: spildevand + delvis tag- og overfladevand",
                [3] = "Fælleskloakeret: spildevand",
                [4] = "Fælleskloakeret: tag- og overfladevand",
                [5] = "Separatkloakeret: spildevand + tag- og overfladevand",
                [6] = "Separatkloakeret: spildevand + delvis tag- og overfladevand",
                [7] = "Separatkloakeret: spildevand",
                [8] = "Separatkloakeret: tag- og overfladevand",
                [9] = "Spildevandskloakeret: Spildevand",
                [10] = "Afløb til offentligt kloaksystem",
                [11] = "Afløb til fællesprivat kloaksystem",
                [12] = "Afløb til fællesprivat kloaksystem med tilslutning til spildevandsforsyningens kloaksystem",
                [20] = "Afløb til samletank",
                [21] = "Afløb til samletank for toiletvand og mekanisk rensning af øvrigt spildevand",
                [29] = "Mekanisk rensning med nedsivningsanlæg med tilladelse",
                [30] = "Mekanisk rensning med nedsivningsanlæg (tilladelse ikke påkrævet)",
                [31] = "Mekanisk rensning med privat udledning direkte til vandløb, søer eller havet",
                [32] = "Mekanisk og biologisk rensning (ældre anlæg uden renseklasse)",
                [70] = "Udledning uden rensning direkte til vandløb, søer eller havet",
                [75] = "Afløbsforhold er registreret på bygninger",
                [80] = "Anden type afløb",
                [90] = "Ingen udledning",
                [101] = "SOP: Minirenseanlæg med direkte udledning",
                [102] = "SOP: Minirenseanlæg med udledning til markdræn",
                [103] = "SOP: Minirenseanlæg med nedsivning i faskine",
                [104] = "SOP: Nedsivning til sivedræn",
                [105] = "SOP: Samletank",
                [106] = "SOP: Pileanlæg med nedsivning (uden membran)",
                [107] = "SOP: Pileanlæg uden udledning (med membran)",
                [108] = "SOP: Beplantede filteranlæg med nedsivning i faskine",
                [109] = "SOP: Sandfiltre med P-fældning i bundfældningstanken og direkte udledning",
                [110] = "SOP: Sandfiltre med P-fældning i bundfældningstanken og udledning til markdræn",
                [190] = "SOP: Andet",
                [201] = "SO: Biologisk sandfilter med direkte udledning",
                [202] = "SO: Biologisk sandfilter med udledning til markdræn",
                [203] = "SO: Minirensanlæg med direkte udledning",
                [204] = "SO: Minirenseanlæg med udledning til markdræn",
                [205] = "SO: Beplantede filteranlæg med direkte udledning",
                [206] = "SO: Beplantede filteranlæg med udledning til markdræn",
                [290] = "SO: Andet",
                [301] = "OP: Minirenseanlæg med direkte udledning",
                [302] = "OP: Minirenseanlæg med udledning til markdræn",
                [390] = "OP: Andet",
                [401] = "O: Rodzoneanlæg med direkte udledning",
                [402] = "O: Rodzoneanlæg med udledning til markdræn",
                [403] = "O: Minirenseanlæg med direkte udledning",
                [404] = "O: Minirenseanlæg med udledning til markdræn",
                [490] = "O: Andet",
                [501] = "Øvrige renseløsninger: Mekanisk med direkte udledning",
                [502] = "Øvrige renseløsninger: Mekanisk med udledning til markdræn",
                [503] = "Øvrige renseløsninger: Ældre nedsivningsanlæg med nedsivning til sivebrønd",
                [504] = "Udledning til jordoverfladen",
                [505] = "Udledning urenset",
                [590] = "Øvrige renseløsninger: Andet",
                [601] = "Anden type afløb (større end 30 PE med egen udledning)",
                [701] = "Intet afløb",
            },
            // teknik.bbr.dk/kodelister/0/1/0/Ejerforholdskode (30 without BBR's soft hyphen).
            [Owner] = new Dictionary<int, string>
            {
                [10] = "Privatpersoner eller interessentskab",
                [20] = "Alment boligselskab",
                [30] = "Aktie-, anpart- eller andet selskab (undtagen interessentskab)",
                [40] = "Forening, legat eller selvejende institution",
                [41] = "Privat andelsboligforening",
                [50] = "Den kommune, hvori ejendommen er beliggende",
                [60] = "Anden primærkommune",
                [70] = "Region",
                [80] = "Staten",
                [90] = "Andet, herunder moderejendomme for bebyggelser, der er opdelt i ejerlejligheder samt ejendomme, der ejes af flere kategorier af ejere",
                [99] = "Ikke beregnet",
            },
        };

    /// <summary>
    /// Afløb codes that give no OBS: a sewer of the utility's, and 75, which only points to the buildings. 11 is warned
    /// of: a shared private system not said to be connected.
    /// </summary>
    public static IReadOnlyList<int> PublicDrainage { get; } = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 75];

    /// <summary>Vandforsyning 7 and afløb 75: "registreret på bygninger", on a grund (or a building) says nothing itself.</summary>
    public const int WaterOnBuildings = 7;

    /// <inheritdoc cref="WaterOnBuildings"/>
    public const int DrainageOnBuildings = 75;
}
