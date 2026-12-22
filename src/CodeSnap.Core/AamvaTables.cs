namespace CodeSnap.Core;

/// <summary>Code tables from the AAMVA DL/ID card design standard.</summary>
internal static class AamvaTables
{
    /// <summary>Issuer Identification Numbers (IIN) assigned to US and Canadian jurisdictions.</summary>
    private static readonly Dictionary<string, string> Iins = new()
    {
        ["636000"] = "Virginia", ["636001"] = "New York", ["636002"] = "Massachusetts", ["636003"] = "Maryland",
        ["636004"] = "North Carolina", ["636005"] = "South Carolina", ["636006"] = "Connecticut",
        ["636007"] = "Louisiana", ["636008"] = "Montana", ["636009"] = "New Mexico", ["636010"] = "Florida",
        ["636011"] = "Delaware", ["636012"] = "Ontario", ["636013"] = "Nova Scotia", ["636014"] = "California",
        ["636015"] = "Texas", ["636016"] = "Newfoundland and Labrador", ["636017"] = "New Brunswick",
        ["636018"] = "Iowa", ["636019"] = "Guam", ["636020"] = "Colorado", ["636021"] = "Arkansas",
        ["636022"] = "Kansas", ["636023"] = "Ohio", ["636024"] = "Vermont", ["636025"] = "Pennsylvania",
        ["636026"] = "Arizona", ["636027"] = "US Department of State", ["636028"] = "British Columbia",
        ["636029"] = "Oklahoma", ["636030"] = "Missouri", ["636031"] = "Wisconsin", ["636032"] = "Michigan",
        ["636033"] = "Alabama", ["636034"] = "North Dakota", ["636035"] = "Illinois", ["636036"] = "New Jersey",
        ["636037"] = "Indiana", ["636038"] = "Minnesota", ["636039"] = "New Hampshire", ["636040"] = "Utah",
        ["636041"] = "Maine", ["636042"] = "South Dakota", ["636043"] = "District of Columbia",
        ["636044"] = "Saskatchewan", ["636045"] = "Washington", ["636046"] = "Kentucky", ["636047"] = "Hawaii",
        ["636048"] = "Manitoba", ["636049"] = "Nevada", ["636050"] = "Idaho", ["636051"] = "Mississippi",
        ["636052"] = "Rhode Island", ["636053"] = "Tennessee", ["636054"] = "Nebraska", ["636055"] = "Georgia",
        ["636058"] = "Oregon", ["636059"] = "Alaska", ["636060"] = "Wyoming", ["636061"] = "West Virginia",
        ["636062"] = "US Virgin Islands",
        ["604426"] = "Prince Edward Island", ["604427"] = "American Samoa", ["604428"] = "Quebec",
        ["604429"] = "Yukon", ["604430"] = "Northern Mariana Islands", ["604431"] = "Puerto Rico",
        ["604432"] = "Alberta", ["604433"] = "Nunavut", ["604434"] = "Northwest Territories",
    };

    private static readonly HashSet<string> CanadianIins = new()
    {
        "636012", "636013", "636016", "636017", "636028", "636044", "636048",
        "604426", "604428", "604429", "604432", "604433", "604434",
    };

