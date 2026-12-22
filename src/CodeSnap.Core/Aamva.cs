using System.Globalization;
using System.Text.RegularExpressions;

namespace CodeSnap.Core;

public enum IdDocumentKind
{
    DriverLicense,
    IdCard,
}

/// <summary>One human-readable field of an ID document.</summary>
/// <param name="Section">Group: Document, Person, Address or Other.</param>
/// <param name="Label">Plain-English name, e.g. "Date of birth".</param>
/// <param name="Value">Formatted value, e.g. "Jan 15, 1990 (age 36)".</param>
/// <param name="Code">The AAMVA element ID, e.g. "DBB".</param>
public sealed record IdField(string Section, string Label, string Value, string Code);

/// <summary>A driver's license or ID card read from an AAMVA PDF417 barcode (US and Canada).</summary>
public sealed class IdDocument
{
    public required IdDocumentKind Kind { get; init; }
    public required bool IsCanadian { get; init; }
    public string? Jurisdiction { get; init; }
    public string? IssuerId { get; init; }
    public int AamvaVersion { get; init; }
    public string? FullName { get; init; }
    public bool IsExpired { get; init; }
    public required IReadOnlyList<IdField> Fields { get; init; }

    /// <summary>Raw element values by AAMVA element ID.</summary>
    public required IReadOnlyDictionary<string, string> Elements { get; init; }

    /// <summary>"Driver's License", "State ID Card", "Driver's Licence", "Provincial ID Card".</summary>
    public string DocumentType => Kind switch
    {
        IdDocumentKind.DriverLicense => IsCanadian ? "Driver's Licence" : "Driver's License",
        _ => IsCanadian ? "Provincial ID Card" : "State ID Card",
    };

    /// <summary>e.g. "Virginia Driver's License".</summary>
    public string Title => string.IsNullOrEmpty(Jurisdiction) ? DocumentType : $"{Jurisdiction} {DocumentType}";

    /// <summary>"Label: value" lines grouped by section, for copying.</summary>
    public string ToText()
    {
        var lines = new List<string> { Title };
        foreach (var group in Fields.GroupBy(f => f.Section))
        {
            lines.Add("");
            lines.Add(group.Key.ToUpperInvariant());
            lines.AddRange(group.Select(f => $"{f.Label}: {f.Value}"));
        }
        return string.Join(Environment.NewLine, lines);
    }
}

/// <summary>
/// Parses the AAMVA DL/ID card design standard (all versions, 2000 to 2020): the format of the PDF417
/// barcode on the back of US and Canadian driver's licenses and ID cards.
/// </summary>
public static class AamvaParser
{
    private static readonly Regex HeaderMarker = new(@"(ANSI ?|AAMVA)(?=\d{6})", RegexOptions.Compiled);
    private static readonly Regex ElementLine = new(@"^[A-Z]{3}", RegexOptions.Compiled);

    public static IdDocument? TryParse(string text, DateTime? today = null)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var marker = HeaderMarker.Match(text);
        if (!marker.Success || marker.Index > 8) return null; // the header must be at the very start

        // ---- header: IIN, version, [jurisdiction version], number of entries, subfile designators
        int pos = marker.Index + marker.Length;
        string iin = text.Substring(pos, 6);
        pos += 6;
        if (!TryDigits(text, pos, 2, out int version)) return null;
        pos += 2;

        var subfileTypes = new List<string>();
        int afterHeader = -1;
        // Version 1 (2000) has no jurisdiction version field; later versions do. Try the expected layout first.
        foreach (bool hasJurisdictionVersion in version >= 2 ? new[] { true, false } : new[] { false, true })
        {
            int p = pos + (hasJurisdictionVersion ? 2 : 0);
            if (!TryDigits(text, p, 2, out int entries) || entries is < 1 or > 20) continue;
            p += 2;
            var types = new List<string>();
            for (int i = 0; i < entries; i++, p += 10)
            {
                if (p + 10 > text.Length) break;
                var type = text.Substring(p, 2);
                if (!type.All(char.IsAsciiLetterUpper) || !TryDigits(text, p + 2, 8, out _)) break;
                types.Add(type);
            }
            if (types.Count == entries)
            {
                subfileTypes = types;
                afterHeader = p;
                break;
            }
        }

