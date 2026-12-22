using CodeSnap.Core;
using ZXing;
using ZXing.Common;
using ZXing.PDF417;

namespace CodeSnap.Tests;

public class AamvaTests
{
    private static readonly DateTime Today = new(2026, 12, 22);

    /// <summary>Builds an AAMVA barcode payload with a correct header and subfile offsets.</summary>
    internal static string Build(string iin, int version, params (string Type, string[] Lines)[] subfiles)
    {
        bool v1 = version == 1;
        string marker = v1 ? "@\n\x1e\rAAMVA" : "@\n\x1e\rANSI ";
        string head = marker + iin + version.ToString("00") + (v1 ? "" : "00") + subfiles.Length.ToString("00");
        int offset = head.Length + subfiles.Length * 10;
        var designators = "";
        var data = "";
        foreach (var (type, lines) in subfiles)
        {
            var body = type + string.Join("\n", lines) + "\r";
            designators += type + offset.ToString("0000") + body.Length.ToString("0000");
            offset += body.Length;
            data += body;
        }
        return head + designators + data;
    }

    internal static readonly string VirginiaLicense = Build("636000", 10,
        ("DL", new[]
        {
            "DCAD", "DCBNONE", "DCDNONE", "DBA08142029", "DCSSAMPLE", "DACJANE", "DADQUINN", "DBD08142021",
            "DBB01151990", "DBC2", "DAYGRN", "DAU065 IN", "DAG123 MAIN ST", "DAIRICHMOND", "DAJVA",
            "DAK232190000  ", "DAQT64235789", "DCFDOC123456", "DCGUSA", "DDEN", "DDFN", "DDGN", "DAZBRO",
            "DAW140", "DDAF", "DDK1", "DDJ01152011",
        }),
        ("ZV", new[] { "ZVA01" }));

    [Fact]
    public void Reads_a_driver_license()
    {
        var id = AamvaParser.TryParse(VirginiaLicense, Today);
        Assert.NotNull(id);
        Assert.Equal(IdDocumentKind.DriverLicense, id.Kind);
        Assert.Equal("Virginia Driver's License", id.Title);
        Assert.Equal("Jane Quinn Sample", id.FullName);
        Assert.False(id.IsExpired);

        string F(string label) => Assert.Single(id.Fields, f => f.Label == label).Value;
        Assert.Equal("T64235789", F("License number"));
        Assert.Equal("Jan 15, 1990  (age 36)", F("Date of birth"));
        Assert.Equal("Aug 14, 2029  (valid)", F("Expires"));
        Assert.Equal("Aug 14, 2021", F("Issued"));
        Assert.Equal("Female", F("Sex"));
        Assert.Equal("Green", F("Eye color"));
        Assert.Equal("Brown", F("Hair color"));
        Assert.Equal("5′5″ (65 in, 165 cm)", F("Height"));
        Assert.Equal("140 lb (64 kg)", F("Weight"));
        Assert.Equal("123 Main St", F("Street"));
        Assert.Equal("Richmond", F("City"));
        Assert.Equal("Virginia (VA)", F("State"));
        Assert.Equal("23219", F("ZIP code"));
        Assert.Equal("D", F("Class"));
        Assert.Equal("Yes, REAL ID compliant", F("REAL ID"));
        Assert.Equal("Yes", F("Organ donor"));
        Assert.Equal("Jan 15, 2011", F("Under 21 until"));
        Assert.Equal("United States", F("Country"));
        Assert.DoesNotContain(id.Fields, f => f.Label == "Restrictions"); // "NONE" is hidden
        Assert.DoesNotContain(id.Fields, f => f.Label == "Name was shortened"); // N = not truncated
        Assert.Contains(id.Fields, f => f.Section == "Other" && f.Code == "ZVA" && f.Value == "01");
        Assert.Contains("Date of birth: Jan 15, 1990", id.ToText());
    }