    private static readonly Dictionary<string, string> Regions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AL"] = "Alabama", ["AK"] = "Alaska", ["AZ"] = "Arizona", ["AR"] = "Arkansas", ["CA"] = "California",
        ["CO"] = "Colorado", ["CT"] = "Connecticut", ["DE"] = "Delaware", ["DC"] = "District of Columbia",
        ["FL"] = "Florida", ["GA"] = "Georgia", ["HI"] = "Hawaii", ["ID"] = "Idaho", ["IL"] = "Illinois",
        ["IN"] = "Indiana", ["IA"] = "Iowa", ["KS"] = "Kansas", ["KY"] = "Kentucky", ["LA"] = "Louisiana",
        ["ME"] = "Maine", ["MD"] = "Maryland", ["MA"] = "Massachusetts", ["MI"] = "Michigan", ["MN"] = "Minnesota",
        ["MS"] = "Mississippi", ["MO"] = "Missouri", ["MT"] = "Montana", ["NE"] = "Nebraska", ["NV"] = "Nevada",
        ["NH"] = "New Hampshire", ["NJ"] = "New Jersey", ["NM"] = "New Mexico", ["NY"] = "New York",
        ["NC"] = "North Carolina", ["ND"] = "North Dakota", ["OH"] = "Ohio", ["OK"] = "Oklahoma", ["OR"] = "Oregon",
        ["PA"] = "Pennsylvania", ["RI"] = "Rhode Island", ["SC"] = "South Carolina", ["SD"] = "South Dakota",
        ["TN"] = "Tennessee", ["TX"] = "Texas", ["UT"] = "Utah", ["VT"] = "Vermont", ["VA"] = "Virginia",
        ["WA"] = "Washington", ["WV"] = "West Virginia", ["WI"] = "Wisconsin", ["WY"] = "Wyoming",
        ["AS"] = "American Samoa", ["GU"] = "Guam", ["MP"] = "Northern Mariana Islands", ["PR"] = "Puerto Rico",
        ["VI"] = "US Virgin Islands",
        ["AB"] = "Alberta", ["BC"] = "British Columbia", ["MB"] = "Manitoba", ["NB"] = "New Brunswick",
        ["NL"] = "Newfoundland and Labrador", ["NS"] = "Nova Scotia", ["NT"] = "Northwest Territories",
        ["NU"] = "Nunavut", ["ON"] = "Ontario", ["PE"] = "Prince Edward Island", ["QC"] = "Quebec",
        ["SK"] = "Saskatchewan", ["YT"] = "Yukon",
    };

    public static readonly Dictionary<string, string> EyeColors = new()
    {
        ["BLK"] = "Black", ["BLU"] = "Blue", ["BRO"] = "Brown", ["GRY"] = "Gray", ["GRN"] = "Green",
        ["HAZ"] = "Hazel", ["MAR"] = "Maroon", ["PNK"] = "Pink", ["DIC"] = "Dichromatic", ["UNK"] = "Unknown",
    };

    public static readonly Dictionary<string, string> HairColors = new()
    {
        ["BAL"] = "Bald", ["BLK"] = "Black", ["BLN"] = "Blond", ["BRO"] = "Brown", ["GRY"] = "Gray",
        ["RED"] = "Red / auburn", ["SDY"] = "Sandy", ["WHI"] = "White", ["UNK"] = "Unknown",
    };

    public static readonly Dictionary<string, string> Races = new()
    {
        ["AI"] = "Alaskan or American Indian", ["AP"] = "Asian or Pacific Islander", ["BK"] = "Black",
        ["H"] = "Hispanic origin", ["O"] = "Non-Hispanic", ["U"] = "Unknown", ["W"] = "White",
    };

    public static readonly Dictionary<string, string> WeightRanges = new()
    {
        ["0"] = "up to 70 lb (up to 31 kg)", ["1"] = "71–100 lb (32–45 kg)", ["2"] = "101–130 lb (46–59 kg)",
        ["3"] = "131–160 lb (60–70 kg)", ["4"] = "161–190 lb (71–86 kg)", ["5"] = "191–220 lb (87–100 kg)",
        ["6"] = "221–250 lb (101–113 kg)", ["7"] = "251–280 lb (114–127 kg)", ["8"] = "281–320 lb (128–145 kg)",
        ["9"] = "over 320 lb (over 146 kg)",
    };

    /// <summary>Names for elements that have no special formatting.</summary>
    public static readonly Dictionary<string, string> ElementNames = new()
    {
        ["DAR"] = "License class", ["DAS"] = "Restrictions", ["DAT"] = "Endorsements",
        ["DBE"] = "Issue timestamp", ["DBF"] = "Number of duplicates", ["DBJ"] = "Unique customer ID",
        ["DBL"] = "Date of birth (alternate)", ["DBM"] = "Social Security number (alternate)",
        ["DBR"] = "Name suffix (alternate)", ["DCH"] = "Federal commercial vehicle codes",
        ["PAA"] = "Permit class", ["PAB"] = "Permit expiration date", ["PAC"] = "Permit ID",
        ["PAD"] = "Permit issue date", ["PAE"] = "Permit restrictions", ["PAF"] = "Permit endorsements",
    };

    public static string? IinJurisdiction(string iin) => Iins.GetValueOrDefault(iin);

    public static bool IsCanadianIin(string iin) => CanadianIins.Contains(iin);

    public static string? RegionName(string? code) => code == null ? null : Regions.GetValueOrDefault(code.Trim());

    public static string? Lookup(Dictionary<string, string> table, string? code) =>
        code == null ? null : table.TryGetValue(code.Trim().ToUpperInvariant(), out var name) ? name : code;

    public static string VersionYear(int version) => version switch
    {
        1 => "2000", 2 => "2003", 3 => "2005", 4 => "2009", 5 => "2010", 6 => "2011",
        7 => "2012", 8 => "2013", 9 => "2016", 10 => "2020", _ => "unknown year",
    };
}