        if (afterHeader < 0)
        {
            // Damaged header: fall back to finding the subfile in the data.
            afterHeader = pos;
            int dl = text.IndexOf("DLDA", pos, StringComparison.Ordinal);
            int id = text.IndexOf("IDDA", pos, StringComparison.Ordinal);
            if (dl >= 0) subfileTypes.Add("DL");
            if (id >= 0) subfileTypes.Add("ID");
            if (subfileTypes.Count == 0) return null;
        }

        // ---- elements: one per line, "DAQ12345". A line may start with its subfile type ("DLDAQ...").
        var elements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rawLine in text[afterHeader..].Split('\n', '\r', '\x1e'))
        {
            var line = rawLine.Trim('\0', ' ');
            foreach (var type in subfileTypes)
            {
                if (line.Length > 5 && line.StartsWith(type, StringComparison.Ordinal) &&
                    ElementLine.IsMatch(line.AsSpan(2).ToString()) && IsElementId(line.Substring(2, 3), type))
                {
                    line = line[2..];
                    break;
                }
            }
            if (line.Length < 3 || !ElementLine.IsMatch(line)) continue;
            var code = line[..3];
            var value = line[3..].Trim();
            if (value.Length > 0) elements.TryAdd(code, value);
        }

        // Must look like an ID: a customer number and some name.
        if (!elements.ContainsKey("DAQ") || !new[] { "DCS", "DAB", "DAA", "DBO", "DAC", "DCT" }.Any(elements.ContainsKey))
            return null;

        var kind = subfileTypes.Contains("DL") ? IdDocumentKind.DriverLicense
                 : subfileTypes.Contains("ID") ? IdDocumentKind.IdCard
                 : IdDocumentKind.DriverLicense;
        var builder = new Builder(elements, iin, version, today ?? DateTime.Today);
        return builder.Build(kind);
    }

    private static bool IsElementId(string id, string subfileType) =>
        subfileType.StartsWith('Z') ? id[0] == 'Z' : id[0] == 'D';

    private static bool TryDigits(string s, int start, int count, out int value)
    {
        value = 0;
        if (start + count > s.Length) return false;
        for (int i = start; i < start + count; i++)
        {
            if (!char.IsAsciiDigit(s[i])) return false;
            value = value * 10 + (s[i] - '0');
        }
        return true;
    }

    private sealed class Builder
    {
        private readonly Dictionary<string, string> _e;
        private readonly HashSet<string> _used = new();
        private readonly List<IdField> _fields = new();
        private readonly string _iin;
        private readonly int _version;
        private readonly DateTime _today;
        private readonly bool _canadian;

        public Builder(Dictionary<string, string> elements, string iin, int version, DateTime today)
        {
            _e = elements;
            _iin = iin;
            _version = version;
            _today = today.Date;
            var country = Get("DCG");
            _canadian = country == "CAN" || (country == null && AamvaTables.IsCanadianIin(iin));
        }

        private string? Get(string code) => _e.TryGetValue(code, out var v) && !IsNone(v) ? v : null;

        private static bool IsNone(string v) => v is "NONE" or "unavl" or "UNAVL" or "N/A";

        private void Add(string section, string label, string code, string? value)
        {
            _used.Add(code);
            if (!string.IsNullOrWhiteSpace(value)) _fields.Add(new IdField(section, label, value, code));
        }

        private void AddRaw(string section, string label, string code) => Add(section, label, code, Get(code));

        public IdDocument Build(IdDocumentKind kind)
        {
            // ---------------- names
            string? last = Get("DCS") ?? Get("DAB") ?? Get("DBO");
            string? first = Get("DAC") ?? Get("DCT") ?? Get("DBP");
            string? middle = Get("DAD") ?? Get("DBQ");
            string? suffix = Get("DCU") ?? Get("DAE");
            if (last == null && first == null && Get("DAA") is { } full)
            {
                // Version 1: "LAST,FIRST,MIDDLE" (some states use spaces).
                var parts = full.Split(',', StringSplitOptions.TrimEntries);
                last = parts.ElementAtOrDefault(0);
                first = parts.ElementAtOrDefault(1);
                middle = parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : null;
            }
            if (first != null && middle == null && first.Contains(','))
            {
                // Versions 2-3 put given names in DCT separated by commas.
                var parts = first.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                first = parts[0];
                middle = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : null;
            }
            string fullName = string.Join(" ", new[] { first, middle, last, suffix }.Where(s => !string.IsNullOrEmpty(s)).Select(s => Title(s!)));

            string? jurisdiction = AamvaTables.IinJurisdiction(_iin)
                                   ?? AamvaTables.RegionName(Get("DAJ") ?? Get("DAO"));

            // ---------------- document
            const string Doc = "Document";
            Add(Doc, "Document type", "", (kind == IdDocumentKind.DriverLicense ? (_canadian ? "Driver's licence" : "Driver's license") : (_canadian ? "Provincial ID card" : "State ID card")));
            Add(Doc, "Issued by", "", jurisdiction);
            Add(Doc, kind == IdDocumentKind.DriverLicense ? "License number" : "ID number", "DAQ", Get("DAQ"));
            var expires = Date("DBA");
            bool expired = expires.HasValue && expires.Value < _today;
            Add(Doc, "Expires", "DBA", expires.HasValue ? $"{Fmt(expires.Value)}  ({ExpiryNote(expires.Value)})" : Get("DBA"));
            Add(Doc, "Issued", "DBD", DateText("DBD"));
            if (kind == IdDocumentKind.DriverLicense || Get("DCA") != null)
            {
                Add(Doc, "Class", "DCA", Describe(Get("DCA") ?? Get("DAR"), Get("DCP")));
                _used.Add("DAR"); _used.Add("DCP");
                Add(Doc, "Restrictions", "DCB", Describe(Get("DCB") ?? Get("DAS"), Get("DCR")));
                _used.Add("DAS"); _used.Add("DCR");
                Add(Doc, "Endorsements", "DCD", Describe(Get("DCD") ?? Get("DAT"), Get("DCQ")));
                _used.Add("DAT"); _used.Add("DCQ");
                AddRaw(Doc, "Standard vehicle class", "DCM");
                AddRaw(Doc, "Standard restrictions", "DCO");
                AddRaw(Doc, "Standard endorsements", "DCN");
                Add(Doc, "HAZMAT endorsement expires", "DDC", DateText("DDC"));
            }
            Add(Doc, "REAL ID", "DDA", Get("DDA") switch
            {
                "F" => "Yes, REAL ID compliant",
                "N" => "No, not REAL ID compliant",
                null => null,
                var v => v,
            });
            Add(Doc, "Limited-duration document", "DDD", Get("DDD") == "1" ? "Yes (temporary lawful status)" : null);
            AddRaw(Doc, "Document discriminator", "DCF");
            AddRaw(Doc, "Inventory control number", "DCK");
            AddRaw(Doc, "Audit information", "DCJ");
            Add(Doc, "Card design revised", "DDB", DateText("DDB"));
            Add(Doc, "Country", "DCG", Get("DCG") switch { "USA" => "United States", "CAN" => "Canada", var v => v });
            Add(Doc, "AAMVA standard version", "", _version > 0 ? $"{_version} ({AamvaTables.VersionYear(_version)})" : null);

            // ---------------- person
            const string Person = "Person";
            Add(Person, "Full name", "", fullName);
            Add(Person, "Last name", "DCS", last); _used.Add("DAB"); _used.Add("DBO"); _used.Add("DAA");
            Add(Person, "First name", "DAC", first); _used.Add("DCT"); _used.Add("DBP");
            Add(Person, "Middle name", "DAD", middle); _used.Add("DBQ");
            Add(Person, "Suffix", "DCU", suffix); _used.Add("DAE");
            AddRaw(Person, "Name prefix", "DAF");
            Add(Person, "Name was shortened", "DDE", Truncated());
            var dob = Date("DBB");
            Add(Person, "Date of birth", "DBB", dob.HasValue ? $"{Fmt(dob.Value)}  (age {Age(dob.Value)})" : Get("DBB"));
            Add(Person, "Sex", "DBC", Get("DBC") switch
            {
                "1" or "M" => "Male",
                "2" or "F" => "Female",
                "9" or "X" => "Not specified",
                var v => v,
            });
            Add(Person, "Eye color", "DAY", AamvaTables.Lookup(AamvaTables.EyeColors, Get("DAY")));
            Add(Person, "Hair color", "DAZ", AamvaTables.Lookup(AamvaTables.HairColors, Get("DAZ")));
            Add(Person, "Height", "DAU", Height());
            _used.Add("DAV");
            Add(Person, "Weight", "DAW", Weight());
            _used.Add("DAX"); _used.Add("DCE");
            Add(Person, "Race / ethnicity", "DCL", AamvaTables.Lookup(AamvaTables.Races, Get("DCL")));
            AddRaw(Person, "Place of birth", "DCI");
            Add(Person, "Under 18 until", "DDH", DateText("DDH"));
            Add(Person, "Under 19 until", "DDI", DateText("DDI"));
            Add(Person, "Under 21 until", "DDJ", DateText("DDJ"));
            Add(Person, "Organ donor", "DDK", Get("DDK") == "1" || Get("DBH") is "Y" or "1" ? "Yes" : null);
            _used.Add("DBH");
            Add(Person, "Veteran", "DDL", Get("DDL") == "1" ? "Yes" : null);
            var alias = string.Join(" ", new[] { Get("DBG"), Get("DBN"), Get("DBS") }.Where(s => s != null).Select(s => Title(s!)));
            Add(Person, "Also known as", "DBN", alias);
            _used.Add("DBG"); _used.Add("DBS");
            AddRaw(Person, "Social Security number", "DBK");

            // ---------------- address
            const string Addr = "Address";
            Add(Addr, "Street", "DAG", (Get("DAG") ?? Get("DAL")) is { } s1 ? Title(s1) : null); _used.Add("DAL");
            Add(Addr, "Street (line 2)", "DAH", (Get("DAH") ?? Get("DAM")) is { } s2 ? Title(s2) : null); _used.Add("DAM");
            Add(Addr, "City", "DAI", (Get("DAI") ?? Get("DAN")) is { } c ? Title(c) : null); _used.Add("DAN");
            var region = Get("DAJ") ?? Get("DAO");
            Add(Addr, _canadian ? "Province" : "State", "DAJ",
                region == null ? null : AamvaTables.RegionName(region) is { } rn ? $"{rn} ({region})" : region);
            _used.Add("DAO");
            Add(Addr, _canadian ? "Postal code" : "ZIP code", "DAK", PostalCode(Get("DAK") ?? Get("DAP"))); _used.Add("DAP");

            // ---------------- everything else, including jurisdiction-specific Z elements
            foreach (var (code, value) in _e.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (_used.Contains(code) || IsNone(value) || code is "DDF" or "DDG") continue;
                var label = AamvaTables.ElementNames.TryGetValue(code, out var name)
                    ? name
                    : code.StartsWith('Z') ? $"Jurisdiction-specific field {code}" : $"Field {code}";
                _fields.Add(new IdField("Other", label, value, code));
            }

            return new IdDocument
            {
                Kind = kind,
                IsCanadian = _canadian,
                Jurisdiction = jurisdiction,
                IssuerId = _iin,
                AamvaVersion = _version,
                FullName = fullName.Length > 0 ? fullName : null,
                IsExpired = expired,
                Fields = _fields,
                Elements = _e,
            };
        }

        // ---------- value formatting

        private DateTime? Date(string code)
        {
            var v = Get(code);
            if (v == null) return null;
            v = new string(v.Where(char.IsAsciiDigit).ToArray());
            if (v.Length != 8) return null;
            // US: MMDDCCYY. Canada and version 1: CCYYMMDD. Fall back to the other order if it fails.
            var orders = _canadian || _version <= 1 ? new[] { "yyyyMMdd", "MMddyyyy" } : new[] { "MMddyyyy", "yyyyMMdd" };
            foreach (var f in orders)
                if (DateTime.TryParseExact(v, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is > 1880 and < 2200)
                    return d;
            return null;
        }

        private string? DateText(string code)
        {
            _used.Add(code);
            return Date(code) is { } d ? Fmt(d) : Get(code);
        }

        private static string Fmt(DateTime d) => d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

        private int Age(DateTime dob)
        {
            int age = _today.Year - dob.Year;
            if (dob.Date > _today.AddYears(-age)) age--;
            return age;
        }

        private string ExpiryNote(DateTime expires)
        {
            int days = (expires - _today).Days;
            if (days < 0) return $"EXPIRED {Plural(-days, "day")} ago";
            if (days == 0) return "expires today";
            if (days <= 60) return $"valid, expires in {Plural(days, "day")}";
            return "valid";
        }

        private static string Plural(int n, string unit) => n == 1 ? $"1 {unit}" : $"{n:N0} {unit}s";

        private string? Truncated()
        {
            var t = new[] { ("DDE", "last name"), ("DDF", "first name"), ("DDG", "middle name") }
                .Where(x => Get(x.Item1) == "T").Select(x => x.Item2).ToList();
            _used.Add("DDF"); _used.Add("DDG");
            return t.Count == 0 ? null : "Yes: " + string.Join(", ", t) + " (does not fit on the card)";
        }

        private string? Height()
        {
            var v = Get("DAU");
            if (v != null)
            {
                var m = Regex.Match(v, @"^\s*(\d+)\s*(IN|CM|in|cm)?\s*$");
                if (m.Success)
                {
                    int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    bool cm = m.Groups[2].Value.Equals("cm", StringComparison.OrdinalIgnoreCase) || (!m.Groups[2].Success && _canadian);
                    if (!m.Groups[2].Success && !cm && v.Trim().Length == 3 && n >= 400 && n < 900)
                        return $"{n / 100}′{n % 100}″"; // version 1 style "509" = 5 ft 9 in
                    if (cm)
                    {
                        int inches = (int)Math.Round(n / 2.54);
                        return $"{n} cm ({inches / 12}′{inches % 12}″)";
                    }
                    return $"{n / 12}′{n % 12}″ ({n} in, {Math.Round(n * 2.54)} cm)";
                }
                return v;
            }
            return Get("DAV") is { } cmText ? cmText + " cm" : null;
        }

        private string? Weight()
        {
            if (Get("DAW") is { } lb && int.TryParse(lb, out int pounds))
                return $"{pounds} lb ({Math.Round(pounds * 0.4536)} kg)";
            if (Get("DAX") is { } kg && int.TryParse(kg, out int kilos))
                return $"{kilos} kg ({Math.Round(kilos / 0.4536)} lb)";
            if (Get("DCE") is { } range && AamvaTables.WeightRanges.TryGetValue(range, out var r))
                return r;
            return Get("DAW") ?? Get("DAX") ?? Get("DCE");
        }

        private string? PostalCode(string? v)
        {
            if (v == null) return null;
            v = v.Trim();
            if (_canadian)
            {
                var c = v.Replace(" ", "");
                return c.Length == 6 ? c[..3] + " " + c[3..] : v;
            }
            var digits = new string(v.Where(char.IsAsciiDigit).ToArray());
            if (digits.Length == 9) return digits[5..] == "0000" ? digits[..5] : digits[..5] + "-" + digits[5..];
            return v;
        }

        private static string? Describe(string? code, string? description) =>
            code == null ? description : description == null ? code : $"{code} ({Title(description)})";

        /// <summary>"JOHN Q PUBLIC" -> "John Q Public". Mixed-case input is left as it is.</summary>
        private static string Title(string s) =>
            s.Any(char.IsLower) ? s : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant());
    }
}