    [Fact]
    public void Reads_a_state_id_card()
    {
        var text = Build("636001", 9, ("ID", new[]
        {
            "DCANONE", "DBA03012025", "DCSDOE", "DACALEX", "DADNONE", "DBD03012017", "DBB07041975", "DBC9",
            "DAYBRO", "DAU070 IN", "DAG1 SAMPLE AVE", "DAINEW YORK", "DAJNY", "DAK100010123",
            "DAQ123456789", "DCFABC", "DCGUSA", "DDET", "DDFN", "DDGN",
        }));
        var id = AamvaParser.TryParse(text, Today);
        Assert.NotNull(id);
        Assert.Equal(IdDocumentKind.IdCard, id.Kind);
        Assert.Equal("New York State ID Card", id.Title);
        Assert.True(id.IsExpired);

        string F(string label) => Assert.Single(id.Fields, f => f.Label == label).Value;
        Assert.Equal("123456789", F("ID number"));
        Assert.StartsWith("Mar 1, 2025  (EXPIRED 661 days ago)", F("Expires"));
        Assert.Equal("Not specified", F("Sex"));
        Assert.Equal("5′10″ (70 in, 178 cm)", F("Height"));
        Assert.Equal("10001-0123", F("ZIP code"));
        Assert.Equal("Yes: last name (does not fit on the card)", F("Name was shortened"));
        Assert.DoesNotContain(id.Fields, f => f.Label == "Class");
        Assert.DoesNotContain(id.Fields, f => f.Label == "Middle name");
    }

    [Fact]
    public void Reads_a_canadian_licence_with_year_first_dates_and_metric_height()
    {
        var text = Build("636012", 8, ("DL", new[]
        {
            "DCAG", "DBA20300601", "DCSEXAMPLE", "DACSAM", "DBD20250601", "DBB19851231", "DBC1",
            "DAU175 cm", "DAG10 TEST RD", "DAITORONTO", "DAJON", "DAKM5V2T6", "DAQS1234-12345-51231",
            "DCGCAN", "DAX80",
        }));
        var id = AamvaParser.TryParse(text, Today);
        Assert.NotNull(id);
        Assert.Equal("Ontario Driver's Licence", id.Title);

        string F(string label) => Assert.Single(id.Fields, f => f.Label == label).Value;
        Assert.Equal("Dec 31, 1985  (age 40)", F("Date of birth"));
        Assert.Equal("175 cm (5′9″)", F("Height"));
        Assert.Equal("80 kg (176 lb)", F("Weight"));
        Assert.Equal("M5V 2T6", F("Postal code"));
        Assert.Equal("Ontario (ON)", F("Province"));
        Assert.Equal("Male", F("Sex"));
    }

    [Fact]
    public void Reads_version_1_full_name_and_old_address_fields()
    {
        var text = Build("636015", 1, ("DL", new[]
        {
            "DAAPUBLIC,JOHN,QUINCY", "DAQ01234567", "DBB19700102", "DBA20101231", "DALDEMO ST", "DANAUSTIN",
            "DAOTX", "DAP78701", "DARC", "DBCM",
        }));
        var id = AamvaParser.TryParse(text, Today);
        Assert.NotNull(id);
        Assert.Equal("Texas Driver's License", id.Title);
        Assert.Equal("John Quincy Public", id.FullName);

        string F(string label) => Assert.Single(id.Fields, f => f.Label == label).Value;
        Assert.Equal("Jan 2, 1970  (age 56)", F("Date of birth"));
        Assert.Equal("Demo St", F("Street"));
        Assert.Equal("Austin", F("City"));
        Assert.Equal("C", F("Class"));
        Assert.Equal("Male", F("Sex"));
    }

    [Fact]
    public void Survives_a_header_without_control_characters()
    {
        // Some scanners and copy-pastes drop the control characters and line breaks.
        var mangled = VirginiaLicense.Replace("\x1e", "").Replace("\r", "");
        var id = AamvaParser.TryParse(mangled, Today);
        Assert.NotNull(id);
        Assert.Equal("Virginia Driver's License", id.Title);
        Assert.Equal("T64235789", id.Elements["DAQ"]);
    }

    [Theory]
    [InlineData("Just some PDF417 text")]
    [InlineData("ANSI 636000090002DL00410278ZV03190008DLDAQT64235789")] // no name: not enough to call it an ID
    [InlineData("")]
    public void Ignores_other_pdf417_content(string text) => Assert.Null(AamvaParser.TryParse(text, Today));

    [Fact]
    public void Decoding_a_license_barcode_attaches_the_document()
    {
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.PDF_417,
            Options = new PDF417EncodingOptions { Width = 800, Height = 300, Margin = 10 },
        };
        var px = writer.Write(VirginiaLicense);
        var code = Assert.Single(CodeDecoder.Decode(px.Pixels, px.Width, px.Height));
        Assert.Equal("PDF417", code.Format);
        Assert.NotNull(code.Id);
        Assert.Equal("PDF417 · Virginia Driver's License", code.Description);
        Assert.Equal(VirginiaLicense, code.Text);
    }
}
