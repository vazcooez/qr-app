using System.Runtime.InteropServices;
using System.Text;

namespace CodeSnap;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // Command-line mode: CodeSnap.exe --decode image.png [more.png ...]
        // Prints "Format<TAB>Text" per code (plus readable fields for licenses/ID cards).
        // Exit code 0 = found, 1 = none, 2 = error.
        if (args.Length > 0 && args[0] == "--decode") return DecodeFiles(args.Skip(1));

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // "CodeSnap.exe picture.png" (or dropping a file on the exe) opens that file.
        var file = args.FirstOrDefault(File.Exists);
        Application.Run(new MainForm(file));
        return 0;
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    private static int DecodeFiles(IEnumerable<string> files)
    {
        // A GUI-subsystem exe has no console. Unless output is redirected (pipe/file),
        // print to the console it was started from.
        if (GetStdHandle(-11) == IntPtr.Zero) AttachConsole(-1);
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { /* no console */ }
        int found = 0;
        foreach (var file in files)
        {
            try
            {
                foreach (var page in ImageInput.LoadPages(file))
                {
                    using (page)
                    {
                        foreach (var code in ImageInput.DecodeAsync(page).GetAwaiter().GetResult())
                        {
                            Console.WriteLine($"{code.Format}\t{code.Text}");
                            if (code.Id is { } id)
                            {
                                // Readable fields of a driver's license / ID card, indented under the raw line.
                                Console.WriteLine($"  {id.Title}{(id.IsExpired ? " (EXPIRED)" : "")}");
                                foreach (var f in id.Fields) Console.WriteLine($"  {f.Section} | {f.Label}: {f.Value}");
                            }
                            found++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"{file}: {ex.Message}");
                return 2;
            }
        }
        return found > 0 ? 0 : 1;
    }
}
