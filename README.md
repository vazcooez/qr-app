# CodeSnap: QR, barcode and PDF417 reader for Windows

A small Windows desktop app that decodes **QR codes**, **barcodes** and **PDF417**
(the code on driver's licences and boarding passes). You can feed it a picture in three ways:

| Input | How |
|---|---|
| **File** | Click **Open file…** (Ctrl+O), drag an image onto the window, or open an image with `CodeSnap.exe` |
| **Paste** | Copy a picture or screenshot, or copy an image file in Explorer, then click **Paste** (Ctrl+V) |
| **Screen capture** | Click **Capture region** or press **Ctrl+Alt+Q** from any app. The screen freezes and dims. **Drag a rectangle** around the code. Esc or right-click cancels. Works across multiple monitors. |

Every code found is listed with its type and content and boxed on the image. If there are several, click
one in the list or on the image. **Copy** (or double-click) copies the text. **Open link** opens URLs.
**Auto-copy result** puts the text on the clipboard as soon as a code is found.

**Driver's licenses and ID cards.** When a PDF417 is the barcode on the back of a US or Canadian
driver's license or ID card (the AAMVA standard, all versions 2000 to 2020), CodeSnap says which it is,
for example *Virginia Driver's License* or *New York State ID Card*, and shows a **Details** tab with
readable fields in groups:

- **Document:** number, expiry (flags expired cards), issue date, class, restrictions, endorsements, REAL ID status
- **Person:** name, date of birth with age, sex, eye and hair colour, height (ft/in and cm), weight, organ donor, veteran, under-21 date
- **Address:** street, city, state or province, ZIP or postal code
- **Other:** anything else on the card, including state-specific fields

The **Raw text** tab still shows the exact barcode content. **Copy details** copies the readable version.

Supported symbologies: QR Code, PDF417, Data Matrix, Aztec, Code 128, Code 39, Code 93, Codabar,
EAN-13, EAN-8, UPC-A, UPC-E, ITF, GS1 DataBar (and Expanded). Image files: PNG, JPEG, BMP, GIF,
TIFF (every page of multi-page TIFFs), ICO.

## Download

Get **CodeSnap.exe** from the [latest release](../../releases/latest). It is one self-contained file:
no installer and no .NET needed (Windows 10/11, 64-bit). The exe is not code-signed, so SmartScreen may
warn the first time: click **More info → Run anyway**.

## Command line

```
CodeSnap.exe --decode picture.png [more.png ...]
```

Prints one `Type<TAB>Text` line per code. For a license or ID card it also prints the readable fields,
indented, one per line. Exit code: 0 if at least one code was found, 1 if none were, 2 on error.

## Releases

`.github/workflows/release.yml` runs on every push. Each push or merge to `main` runs the tests, builds
`CodeSnap.exe`, checks that the built exe decodes `samples/all-three.png` and opens its window, then
publishes a GitHub Release `vMAJOR.MINOR.RUN` with the exe and its SHA-256. Other branches and pull
requests only build and test (the exe is attached to the workflow run as an artifact).
To bump MAJOR or MINOR, edit `<Version>` in `src/CodeSnap/CodeSnap.csproj`.

## Development

Requires the .NET 8 SDK.

```
dotnet test                                   # decoder tests (run on any OS)
dotnet run --project src/CodeSnap             # start the app (Windows)
dotnet publish src/CodeSnap -c Release -o publish   # build publish/CodeSnap.exe
```

| Path | What |
|---|---|
| `src/CodeSnap.Core` | Decoding (ZXing.Net), platform-independent: retries with a second binarizer, inverted colours, and enlargement for tiny screen captures |
| `src/CodeSnap` | WinForms app: main window, region-capture overlay, clipboard/file loading, global hotkey |
| `tests/CodeSnap.Tests` | Decoder tests for every symbology, several codes per image, tiny, inverted and transparent images |
| `src/CodeSnap.Core/Aamva*.cs` | Driver's license / ID card (AAMVA) parser and code tables |
| `samples/` | Test images, including a license barcode with fictional data (also used by the release smoke test) |
